#include "paw.hpp"
#include <glib/gstdio.h>

namespace paw {
namespace {
int integer(GKeyFile* k,const char* group,const char* name,int lo,int hi,int fallback) {
    GError* error=nullptr;
    int n=g_key_file_get_integer(k,group,name,&error);
    bool ok=!error && n>=lo && n<=hi;
    g_clear_error(&error);
    return ok?n:fallback;
}
Pick load_pick(GKeyFile *k,int kind,const char* section) {
    Pick p{kind};
    p.index=integer(k,section,"index",0,count[kind]-1,kind==Balls?15:0);
    p.size=integer(k,section,"size",0,2,1);
    p.spot=integer(k,section,"spot",-3,4,-1);
    p.monitor=integer(k,section,"display",-1,127,-1);
    p.x=integer(k,section,"x",0,10000,7400)*.0001;
    p.y=integer(k,section,"y",0,10000,7200)*.0001;
    return p;
}
void save_pick(GKeyFile* k,const char* section,const Pick& p) {
    g_key_file_set_integer(k,section,"kind",p.kind);
    g_key_file_set_integer(k,section,"index",p.index);
    g_key_file_set_integer(k,section,"size",p.size);
    g_key_file_set_integer(k,section,"spot",p.spot);
    g_key_file_set_integer(k,section,"display",p.monitor);
    g_key_file_set_integer(k,section,"x",int(std::round(p.x*1e4)));
    g_key_file_set_integer(k,section,"y",int(std::round(p.y*1e4)));
}
const char* keys[]={"pets","bubu","balls","duo"};
int locale_id() {
    for (auto p=g_get_language_names(); *p; ++p) {
        if(g_str_has_prefix(*p,"zh")) return strstr(*p,"TW")||strstr(*p,"HK")||strstr(*p,"Hant")||strstr(*p,"MO") ? 1 : 0;
        if(g_str_has_prefix(*p,"ja")) return 3;
        if(g_str_has_prefix(*p,"ko")) return 4;
        if(g_str_has_prefix(*p,"en")) return 2;
    }
    return 2;
}
GdkPixbuf* png(const string& path,int side) {
    return gdk_pixbuf_new_from_file_at_scale(path.c_str(),side,side,TRUE,nullptr);
}
}

void Settings::choose(Pick p) {
#ifdef PAW_PACKS
    if(!(current()==p))previous_pack=active==Cats?selected_pack:"";
    if(p.kind==Cats)selected_pack=packs.key(p.index);
#endif
    if(current()==p)return;
    previous=current(); has_previous=true;
    active=p.kind; slots[active]=p;
#ifdef PAW_PACKS
    if(!previous_pack.empty() && packs.id(previous_pack)<0)has_previous=false;
#endif
}
void Settings::load(string directory) {
    dir=directory;
    GKeyFile* file=g_key_file_new();
    g_key_file_load_from_file(file,(dir+"/settings.ini").c_str(),G_KEY_FILE_NONE,nullptr);
    active=integer(file,"studio","active",0,3,0);
    lang=integer(file,"studio","language",0,4,locale_id());
    toy=integer(file,"studio","toy",0,6,0);
    distance=integer(file,"studio","distance",0,2,0);
    reduced=integer(file,"studio","reduced",0,1,0);
    find_space=integer(file,"studio","find_space",0,1,0);
    keep_clear=integer(file,"studio","keep_clear",0,1,1);
    pointer_policy=integer(file,"studio","pointer_policy",0,15,4);
    if((pointer_policy&6)==6)pointer_policy=4;
    muted=integer(file,"studio","muted",0,1,0);
    paused=integer(file,"studio","paused",0,1,0);
    trail=integer(file,"studio","trail",0,1,1);
    play=integer(file,"studio","reaction",0,1,1);
    yarn=integer(file,"studio","yarn",0,1,1);
    windowed=integer(file,"studio","windowed",0,1,0);
    outline=integer(file,"studio","outline",0,1,1);
    // Keep the old family indices stable. Styling uses the renderer's
    // identity, including the gaps in the Bubu artwork numbering.
    looks.clear();
    if(g_key_file_has_group(file,"looks")){
        gsize length=0;
        auto entries=g_key_file_get_keys(file,"looks",&length,nullptr);
        for(gsize i=0;i<length;i++){
            gint64 id=g_ascii_strtoll(entries[i],nullptr,10);
            if(id<0 || id>296 || to_string(id)!=entries[i])continue;
#ifdef PAW_PACKS
            if(id>=count[Cats] && id<256)continue;
#endif
            gsize n=0;
            auto values=g_key_file_get_integer_list(file,"looks",entries[i],&n,nullptr);
            Look v{};
            if(values && n==v.size()){
                std::copy_n(values,n,v.begin());
                looks[int(id)]=v;
            }
            g_free(values);
        }
        g_strfreev(entries);
    }
    for(int k=0;k<4;k++){
        slots[k]=load_pick(file,k,keys[k]);
        gain[k]=integer(file,keys[k],"volume",0,100,35);
    }
    int last=integer(file,"previous","kind",0,3,-1);
    has_previous=last>=0;
    if(has_previous) previous=load_pick(file,last,"previous");
#ifdef PAW_PACKS
    check_updates=integer(file,"updates","automatic",0,1,1);
    update_source=integer(file,"updates","source",0,2,0);
    update_stamp=g_key_file_get_int64(file,"updates","last_check",nullptr);
    load_packs(file);
#endif
    g_key_file_unref(file);
}
bool Settings::save() const {
    if(dir.empty() || g_mkdir_with_parents(dir.c_str(),0700))return false;
    GKeyFile* file=g_key_file_new();
    auto set=[&](const char* key,int n){ g_key_file_set_integer(file,"studio",key,n); };
    set("active",active);set("language",lang);set("toy",toy);set("muted",muted);
    set("distance",distance);set("reduced",reduced);set("find_space",find_space);set("pointer_policy",pointer_policy);
    set("keep_clear",keep_clear);
    set("paused",paused);set("trail",trail);set("reaction",play);set("yarn",yarn);set("windowed",windowed);
    set("outline",outline);
    for(auto row:looks){
#ifdef PAW_PACKS
        if(row.first>=count[Cats] && row.first<256)continue;
#endif
        g_key_file_set_integer_list(file,"looks",to_string(row.first).c_str(),row.second.data(),row.second.size());
    }
    for(int k=0;k<4;k++) {
        save_pick(file,keys[k],slots[k]);
        g_key_file_set_integer(file,keys[k],"volume",gain[k]);
    }
    if(has_previous)save_pick(file,"previous",previous);
#ifdef PAW_PACKS
    if(!has_previous && !previous_pack.empty())save_pick(file,"previous",previous);
    g_key_file_set_integer(file,"updates","automatic",check_updates);
    g_key_file_set_integer(file,"updates","source",update_source);
    g_key_file_set_int64(file,"updates","last_check",update_stamp);
    save_packs(file);
#endif
    gsize len=0;
    char* text=g_key_file_to_data(file,&len,nullptr);
    bool ok=g_file_set_contents_full((dir+"/settings.ini").c_str(),text,len,
        G_FILE_SET_CONTENTS_CONSISTENT,0600,nullptr);
    g_free(text);
    g_key_file_unref(file);
    return ok;
}
bool Resources::custom(const string& path,const string& save_to) {
    GStatBuf info{};
    int w=0,h=0;
    if(g_stat(path.c_str(),&info) || info.st_size>8*1024*1024 || info.st_size<8)return false;
    auto f=gdk_pixbuf_get_file_info(path.c_str(),&w,&h);
    if(!f || take(gdk_pixbuf_format_get_name(f))!="png" || w<1 || h<1 || w>4096 || h>4096)return false;
    GdkPixbuf *b=png(path,128);
    if(!b)return false;
    if(!save_to.empty()){
        gchar* data=nullptr;
        gsize len=0;
        bool ok=gdk_pixbuf_save_to_buffer(b,&data,&len,"png",nullptr,nullptr) &&
            g_file_set_contents_full(save_to.c_str(),data,len,G_FILE_SET_CONTENTS_CONSISTENT,0600,nullptr);
        g_free(data);
        if(!ok){g_object_unref(b);return false;}
    }
    g_clear_object(&toys[6]);
    toys[6]=b;
    return true;
}
bool Style::valid(const Look& v) const {
    if(std::find(patterns.begin(),patterns.end(),v[0])==patterns.end())return false;
    if(v[1]<0 || v[1]>(hair?1:0) || v[2]<0 || v[2]>4 || v[3]<0 || v[3]>4)return false;
    for(int i=0;i<9;i++)if(v[4+i] && ((uint32_t(v[4+i])>>24)!=255 || !allows(i)))return false;
    return true;
}
bool Resources::load_catalog(Settings& s,string* error) {
    auto invalid=[error](const string& path,const string& expected) {
        if(error)*error="invalid or missing key '"+path+"' (expected "+expected+")";
        return false;
    };
    if(error)error->clear();
    auto locales=get(catalog,"locales"),families=get(catalog,"groups"),all=get(catalog,"styles");
    if(items(locales)!=5)return invalid("locales","an array of five locale objects");
    if(items(families)<1)return invalid("groups","a non-empty array");
    if(!json_object_is_type(all,json_type_object))return invalid("styles","an object");
#ifdef PAW_PACKS
    int total=items(get(at(locales,0),"cat"));
    string packs_error;
    if(!packs.parse(get(catalog,"packKeys"),total,&packs_error)){
        if(error)*error=packs_error;
        return false;
    }
    if(items(families)>total)return invalid("groups","no more entries than available cat IDs");
#else
    int total=count[Cats];
#endif
    for(int j=0;j<items(locales);j++){
        auto locale=at(locales,j);
        string prefix="locales["+to_string(j)+"].";
        if(!json_object_is_type(locale,json_type_object))return invalid("locales["+to_string(j)+"]","an object");
        auto cats=get(locale,"cat"),moves=get(locale,"petMoves"),prints=get(locale,"prints");
        if(items(cats)!=total)return invalid(prefix+"cat","an array matching the catalog's cat count");
        if(items(moves)!=total)return invalid(prefix+"petMoves","an array matching the catalog's cat count");
        if(items(prints)<17)return invalid(prefix+"prints","an array with at least 17 entries");
        for(int k=0;k<total;k++){
            if(items(at(moves,k))!=13)return invalid(prefix+"petMoves["+to_string(k)+"]","an array of 13 action labels");
#ifdef PAW_PACKS
            auto name=at(cats,k);
            if(!json_object_is_type(name,json_type_string) || !*str(name))
                return invalid(prefix+"cat["+to_string(k)+"]","a non-empty string");
#endif
        }
    }
    group_of.assign(total,-1);
    line_of.resize(total);
    groups.clear();
    styles.clear();
    for(int j=0;j<items(families);j++){
        auto entry=at(families,j);
        string prefix="groups["+to_string(j)+"].";
        if(!json_object_is_type(entry,json_type_object))return invalid("groups["+to_string(j)+"]","an object");
        auto key=get(entry,"key"),zh=get(entry,"zh"),en=get(entry,"en"),lines=get(entry,"lines");
        if(!json_object_is_type(key,json_type_string) || !*str(key))return invalid(prefix+"key","a non-empty string");
        if(!json_object_is_type(zh,json_type_string))return invalid(prefix+"zh","a string");
        if(!json_object_is_type(en,json_type_string))return invalid(prefix+"en","a string");
        Group group{str(key),str(zh),str(en),{}};
        if(items(lines)==0)return invalid(prefix+"lines","a non-empty array");
        for(int k=0;k<items(lines);k++){
            auto line=at(lines,k);
            string line_prefix=prefix+"lines["+to_string(k)+"].";
            if(!json_object_is_type(line,json_type_object))return invalid(prefix+"lines["+to_string(k)+"]","an object");
            auto line_zh=get(line,"zh"),line_en=get(line,"en"),ids=get(line,"ids");
            if(!json_object_is_type(line_zh,json_type_string))return invalid(line_prefix+"zh","a string");
            if(!json_object_is_type(line_en,json_type_string))return invalid(line_prefix+"en","a string");
            Line set{str(line_zh),str(line_en),{}};
            if(items(ids)==0)return invalid(line_prefix+"ids","a non-empty array");
            for(int n=0;n<items(ids);n++){
                auto value=at(ids,n);
                string id_path=line_prefix+"ids["+to_string(n)+"]";
                if(!json_object_is_type(value,json_type_int))return invalid(id_path,"an integer cat ID");
                int id=json_object_get_int(value);
                if(id<0 || id>=total)return invalid(id_path,"a cat ID within the catalog range");
                if(group_of[id]!=-1)return invalid(id_path,"a cat ID not already assigned to another group");
                group_of[id]=j;
                line_of[id]=k;
                set.ids.push_back(id);
            }
            group.lines.push_back(std::move(set));
        }
        groups.push_back(std::move(group));
    }
    for(int id=0;id<total;id++)if(group_of[id]<0)
        return invalid("groups[].lines[].ids","an assignment for cat ID "+to_string(id));
    for(int k=0;k<3;k++)for(int i=0;i<size(k);i++){
        int id=Pick{k,i}.style_id();
        auto data=get(all,to_string(id).c_str());
        if(!data && k==Balls && i==15)continue;
        string prefix="styles."+to_string(id)+".";
        if(!json_object_is_type(data,json_type_object))return invalid("styles."+to_string(id),"a style object");
        auto look=get(data,"look"),palette=get(data,"palette"),parts=get(data,"parts"),patterns=get(data,"patterns");
        if(items(look)!=13)return invalid(prefix+"look","an array of 13 integers");
        if(items(palette)!=9)return invalid(prefix+"palette","an array of 9 integers");
        if(!json_object_is_type(parts,json_type_array))return invalid(prefix+"parts","an array");
        if(items(patterns)==0)return invalid(prefix+"patterns","a non-empty array");
        auto hair=get(data,"hair");
        if(!json_object_is_type(hair,json_type_boolean))return invalid(prefix+"hair","a boolean");
        Style style;
        style.hair=json_object_get_boolean(hair);
        for(int n=0;n<13;n++){
            if(!json_object_is_type(at(look,n),json_type_int))
                return invalid(prefix+"look["+to_string(n)+"]","an integer");
            style.original[n]=json_object_get_int(at(look,n));
        }
        for(int n=0;n<9;n++){
            if(!json_object_is_type(at(palette,n),json_type_int))
                return invalid(prefix+"palette["+to_string(n)+"]","an integer");
            style.palette[n]=json_object_get_int(at(palette,n));
        }
        for(int n=0;n<items(parts);n++){
            auto value=at(parts,n);
            if(!json_object_is_type(value,json_type_int))
                return invalid(prefix+"parts["+to_string(n)+"]","an integer part index");
            int part=json_object_get_int(value);
            if(part<0 || part>=9)return invalid(prefix+"parts["+to_string(n)+"]","an index from 0 to 8");
            style.parts.push_back(part);
        }
        for(int n=0;n<items(patterns);n++){
            auto value=at(patterns,n);
            if(!json_object_is_type(value,json_type_int))
                return invalid(prefix+"patterns["+to_string(n)+"]","an integer pattern index");
            int pattern=json_object_get_int(value);
            if(pattern<0 || pattern>113 || pattern==5 ||
               (pattern==17 && id!=6) || (pattern>=18 && (pattern-18)/8!=id))
                return invalid(prefix+"patterns["+to_string(n)+"]","a supported pattern index");
            for(int j=0;j<items(locales);j++){
                auto labels=get(at(locales,j),"prints");
                if(pattern>=items(labels) || !json_object_is_type(at(labels,pattern),json_type_string) ||
                   !json_object_get_string_len(at(labels,pattern)))
                    return invalid("locales["+to_string(j)+"].prints["+to_string(pattern)+"]","a non-empty label for the pattern");
            }
            style.patterns.push_back(pattern);
        }
        if(!style.valid(style.original))return invalid(prefix+"look","a valid default style compatible with patterns and parts");
        styles.emplace(id,std::move(style));
    }
    bind(s);
    return true;
}
void Resources::bind(Settings& s) const {
#ifdef PAW_PACKS
    s.bind(*this);
#endif
    // A corrupt entry must neither invalidate another preset nor reach
    // the renderer as an unchecked pattern, part, or transparent colour.
    for(auto it=s.looks.begin();it!=s.looks.end();){
        auto style=styles.find(it->first);
        int code=it->second[0];
        if(style!=styles.end() && code>=18 && code<=113 && (code-18)/8==it->first){
            const auto& active=style->second.patterns;
            if(std::find(active.begin(),active.end(),code)==active.end())it->second[0]=0;
        }
        // An explicit outfit can coincide with a newly published default.
        // Keep the user's choice when a later revision changes it again.
        bool discard=style==styles.end() || !style->second.valid(it->second);
#ifndef PAW_PACKS
        discard=discard || it->second==style->second.original;
#endif
        if(discard)
            it=s.looks.erase(it);
        else ++it;
    }
}
bool Resources::init(string dir,Settings& s) {
    root=dir+"/";
    string catalog_path=root+"Catalog.json";
    if(!g_file_test(catalog_path.c_str(),G_FILE_TEST_IS_REGULAR)) {
        g_printerr("PawCursor: missing required resource '%s'.\n",catalog_path.c_str());
        return false;
    }
    catalog=json_object_from_file(catalog_path.c_str());
    if(!catalog) {
        g_printerr("PawCursor: cannot read or parse resource '%s'.\n",catalog_path.c_str());
        return false;
    }
    string catalog_error;
    if(!load_catalog(s,&catalog_error)) {
        g_printerr("PawCursor: invalid resource catalog '%s': %s.\n",
                   catalog_path.c_str(),catalog_error.c_str());
        return false;
    }
    icon=png(root+"AppIcon.png",128);
    if(!icon) {
        g_printerr("PawCursor: missing, unreadable, or invalid image resource '%sAppIcon.png'.\n",root.c_str());
        return false;
    }
    for (int k=0;k<3;k++)for(int i=0;i<size(k);i++){
        auto path=root+"partner-"+to_string(k)+"-"+to_string(Pick{k,i}.art())+".png";
        auto b=png(path,152);
        if(!b){g_warning("Missing preview: %s",path.c_str());return false;}
        thumbs[k].push_back(b);
    }
    for(int i=0;i<6;i++){
        auto path=root+"toy-"+to_string(i)+".png";
        toys[i]=png(path,128);
        if(!toys[i]) {
            g_printerr("PawCursor: missing, unreadable, or invalid image resource '%s'.\n",path.c_str());
            return false;
        }
    }
    if(!s.dir.empty() && !custom(s.dir+"/toy.png") && s.toy==6)s.toy=0;
    return true;
}
Resources::~Resources() {
    for(auto& row:thumbs)for(auto b:row)g_object_unref(b);
    for(auto b:toys)if(b)g_object_unref(b);
    g_clear_object(&icon);
    if(catalog)json_object_put(catalog);
}
const char* App::word(const char* key,int index) const {
    auto obj=get(at(get(res.catalog,"locales"),prefs.lang),key);
    return str(index<0?obj:at(obj,index));
}
const char* App::name(Pick p) const {
    static const char* groups[]={"cat","bubu","balls","duo"};
    return word(groups[p.kind],p.index);
}
const char* App::move(Pick p,int action) const {
    if(p.kind!=Cats)return word("figMove",action);
    auto table=get(at(get(res.catalog,"locales"),prefs.lang),"petMoves");
    auto label=str(at(at(table,p.index),action));
    if(*label)return label;
    if(p.index==panda && (action==3 || action==8))return word(action==3?"chirp":"tailHug");
    return word("catMove",action);
}
}
