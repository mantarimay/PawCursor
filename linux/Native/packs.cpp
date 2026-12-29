#ifdef PAW_PACKS
#include "paw.hpp"
#include <glib/gstdio.h>
#include <cerrno>
#include <fcntl.h>
#include <unistd.h>

namespace paw {
namespace {
bool stock_pick(const string& key,Pick& result) {
    if(key.rfind("stock.slot-",0)!=0)return false;
    for(int k=Cats;k<=Balls;k++)for(int i=0;i<count[k];i++){
        Pick p{k,i};
        if(!p.band() && key=="stock.slot-"+to_string(p.style_id())){result=p;return true;}
    }
    return false;
}
}
bool PackKeys::valid(const string& value) {
    auto segment=[](const string& s){
        return !s.empty() && s.size()<=24 && g_ascii_islower(s.front()) && s.back()!='-' &&
            std::all_of(s.begin(),s.end(),[](char c){return g_ascii_islower(c) || g_ascii_isdigit(c) || c=='-';});
    };
    auto dot=value.find('.');
    // Stock revisions are never external selections or saved pack outfits.
    if(dot==string::npos || value.size()>49 || value.rfind("stock.slot-",0)==0)return false;
    auto first=value.substr(0,dot);
    return first!="base" && first!="builtin" && first!="core" && first!="system" &&
           segment(first) && segment(value.substr(dot+1));
}
bool PackKeys::parse(json_object* table,int total,string* error) {
    keys.clear();
    if(error)error->clear();
    auto invalid=[error](const string& path,const string& expected) {
        if(error)*error="invalid or missing key '"+path+"' (expected "+expected+")";
        return false;
    };
    if(total<count[Cats] || total>256)
        return invalid("locales[0].cat","an array with a count between 89 and 256");
    if(!table)return total==count[Cats] || invalid("packKeys","a mapping for every added cat ID");
    if(!json_object_is_type(table,json_type_object) ||
       int(json_object_object_length(table))!=total-count[Cats])
        return invalid("packKeys","an object with one entry per added cat ID");
    for(int i=count[Cats];i<total;i++){
        auto item=get(table,to_string(i).c_str());
        string path="packKeys."+to_string(i);
        if(!json_object_is_type(item,json_type_string))return invalid(path,"a string pack key");
        string name=str(item);
        if(int(name.size())!=json_object_get_string_len(item) || !valid(name) || id(name)>=0)
            return invalid(path,"a unique valid pack key");
        keys.push_back(std::move(name));
    }
    return true;
}
int PackKeys::id(const string& name) const {
    auto it=std::find(keys.begin(),keys.end(),name);
    return it==keys.end()?-1:count[Cats]+int(it-keys.begin());
}
string PackKeys::key(int i) const {
    int pos=i-count[Cats];
    return pos>=0 && pos<int(keys.size())?keys[pos]:"";
}
int PackKeys::remap(int i,const PackKeys& next) const {
    return i<count[Cats] || i>=256?i:next.id(key(i));
}

void Settings::load_packs(GKeyFile* file) {
    auto read=[file](const char* section){
        string name=take(g_key_file_get_string(file,section,"pack",nullptr));
        return PackKeys::valid(name)?name:"";
    };
    packs.keys.clear();
    selected_pack=read("pets");
    previous_pack=has_previous && previous.kind==Cats?read("previous"):"";
    unavailable.clear();
    gsize length=0;
    auto entries=g_key_file_get_keys(file,"pack-looks",&length,nullptr);
    for(gsize i=0;i<length;i++){
        if(!PackKeys::valid(entries[i]))continue;
        gsize n=0;
        auto values=g_key_file_get_integer_list(file,"pack-looks",entries[i],&n,nullptr);
        Look look{};
        if(values && n==look.size()){
            std::copy_n(values,n,look.begin());
            unavailable[entries[i]]=look;
        }
        g_free(values);
    }
    g_strfreev(entries);
}
void Settings::save_packs(GKeyFile* file) const {
    auto save=[file](const char* section,const string& name){
        if(name.empty())return;
        g_key_file_set_integer(file,section,"index",0);
        g_key_file_set_string(file,section,"pack",name.c_str());
    };
    save("pets",selected_pack);
    save("previous",previous_pack);
    auto put=[file](const string& name,Look v){
        if(!name.empty())g_key_file_set_integer_list(file,"pack-looks",name.c_str(),v.data(),v.size());
    };
    for(const auto& row:unavailable)put(row.first,row.second);
    for(const auto& row:looks)if(row.first>=count[Cats] && row.first<256)put(packs.key(row.first),row.second);
}
void Settings::bind(const Resources& next) {
    // Keep missing or temporarily incompatible looks by key. A different
    // companion can occupy the old drawing slot on this very update.
    for(auto it=looks.lower_bound(count[Cats]);it!=looks.end() && it->first<256;){
        auto name=packs.key(it->first);
        if(!name.empty())unavailable[name]=it->second;
        it=looks.erase(it);
    }
    packs=next.packs;
    for(auto it=unavailable.begin();it!=unavailable.end();){
        int id=packs.id(it->first);
        auto found=next.styles.find(id);
        if(found==next.styles.end() || !found->second.valid(it->second)){++it;continue;}
        looks[id]=it->second;
        it=unavailable.erase(it);
    }
    if(!selected_pack.empty())slots[Cats].index=max(0,packs.id(selected_pack));
    if(!previous_pack.empty()){
        int id=packs.id(previous_pack);
        previous.index=max(0,id);
        has_previous=id>=0 && !(previous==current());
    }
}

namespace {
struct File {
    int fd;
    explicit File(int value):fd(value){}
    File(const File&)=delete;
    File& operator=(const File&)=delete;
    ~File(){if(fd>=0)close(fd);}
};
// Use the same descriptor for the size check and read. Only names generated
// by the host reach openat, even if a staged catalog has been modified.
bool read_file(int dir,const string& name,string& data) {
    File file(openat(dir,name.c_str(),O_RDONLY|O_CLOEXEC|O_NOFOLLOW|O_NONBLOCK));
    struct stat info{};
    if(file.fd<0 || fstat(file.fd,&info) || !S_ISREG(info.st_mode) ||
       info.st_size<2 || info.st_size>8*1024*1024)return false;
    data.resize(size_t(info.st_size));
    for(size_t pos=0;pos<data.size();){
        auto n=read(file.fd,data.data()+pos,data.size()-pos);
        if(n<0 && errno==EINTR)continue;
        if(n<=0)return false;
        pos+=size_t(n);
    }
    return true;
}
string portrait(Pick p) {
    return "partner-"+to_string(p.kind)+"-"+to_string(p.art())+".png";
}
GdkPixbuf* read_portrait(int dir,Pick p) {
    string data;
    if(!read_file(dir,portrait(p),data) || data.size()<33 ||
       memcmp(data.data(),"\x89PNG\r\n\x1a\n\0\0\0\rIHDR",16))return nullptr;
    for(int pos:{16,20}){
        uint32_t side;
        memcpy(&side,data.data()+pos,sizeof(side));
        if(!side || GUINT32_FROM_BE(side)>4096)return nullptr;
    }
    auto stream=g_memory_input_stream_new_from_data(data.data(),gssize(data.size()),nullptr);
    auto result=gdk_pixbuf_new_from_stream_at_scale(stream,152,152,TRUE,nullptr,nullptr);
    g_object_unref(stream);
    return result;
}
bool parse_views(Resources& next) {
    next.stock_views.fill(false);
    json_object* views=nullptr;
    if(!json_object_object_get_ex(next.catalog,"stockViews",&views))return true;
    if(!json_object_is_type(views,json_type_array) ||
       json_object_array_length(views)>size_t(count[Cats]+count[Bubu]+count[Balls]))return false;
    if(!items(views))return true;
    std::map<string,int> allowed;
    for(int k=Cats;k<=Balls;k++)for(int i=0;i<count[k];i++){
        Pick p{k,i};
        allowed.emplace(portrait(p),p.style_id());
    }
    for(int i=0;i<items(views);i++){
        auto item=at(views,i);
        if(!json_object_is_type(item,json_type_string))return false;
        string name=str(item);
        auto found=allowed.find(name);
        if(int(name.size())!=json_object_get_string_len(item) || found==allowed.end() ||
           next.stock_views[found->second])return false;
        next.stock_views[found->second]=true;
    }
    return true;
}
}
bool Resources::stage(const Resources& live,const string& dir,Settings& next) {
    if(!g_path_is_absolute(dir.c_str()))return false;
    constexpr int flags=O_RDONLY|O_DIRECTORY|O_CLOEXEC|O_NOFOLLOW;
    File staged(open(dir.c_str(),flags)),base(-1);
    {
        string data;
        if(staged.fd<0 || !read_file(staged.fd,"Catalog.json",data) ||
           !g_utf8_validate(data.data(),gssize(data.size()),nullptr))return false;
        auto parser=json_tokener_new();
        if(!parser)return false;
        json_tokener_set_flags(parser,JSON_TOKENER_STRICT);
        catalog=json_tokener_parse_ex(parser,data.c_str(),int(data.size()+1));
        json_tokener_free(parser);
    }
    if(!catalog || !parse_views(*this) || !load_catalog(next))return false;
    for(int k=Cats;k<=Balls;k++)for(int i=0;i<size(k);i++){
        Pick p{k,i};
        int id=p.style_id();
        GdkPixbuf* icon=nullptr;
        if(i>=count[k] || stock_views[id])icon=read_portrait(staged.fd,p);
        else if(live.stock_views[id]){
            // The new list is a complete snapshot. A missing old revision
            // reverts directly to the bundled PNG, without a second cache.
            if(base.fd<0)base.fd=open(live.root.c_str(),flags);
            if(base.fd>=0)icon=read_portrait(base.fd,p);
        }else{
            icon=live.thumb(p);
            g_object_ref(icon);
        }
        if(!icon){g_printerr("PawCursor: invalid preview %s\n",portrait(p).c_str());return false;}
        thumbs[k].push_back(icon);
    }
    return true;
}
void Resources::publish(Resources& next) {
    std::swap(catalog,next.catalog);
    groups.swap(next.groups);
    styles.swap(next.styles);
    group_of.swap(next.group_of);
    line_of.swap(next.line_of);
    packs.keys.swap(next.packs.keys);
    stock_views.swap(next.stock_views);
    for(int k=Cats;k<=Balls;k++)thumbs[k].swap(next.thumbs[k]);
}

int App::pack_call(int op,const string& path,string& out) {
    array<char,8192> buffer{};
    int status=pack_hook(op,path.empty()?nullptr:path.c_str(),buffer.data(),int(buffer.size()));
    buffer.back()=0;
    out=g_utf8_validate(buffer.data(),-1,nullptr)?buffer.data():"";
    return status;
}
int App::poll_packs() {
    if(started && (pack_dialog || menu_open || gtk_grab_get_current() ||
                   (preview && fitting!=prefs.looks)))return 0;
    string response;
    int result=pack_call(0,"",response);
    if(result==1){
        // Do not pump GTK or draw between preparing and committing the two
        // catalogs. All changes up to commit are made on private copies.
        Resources next;
        Settings saved=prefs;
        if(!next.stage(res,response,saved) || pack_call(1,"",response)!=1){
            string ignored;
            pack_call(2,"",ignored);
            g_printerr("PawCursor: rejected companion catalog %s\n",response.c_str());
            preview_key.clear();
            return -1;
        }
        res.publish(next);
        prefs=std::move(saved);
        if(started){
            restart();
            ui->catalog_changed(next.packs);
            menu();
        }
    }else if(result<0){
        g_printerr("PawCursor: companion update failed %s\n",response.c_str());
        preview_key.clear();
        return -1;
    }
    if(result==1 && preview && !preview_key.empty()){
        Pick selected{Cats,res.packs.id(preview_key)};
        if(stock_pick(preview_key,selected) && !res.stock_views[selected.style_id()])selected.index=-1;
        preview_key.clear();
        if(selected.index>=0){
            ui->page=ui->section=0;
            ui->select(selected.kind,selected.index);
        }
    }
    return result;
}
bool App::import_pack(const string& path,string& error) {
    Pick slot;
    if(pack_call(3,path,error)!=1 || (!PackKeys::valid(error) && !stock_pick(error,slot)))return false;
    if(!preview)open();
    preview_key=error;
    error.clear();
    return true;
}
const char* App::pack_label(bool folder) const {
    return folder?local("打开伙伴目录","開啟夥伴目錄","Open companions folder","仲間フォルダーを開く","친구 폴더 열기"):
        local("添加小伙伴…","新增小夥伴…","Add a companion…","仲間を追加…","친구 추가…");
}
namespace {
void notify(App& a,const string& text) {
    auto dialog=gtk_message_dialog_new(a.preview?GTK_WINDOW(a.ui->win):nullptr,GTK_DIALOG_MODAL,
                                       GTK_MESSAGE_INFO,GTK_BUTTONS_CLOSE,"%s",text.c_str());
    gtk_dialog_run(GTK_DIALOG(dialog));
    gtk_widget_destroy(dialog);
}
}
void App::choose_pack() {
    if(pack_dialog)return;
    pack_dialog=true;
    if(preview && fitting!=prefs.looks){
        notify(*this,local("请先确认搭配，或按 Esc 放弃修改。","請先確認搭配，或按 Esc 放棄修改。",
            "Select to save your edits or press Esc to discard them.",
            "変更を確定するか、Esc で破棄してください。","변경을 저장하거나 Esc로 취소하세요."));
    }else{
        auto dialog=gtk_file_chooser_native_new(pack_label(false),preview?GTK_WINDOW(ui->win):nullptr,
                                                 GTK_FILE_CHOOSER_ACTION_OPEN,nullptr,nullptr);
        auto filter=gtk_file_filter_new();
        gtk_file_filter_add_pattern(filter,"*.paw");
        gtk_file_filter_set_name(filter,"PawCursor (*.paw)");
        gtk_file_chooser_add_filter(GTK_FILE_CHOOSER(dialog),filter);
        if(gtk_native_dialog_run(GTK_NATIVE_DIALOG(dialog))==GTK_RESPONSE_ACCEPT){
            string path=take(gtk_file_chooser_get_filename(GTK_FILE_CHOOSER(dialog))),error;
            if(!import_pack(path,error))
                notify(*this,string(local("无法添加小伙伴","無法新增小夥伴","Unable to add companion",
                                         "仲間を追加できません","친구를 추가할 수 없습니다"))+"\n"+error);
        }
        g_object_unref(dialog);
    }
    pack_dialog=false;
}
void App::open_packs() {
    string path,uri;
    if(pack_call(4,"",path)==1 && g_path_is_absolute(path.c_str()))
        uri=take(g_filename_to_uri(path.c_str(),nullptr,nullptr));
    if(uri.empty() || !gtk_show_uri_on_window(preview?GTK_WINDOW(ui->win):nullptr,
            uri.c_str(),gtk_get_current_event_time(),nullptr))
        notify(*this,string(pack_label(true))+"\n"+path);
}
}
#endif
