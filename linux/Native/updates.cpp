#ifdef PAW_PACKS
#include "paw.hpp"
#include <glib/gstdio.h>
#include <sys/stat.h>
#include <unistd.h>
#include <system_error>

// The managed bridge owns feed selection, signature verification, download
// tickets and package verification. GTK owns scheduling, consent and handoff.
namespace paw {
namespace {
constexpr int fetch_op=2,cancel_op=3,progress_op=4;
constexpr int gitee=1,github=2,deb=2,rpm=3,archive=4;
int64_t seconds_now(){return g_get_real_time()/G_USEC_PER_SEC;}
string source_name(int source){return source==gitee?"Gitee":"GitHub";}
string suffix(int format){return format==deb?".deb":format==rpm?".rpm":".tar.gz";}
bool valid_name(const string& name,int format) {
    return !name.empty() && name.size()<=240 && name.find('/')==string::npos &&
        name.find('\\')==string::npos && g_str_has_suffix(name.c_str(),suffix(format).c_str());
}
bool private_package(const string& path,const string& name,int64_t expected) {
    if(path.empty() || !g_path_is_absolute(path.c_str()) || path!=take(g_canonicalize_filename(path.c_str(),nullptr)))return false;
    string folder=take(g_path_get_dirname(path.c_str()));
    string parent=take(g_path_get_dirname(folder.c_str()));
    if(parent!=string(g_get_home_dir())+"/.cache/PawCursor/Updates" || path!=folder+"/"+name)return false;
    GStatBuf file{},dir{};
    return !g_lstat(folder.c_str(),&dir) && S_ISDIR(dir.st_mode) && dir.st_uid==geteuid() &&
        !(dir.st_mode&0077) && !g_lstat(path.c_str(),&file) && S_ISREG(file.st_mode) &&
        file.st_uid==geteuid() && file.st_nlink==1 && !(file.st_mode&0022) && file.st_size==expected;
}
void show_failure(const string& text) {
    auto msg=gtk_message_dialog_new(nullptr,GTK_DIALOG_DESTROY_WITH_PARENT,GTK_MESSAGE_WARNING,
                                    GTK_BUTTONS_CLOSE,"%s",text.c_str());
    gtk_window_set_title(GTK_WINDOW(msg),"PawCursor");
    g_signal_connect(msg,"response",G_CALLBACK(+[](GtkDialog* w,int,gpointer){gtk_widget_destroy(GTK_WIDGET(w));}),nullptr);
    gtk_widget_show_all(msg);
}
void open_package(const App& a,const string& path,int format) {
    // tar.gz is a portable installation. Show the directory, never execute
    // the archive, its contents or a shell. The OS handles DEB/RPM prompts.
    string target=format==archive?take(g_path_get_dirname(path.c_str())):path;
    string fallback=string(a.local(
        "无法自动打开。请在文件管理器中打开已验证的文件。","無法自動開啟。請在檔案管理員中開啟已驗證的檔案。",
        "Open the verified file in your file manager.",
        "ファイルマネージャーで確認済みのファイルを開いてください。",
        "파일 관리자에서 확인된 파일을 열어 주세요."))+"\n\n"+path;
    auto uri=take(g_filename_to_uri(target.c_str(),nullptr,nullptr));
    if(uri.empty()){show_failure(fallback);return;}
    // Only an owned string crosses this asynchronous boundary. The user
    // can close the studio or quit while a portal is launching the handler.
    g_app_info_launch_default_for_uri_async(uri.c_str(),nullptr,nullptr,
        [](GObject*,GAsyncResult* result,gpointer data){
            std::unique_ptr<string> message(static_cast<string*>(data));
            if(!g_app_info_launch_default_for_uri_finish(result,nullptr))show_failure(*message);
        },new string(fallback));
}
}

int Updates::region(const string& locale) {
    // The country component is independent of the UI language. In particular
    // zh_TW, zh_HK, zh_MO and an unqualified zh are not mainland China.
    auto tag=locale.substr(0,locale.find_first_of(".@"));
    auto parts=g_strsplit_set(tag.c_str(),"-_",-1);
    int source=github;
    for(int i=1;parts[0] && parts[i];i++){
        if(strlen(parts[i])!=2 && strlen(parts[i])!=3)continue;
        if(!g_ascii_strcasecmp(parts[i],"CN") || !strcmp(parts[i],"156"))source=gitee;
        break;
    }
    g_strfreev(parts);
    return source;
}
int Updates::target(const string& exe,bool deb_installed,const string& distro) {
    if(exe!="/opt/pawcursor/PawCursor")return archive;
    if(deb_installed)return deb;
    auto tags=g_strsplit_set(distro.c_str()," \t\n",-1);
    int format=archive;
    for(int i=0;tags[i] && format==archive;i++){
        string id=tags[i];
        if(id=="debian" || id=="ubuntu" || id=="linuxmint")format=deb;
        if(id=="rhel" || id=="fedora" || id=="centos" || id=="rocky" || id=="almalinux" ||
           id=="suse" || id=="sles" || id=="opensuse" || id=="opensuse-leap" ||
           id=="opensuse-tumbleweed" || id=="openEuler" || id=="openeuler")format=rpm;
    }
    g_strfreev(tags);
    return format;
}
bool Updates::due(const Settings& prefs,int64_t stamp) {
    return prefs.check_updates && (prefs.update_stamp<=0 || prefs.update_stamp>stamp ||
                                    stamp-prefs.update_stamp>=86400);
}
void Updates::init(App& app,const string& exe) {
    host=&app;
    for(const auto key:{"LC_ALL","LC_ADDRESS","LC_TIME","LC_MESSAGES","LANG"}){
        if(env(key)){preferred=region(g_getenv(key));break;}
    }
    string distro=take(g_get_os_info("ID"))+" "+take(g_get_os_info("ID_LIKE"));
    package=target(exe,g_file_test("/var/lib/dpkg/info/pawcursor.list",G_FILE_TEST_IS_REGULAR),distro);
    offline=!call || app.testing || env("PAW_DISABLE_UPDATES") || env("CI") ||
            env("GITHUB_ACTIONS") || env("PAW_QA_DIR") || env("PAW_QA_ROOT") || env("PAWCURSOR_PACK_TEST_DIR");
    if(offline)call=nullptr;
    schedule(9);
}
void Updates::schedule(int seconds) {
    if(timer){g_source_remove(timer);timer=0;}
    if(offline || !host->prefs.check_updates)return;
    timer=g_timeout_add_seconds(seconds,[](gpointer p)->gboolean{
        auto& updates=*static_cast<Updates*>(p);
        updates.timer=0;
        updates.check(Automatic);
        updates.schedule(900);
        return G_SOURCE_REMOVE;
    },this);
}
void Updates::configure(bool enabled,int source) {
    if(source<0 || source>2)return;
    auto& prefs=host->prefs;
    if(source!=prefs.update_source && busy())return;
    if((source!=prefs.update_source || !enabled) && !busy()){
        dismiss();
        phase=Phase::Idle;
        ticket=0;
    }
    prefs.update_source=source;
    prefs.check_updates=enabled;
    if(!enabled && background && phase==Phase::Checking)cancel();
    host->change();
    host->ui->update_status();
    schedule(9);
}
void Updates::check(Scope request) {
    if(offline || busy() || dialog || !call)return;
    int64_t stamp=seconds_now();
    bool silent=request==Automatic;
    if(silent && (!due(host->prefs,stamp) || host->pack_dialog || host->menu_open ||
                   gtk_grab_get_current()))return;
    scope=request;
    background=silent;
    ticket=actual=total=added=0;
    app_available=false;
    version.clear();filename.clear();download.clear();
    // The daily attempt covers both kinds. A manual check of one kind
    // must not suppress the next automatic check of the other kind.
    if(silent){
        host->prefs.update_stamp=stamp;
        host->change();
    }
    run(false);
}
void Updates::cancel() {
    if(!busy() || cancelled)return;
    cancelled=true;
    call(cancel_op,0,0,0,nullptr,0);
    host->ui->update_status();
}
void Updates::clear() {
    if(timer){g_source_remove(timer);timer=0;}
    if(poll){g_source_remove(poll);poll=0;}
    dismiss();
    if(worker.joinable()){
        // If quit raced the start of the managed operation, the first
        // cancellation can precede its token. Never leave a callback running
        // after paw_run returns and the managed runtime begins shutdown.
        while(!finished){
            call(cancel_op,0,0,0,nullptr,0);
            g_usleep(20000);
        }
        worker.join();
    }
}
void Updates::run(bool fetch) {
    if(offline || !call || busy() || (fetch && !ticket))return;
    int source=fetch?actual:host->prefs.update_source?host->prefs.update_source:preferred;
    int operation=fetch?fetch_op:int(scope);
    phase=fetch?Phase::Downloading:Phase::Checking;
    cancelled=false;
    progress=-1;
    finished=false;
    output.fill(0);
    try {
        worker=std::thread([this,operation,source]{
            length=call(operation,source,package,ticket,output.data(),int(output.size()));
            finished=true;
        });
    }catch(const std::system_error&){
        length=-1;complete();return;
    }
    host->ui->update_status();
    poll=g_timeout_add(160,[](gpointer p)->gboolean{
        auto& u=*static_cast<Updates*>(p);
        if(u.finished){
            u.poll=0;
            u.worker.join();
            u.complete();
            return G_SOURCE_REMOVE;
        }
        if(u.cancelled)u.call(cancel_op,0,0,0,nullptr,0);
        else if(u.phase==Phase::Downloading){
            int value=u.call(progress_op,0,0,0,nullptr,0);
            if(value!=u.progress){
                u.progress=clamp(value,-1,100);
                u.host->ui->update_status();
            }
            if(u.bar){
                if(value<0)gtk_progress_bar_pulse(GTK_PROGRESS_BAR(u.bar));
                else gtk_progress_bar_set_fraction(GTK_PROGRESS_BAR(u.bar),u.progress/100.);
            }
        }
        return G_SOURCE_CONTINUE;
    },this);
}
void Updates::dismiss() {
    if(!dialog)return;
    g_signal_handlers_disconnect_by_data(dialog,this);
    gtk_widget_destroy(dialog);
    dialog=bar=nullptr;
}
void Updates::complete() {
    bool fetch=phase==Phase::Downloading;
    if(fetch)dismiss();
    bool handoff=false,prompt=false;
    auto data=reinterpret_cast<const char*>(output.data());
    auto result=length>0 && length<int(output.size()) && !data[length] &&
        g_utf8_validate(data,length,nullptr)?json_tokener_parse(data):nullptr;
    auto field=[result](const char* key){return result?get(result,key):nullptr;};
    auto text=[&](const char* key)->string {
        auto value=field(key);
        if(!json_object_is_type(value,json_type_string))return {};
        auto s=str(value);
        int n=json_object_get_string_len(value);
        if(!g_utf8_validate(s,n,nullptr) || strpbrk(s,"\n\r\t"))return {};
        return s;
    };
    auto integer=[&](const char* key) {
        auto value=field(key);
        return json_object_is_type(value,json_type_int)?json_object_get_int(value):-1;
    };
    string state=text("status"),origin=text("source"),kind=text("kind");
    string name=text("name"),release=text("version");
    int site=origin=="gitee"?gitee:origin=="github"?github:0;
    int handle=integer("ticket"),number=integer("count"),extra=integer("newCount");
    int64_t size=json_object_is_type(field("bytes"),json_type_int)?json_object_get_int64(field("bytes")):0;
    bool packs=kind=="companions";
    bool valid=packs?scope!=Application && !name.empty() && number>0 &&
        extra>=0 && extra<=number && (scope!=Automatic || extra==0):
        kind=="app" && scope!=Companions && !release.empty() && valid_name(name,package);
    bool same=fetch && valid && site && handle==ticket && release==version &&
              name==filename && bytes==size;
    // The bridge consumes a ticket before it starts downloading, including
    // failed and cancelled downloads. A retry must check and ask again.
    if(fetch)ticket=0;
    // Installation may have won a race with cancellation. The watcher
    // applies the new catalog; companion replies never authorize a file URI.
    if(same && packs && state=="installed" && number==total && extra==added){
        actual=site;
        phase=Phase::Installed;
        prompt=true;
    }else if(cancelled || state=="cancelled"){
        phase=Phase::Idle;
    }else if(fetch){
        if(same && !packs && state=="downloaded" && private_package(text("path"),name,size)){
            actual=site;
            download=text("path");
            phase=Phase::Verified;
            handoff=true;
        }else{
            phase=Phase::Retry;
            prompt=true;
        }
    }else if(state=="current"){
        actual=site;
        phase=Phase::Latest;
    }else if(state=="available" && valid && site && size>0 && handle>0){
        scope=packs?Companions:Application;
        actual=site;
        bytes=size;
        version=release;
        filename=name;
        ticket=handle;
        total=packs?number:0;
        added=packs?extra:0;
        app_available=packs && json_object_get_boolean(field("appAvailable"));
        phase=Phase::Available;
        prompt=true;
    }else{
        phase=background?Phase::Idle:Phase::CheckFailed;
    }
    if(result)json_object_put(result);
    host->ui->update_status();
    if(prompt)confirm();
    if(handoff && !host->testing){
        if(package==archive)confirm();
        open_package(*host,download,package);
    }
}
void Updates::present(Scope request) {
    host->ui->page=3;
    if(host->preview)host->ui->view();
    host->open();
    if(!busy())action(request);
}
void Updates::action(Scope request) {
    if(offline || request==Automatic)return;
    if(busy()){
        if(scope==request)cancel();
        return;
    }
    if(dialog && scope==request){gtk_window_present(GTK_WINDOW(dialog));return;}
    if(dialog)dismiss();
    if(scope==request && phase==Phase::Available){
        background=false;
        confirm();
    }else check(request);
}
void Updates::confirm() {
    if(dialog || offline)return;
    auto& a=*host;
    bool retry=phase==Phase::Retry;
    bool packs=scope==Companions;
    bool ready=phase==Phase::Verified || phase==Phase::Installed;
    bool working=phase==Phase::Downloading;
    string title=packs?string(a.local("小伙伴更新","小夥伴更新","Companion updates","仲間の更新","친구 업데이트"))+
        " · "+to_string(total):"PawCursor "+version;
    const char* explanation;
    if(ready && packs){
        explanation=a.local("已安装。小伙伴会自动刷新，未保存的搭配将在确认或放弃后刷新。",
            "已安裝。小夥伴會自動重新整理，未儲存的搭配會在確認或放棄後重新整理。",
            "Installed. Companions refresh automatically, after you finish any unsaved outfit edits.",
            "インストールしました。編集中の着せ替えを確定または破棄すると、自動的に反映されます。",
            "설치했어요. 저장하지 않은 꾸미기를 완료하거나 취소하면 자동으로 반영돼요.");
    }else if(ready){
        explanation=a.local("已验证。请先退出 PawCursor，再将压缩包完整解压到新文件夹，启动其中的 PawCursor。",
            "已驗證。請先結束 PawCursor，再將壓縮檔完整解壓縮至新資料夾，啟動其中的 PawCursor。",
            "Verified. Quit PawCursor, extract the whole archive into a new folder, then start PawCursor from there.",
            "確認済みです。PawCursor を終了し、新しいフォルダーにすべて展開して起動してください。",
            "검증이 완료됐어요. PawCursor를 종료한 후 새 폴더에 모두 풀고 거기서 실행하세요.");
    }else if(working){
        explanation=a.local("正在下载并验证，请稍候。","正在下載並驗證，請稍候。","Downloading and verifying…",
                            "ダウンロードして検証しています…","다운로드 및 검증 중…");
    }else if(packs && retry){
        explanation=a.local("小伙伴下载或安装失败。请检查网络并重试。","小夥伴下載或安裝失敗。請檢查網路並重試。",
            "Could not download or install companions. Check your connection and retry.",
            "仲間のダウンロードまたはインストールに失敗しました。接続を確認し再試行してください。",
            "친구 다운로드 또는 설치에 실패했어요. 연결을 확인하고 다시 시도하세요.");
    }else if(retry){
        explanation=a.local("下载或验证失败，未打开文件。请检查网络后重试。",
                            "下載或驗證失敗，未開啟檔案。請檢查網路後重試。",
                            "Download or verification failed. No file was opened. Check your connection and retry.",
                            "ダウンロードまたは検証に失敗しました。接続を確認して再試行してください。",
                            "다운로드 또는 검증 실패로 파일을 열지 않았어요. 연결을 확인하고 다시 시도하세요.");
    }else if(packs){
        explanation=a.local("将下载、验证并安装下列小伙伴。已安装的小伙伴会更新，当前选择不变。",
            "將下載、驗證並安裝下列小夥伴。已安裝的小夥伴會更新，目前選擇不變。",
            "Download, verify and install these companions? Existing companions will be updated. Your selection stays the same.",
            "以下の仲間をダウンロード、検証してインストールします。既存の仲間を更新し、選択は維持します。",
            "아래 친구들을 다운로드하고 검증한 후 설치할까요? 기존 친구는 업데이트되며 현재 선택은 유지돼요.");
    }else if(package==archive){
        explanation=a.local("发现新版。下载并验证后会打开所在文件夹，请手动解压便携版。",
            "發現新版。下載並驗證後會開啟所在資料夾，請手動解壓縮可攜版。",
            "An update is available. After verification the folder will open. Extract the portable version manually.",
            "更新があります。検証後にフォルダーが開きます。ポータブル版を手動で展開してください。",
            "업데이트가 있어요. 검증 후 폴더가 열리면 휴대용 버전을 직접 압축 해제하세요.");
    }else{
        explanation=a.local("发现新版。下载并验证后会交给系统打开，请按系统提示确认安装，完成后重启 PawCursor。",
            "發現新版。下載並驗證後會交由系統開啟，請依提示確認安裝，完成後重新啟動 PawCursor。",
            "An update is available. Your system will open the verified package. Confirm installation there and restart PawCursor.",
            "更新があります。検証後にシステムでパッケージを開きます。インストールを確認し、PawCursor を再起動してください。",
            "업데이트가 있어요. 검증된 패키지를 시스템에서 열면 설치를 확인하고 PawCursor를 다시 시작하세요.");
    }
    string detail=explanation;
    if(packs && added>0){
        detail+="\n"+string(a.local("其中新增","其中新增","New companions","新しい仲間","새 친구"))+
                " · "+to_string(added);
    }
    if(packs && app_available && !working){
        detail+="\n"+string(a.local("主程序也有新版，请在「检查主程序更新」中查看。",
            "主程式也有新版，請在「檢查主程式更新」中查看。",
            "An app update is also available. Choose “Check app updates” to view it.",
            "アプリの更新もあります。「アプリの更新を確認」からご覧ください。",
            "앱 업데이트도 있어요. ‘앱 업데이트 확인’에서 확인하세요."));
    }
    detail+="\n\n"+source_name(actual)+"  ·  "+take(g_format_size(bytes))+"\n"+
            (ready && !packs?download:filename);
    dialog=gtk_message_dialog_new(a.preview?GTK_WINDOW(a.ui->win):nullptr,GTK_DIALOG_DESTROY_WITH_PARENT,
        retry?GTK_MESSAGE_WARNING:GTK_MESSAGE_INFO,GTK_BUTTONS_NONE,"%s",title.c_str());
    gtk_message_dialog_format_secondary_text(GTK_MESSAGE_DIALOG(dialog),"%s",detail.c_str());
    gtk_window_set_title(GTK_WINDOW(dialog),"PawCursor");
    gtk_window_set_application(GTK_WINDOW(dialog),a.application);
    gtk_window_set_focus_on_map(GTK_WINDOW(dialog),!background);
    auto cancel_text=working?a.local("取消","取消","Cancel","キャンセル","취소"):
        ready?a.local("完成","完成","Done","完了","완료"):
        a.local("稍后","稍後","Later","あとで","나중에");
    gtk_dialog_add_button(GTK_DIALOG(dialog),cancel_text,GTK_RESPONSE_CANCEL);
    if(working){
        bar=gtk_progress_bar_new();
        gtk_box_pack_start(GTK_BOX(gtk_dialog_get_content_area(GTK_DIALOG(dialog))),bar,FALSE,FALSE,10);
    }else if(!ready){
        if(!background && !retry)gtk_dialog_add_button(GTK_DIALOG(dialog),
            a.local("重新检查","重新檢查","Check again","再確認","다시 확인"),GTK_RESPONSE_APPLY);
        auto accept=retry?a.local("重新检查","重新檢查","Check again","再確認","다시 확인"):
            packs?a.local("下载并安装","下載並安裝","Download and install","ダウンロードしてインストール","다운로드 및 설치"):
            package==archive?a.local("下载压缩包","下載壓縮檔","Download archive","ダウンロード","다운로드"):
            a.local("下载并打开","下載並開啟","Download and open","ダウンロードして開く","다운로드 후 열기");
        gtk_dialog_add_button(GTK_DIALOG(dialog),accept,GTK_RESPONSE_ACCEPT);
    }
    gtk_dialog_set_default_response(GTK_DIALOG(dialog),GTK_RESPONSE_CANCEL);
    g_signal_connect(dialog,"response",G_CALLBACK(+[](GtkDialog*,int response,gpointer data){
        auto& u=*static_cast<Updates*>(data);
        u.dismiss();
        if(u.phase==Phase::Downloading){u.cancel();return;}
        if(response==GTK_RESPONSE_APPLY || (response==GTK_RESPONSE_ACCEPT && !u.ticket)){
            u.check(u.scope);
            return;
        }
        if(response!=GTK_RESPONSE_ACCEPT || u.phase!=Phase::Available)return;
        // This explicit consent is the sole entry to package downloads.
        u.background=false;
        u.run(true);
        if(u.phase==Phase::Downloading)u.confirm();
    }),this);
    gtk_widget_show_all(dialog);
}
const char* Updates::caption(Scope request,bool dynamic) const {
    auto& a=*host;
    bool packs=request==Companions;
    if(dynamic && busy() && request==scope)return a.local("取消","取消","Cancel","キャンセル","취소");
    if(dynamic && request==scope && phase==Phase::Available)
        return packs?a.local("查看小伙伴更新","查看小夥伴更新","View companion updates","仲間の更新を表示","친구 업데이트 보기"):
            a.local("查看主程序更新","查看主程式更新","View app update","アプリの更新を表示","앱 업데이트 보기");
    return packs?a.local("检查小伙伴更新","檢查小夥伴更新","Check companion updates","仲間の更新を確認","친구 업데이트 확인"):
        a.local("检查主程序更新","檢查主程式更新","Check app updates","アプリの更新を確認","앱 업데이트 확인");
}
string Updates::status() const {
    auto& a=*host;
    if(offline)return a.local("当前会话已关闭在线检查。","此工作階段已關閉線上檢查。",
        "Update checks are disabled for this session.","このセッションでは更新確認が無効です。","이번 세션에서는 업데이트 확인이 꺼져 있어요.");
    if(cancelled && busy())return a.local("正在取消…","正在取消…","Cancelling…","キャンセル中…","취소 중…");
    string site=actual?"  ·  "+source_name(actual):"";
    string subject=scope==Companions?string(a.local("小伙伴","小夥伴","Companions","仲間","친구"))+" · ":
        scope==Application?"PawCursor · ":"";
    switch(phase){
        case Phase::Checking:return subject+a.local("正在检查更新…","正在檢查更新…","Checking for updates…","更新を確認中…","업데이트 확인 중…");
        case Phase::Latest:return subject+a.local("已是最新版本","已是最新版本","Up to date","最新バージョンです","최신 버전입니다")+site;
        case Phase::Available:
            if(scope==Companions)return subject+to_string(total)+site+" · "+filename;
            return subject+a.local("可更新至","可更新至","Available","更新できます","업데이트 가능")+" "+version+site;
        case Phase::Downloading:return string(a.local("下载并验证中","下載並驗證中","Downloading and verifying","検証中","다운로드 및 검증 중"))+
                                        (progress>=0?"  "+to_string(progress)+"%":"…");
        case Phase::Installed:return subject+a.local("已安装","已安裝","Installed","インストール済み","설치됨")+site+" · "+filename;
        case Phase::Verified:return a.local("已验证","已驗證","Verified","確認済み","검증 완료")+site+"  ·  "+filename;
        case Phase::Retry:return subject+a.local("下载或验证失败，请重试。","下載或驗證失敗，請重試。","Download or verification failed. Try again.",
                                        "ダウンロードまたは検証失敗。再試行してください。","다운로드 또는 검증에 실패했어요. 다시 시도하세요.");
        case Phase::CheckFailed:return subject+a.local("检查失败，请确认网络后重试。","檢查失敗，請確認網路後重試。",
            "Could not check for updates. Check your connection and retry.","更新の確認に失敗しました。接続を確認し再試行してください。","업데이트 확인 실패. 연결을 확인하고 다시 시도하세요.");
        default:return a.local("仅在你确认后下载，首选来源不可用时切换备用来源。","僅在你確認後下載，首選來源無法使用時切換備用來源。",
            "Downloads need your approval. A second source is used if needed.",
            "ダウンロードには確認が必要です。接続できない場合は別の配信元を使います。",
            "확인 후에만 다운로드하며 필요하면 다른 출처를 사용해요.");
    }
}
}
#endif
