#include "paw.hpp"
#include <dlfcn.h>
#include <gtk-layer-shell.h>

namespace paw {
namespace {
// The optional Wayland library must be loaded before GTK connects. Portable
// archives can still run on desktops which do not install gtk-layer-shell.
struct Layers {
    void *lib=nullptr;
#define LAYER(symbol) decltype(&gtk_layer_##symbol) symbol=nullptr
    LAYER(is_supported);
    LAYER(init_for_window);
    LAYER(set_namespace);
    LAYER(set_monitor);
    LAYER(set_layer);
    LAYER(set_anchor);
    LAYER(set_exclusive_zone);
    LAYER(set_keyboard_mode);
#undef LAYER
    bool load() {
        lib=dlopen("libgtk-layer-shell.so.0",RTLD_NOW|RTLD_GLOBAL);
        if(!lib)return false;
#define LOAD(symbol) symbol=reinterpret_cast<decltype(symbol)>(dlsym(lib,"gtk_layer_" #symbol)); if(!symbol)return false
        LOAD(init_for_window);
        LOAD(set_namespace);
        LOAD(set_monitor);
        LOAD(set_layer);
        LOAD(set_anchor);
        LOAD(set_exclusive_zone);
        LOAD(set_keyboard_mode);
        LOAD(is_supported);
#undef LOAD
        return true;
    }
} shell;
void transparent(GtkWidget* w) {
    auto win=GTK_WINDOW(w);
    gtk_window_set_title(win,"PawCursor • Overlay");
    gtk_window_set_decorated(win,FALSE);
    gtk_window_set_accept_focus(win,FALSE);
    gtk_window_set_focus_on_map(win,FALSE);
    gtk_window_set_skip_pager_hint(win,TRUE);
    gtk_window_set_skip_taskbar_hint(win,TRUE);
    gtk_window_set_keep_above(win,TRUE);
    gtk_widget_set_app_paintable(w,TRUE);
    auto visual=gdk_screen_get_rgba_visual(gtk_widget_get_screen(w));
    if(visual)gtk_widget_set_visual(w,visual);
    gtk_widget_realize(w);
    auto window=gtk_widget_get_window(w);
    gdk_window_set_pass_through(window,TRUE);
    auto empty=cairo_region_create();
    gtk_widget_input_shape_combine_region(w,empty);
    cairo_region_destroy(empty);
}
void draw_window(GtkWidget* w,Desktop* desktop,int id) {
    g_object_set_data(G_OBJECT(w),"plane",GINT_TO_POINTER(id));
    g_signal_connect(w,"draw",G_CALLBACK(+[](GtkWidget* widget,cairo_t* cr,gpointer data)->gboolean{
        static_cast<Desktop*>(data)->paint(cr,GPOINTER_TO_INT(g_object_get_data(G_OBJECT(widget),"plane")));
        return TRUE;
    }),desktop);
}
void hide_if(GtkWidget* w) { if(w && gtk_widget_get_visible(w))gtk_widget_hide(w); }
void drop(GtkWidget*& w) { if(w)gtk_widget_destroy(w); w=nullptr; }
GdkRectangle unite(GdkRectangle a,GdkRectangle b) {
    if(a.width<=0 || a.height<=0)return b;
    if(b.width<=0 || b.height<=0)return a;
    int x=min(a.x,b.x),y=min(a.y,b.y);
    int right=max(a.x+a.width,b.x+b.width),bottom=max(a.y+a.height,b.y+b.height);
    return {x,y,right-x,bottom-y};
}
void clip_damage(cairo_t* cr) {
    double x,y,right,bottom;
    cairo_clip_extents(cr,&x,&y,&right,&bottom);
    cairo_rectangle(cr,x,y,right-x,bottom-y);
    cairo_clip(cr);
}
}
void preferred_backend() {
    if(!env("WAYLAND_DISPLAY"))return;
    bool loaded=shell.load();
    if(env("GDK_BACKEND") || !env("DISPLAY"))return;
    string de=take(g_ascii_strdown(g_getenv("XDG_CURRENT_DESKTOP")?g_getenv("XDG_CURRENT_DESKTOP"):"",-1));
    bool xwayland=!loaded || de.find("gnome")!=string::npos || de.find("unity")!=string::npos ||
        de.find("cinnamon")!=string::npos;
    gdk_set_allowed_backends(xwayland?"x11,wayland":"wayland,x11");
}
bool Desktop::init() {
    auto display=gdk_display_get_default();
    x11=GDK_IS_X11_DISPLAY(display);
    wayland=!x11 || env("WAYLAND_DISPLAY") || !g_strcmp0(g_getenv("XDG_SESSION_TYPE"),"wayland");
    layer=GDK_IS_WAYLAND_DISPLAY(display) && shell.is_supported && shell.is_supported();
    if(x11)input_x11();
    describe();
    return true;
}
void Desktop::describe() {
    a.mode=mini()?"window":layer?"layer":wayland?"xwayland":"x11";
}
void Desktop::hide() {
    track(false);
    for(auto w:planes)hide_if(w);
    hide_if(sheet);
    hide_if(a.ui->mini);
    raised=0;
    trail.clear();
    toy=0;
}
void Desktop::clear() {
    hide();
    release_x11();
    if(iface)g_dbus_node_info_unref(iface);
    for(auto& w:planes)drop(w);
    drop(sheet);
}
void image(cairo_t* cr,GdkPixbuf* b,double x,double y,double size) {
    if(!b)return;
    int w=gdk_pixbuf_get_width(b),h=gdk_pixbuf_get_height(b);
    double s=size/max(w,h);
    cairo_save(cr);
    cairo_translate(cr,x-w*s/2,y-h*s/2);
    cairo_scale(cr,s,s);
    gdk_cairo_set_source_pixbuf(cr,b,0,0);
    cairo_pattern_set_filter(cairo_get_source(cr),CAIRO_FILTER_BEST);
    cairo_paint(cr);
    cairo_restore(cr);
}
void blit(cairo_t* cr,const Plane& p,double x,double y,double alpha) {
    if(!p.pixels || p.w<=0 || p.h<=0)return;
    auto surface=cairo_image_surface_create_for_data(p.pixels,CAIRO_FORMAT_ARGB32,p.w,p.h,p.stride);
    cairo_save(cr);
    cairo_rectangle(cr,x,y,p.width,p.height);
    cairo_clip(cr);
    cairo_translate(cr,x,y);
    cairo_scale(cr,p.width/p.w,p.height/p.h);
    cairo_set_source_surface(cr,surface,0,0);
    cairo_paint_with_alpha(cr,alpha);
    cairo_restore(cr);
    cairo_surface_destroy(surface);
}
void Desktop::accessory(Point p,int id) {
    toy=id;
    toy_pos=p;
    if(id==1 && a.prefs.trail && !a.prefs.reduced) {
        if(!trail.empty() && std::hypot(p.x-trail.back().x,p.y-trail.back().y)>180)trail.clear();
        trail.push_back(p);
        if(trail.size()>9)trail.erase(trail.begin());
    } else trail.clear();
    if(!toy)return;
    double x=p.x,y=p.y,r=x,b=y;
    for(auto v:trail) {
        x=min(x,v.x); y=min(y,v.y);
        r=max(r,v.x); b=max(b,v.y);
    }
    toy_origin={floor(x)-24,floor(y)-24};
    toy_width=int(ceil(r)+24-toy_origin.x);
    toy_height=int(ceil(b)+24-toy_origin.y);
}
void Desktop::paint_toy(cairo_t* cr,Point origin) {
    if(!toy)return;
    cairo_save(cr);
    // Fade the trail and its toy together with the companion, without an
    // extra surface or composite on ordinary fully visible frames.
    if(a.picture.alpha<1)cairo_push_group(cr);
    cairo_translate(cr,-origin.x,-origin.y);
    if(toy==1) {
        cairo_set_line_cap(cr,CAIRO_LINE_CAP_ROUND);
        for(size_t i=1;i<trail.size();++i) {
            double a=double(i)/trail.size();
            cairo_set_line_width(cr,1+4*a);
            cairo_set_source_rgba(cr,.99,.13,.25,.45*a);
            cairo_move_to(cr,trail[i-1].x,trail[i-1].y);
            cairo_line_to(cr,trail[i].x,trail[i].y);
            cairo_stroke(cr);
        }
    }
    image(cr,a.res.toys[toy],toy_pos.x,toy_pos.y,toy==1?19:36);
    if(a.picture.alpha<1) {
        cairo_pop_group_to_source(cr);
        cairo_paint_with_alpha(cr,a.picture.alpha);
    }
    cairo_restore(cr);
}
void Desktop::paint(cairo_t* cr,int part) {
    cairo_save(cr);
    clip_damage(cr);
    cairo_set_operator(cr,CAIRO_OPERATOR_CLEAR);
    cairo_paint(cr);
    cairo_set_operator(cr,CAIRO_OPERATOR_OVER);
    auto& f=a.picture;
    if(part<0) {
        blit(cr,f.back,f.back.left,f.back.top,f.alpha);
        blit(cr,f.front,f.front.left,f.front.top,f.alpha);
        paint_toy(cr,{});
    } else if(part<2) {
        auto& p=part==0?f.back:f.front;
        blit(cr,p,p.left-floor(p.left),p.top-floor(p.top),f.alpha);
    } else paint_toy(cr,toy_origin);
    cairo_restore(cr);
}
void Desktop::present() {
    auto rectangle=[](const Plane& p)->GdkRectangle {
        if(!p.pixels)return {};
        return {int(floor(p.left)),int(floor(p.top)),int(ceil(p.width))+1,int(ceil(p.height))+1};
    };
    GdkRectangle next[]={rectangle(a.picture.back),rectangle(a.picture.front),
        toy?GdkRectangle{int(toy_origin.x),int(toy_origin.y),toy_width,toy_height}:GdkRectangle{}};
    if(layer) {
        if(sheet && mapped_monitor!=monitor)drop(sheet);
        if(!sheet) {
            sheet=gtk_window_new(GTK_WINDOW_TOPLEVEL);
            auto w=GTK_WINDOW(sheet);
            shell.init_for_window(w);
            shell.set_namespace(w,"pawcursor");
            shell.set_monitor(w,monitor);
            shell.set_layer(w,GTK_LAYER_SHELL_LAYER_TOP);
            shell.set_keyboard_mode(w,GTK_LAYER_SHELL_KEYBOARD_MODE_NONE);
            for(auto edge:{GTK_LAYER_SHELL_EDGE_LEFT,GTK_LAYER_SHELL_EDGE_RIGHT,
                           GTK_LAYER_SHELL_EDGE_TOP,GTK_LAYER_SHELL_EDGE_BOTTOM})shell.set_anchor(w,edge,TRUE);
            shell.set_exclusive_zone(w,-1);
            transparent(sheet);
            draw_window(sheet,this,-1);
            // A hot-unplug can close a layer surface before our next tick.
            g_signal_connect(sheet,"destroy",G_CALLBACK(+[](GtkWidget*,gpointer data) {
                static_cast<Desktop*>(data)->sheet=nullptr;
            }),this);
            mapped_monitor=monitor;
        }
        if(!gtk_widget_get_visible(sheet))gtk_widget_show(sheet);
        // Invalidate only the union of each frame's old and new bounds.
        GdkRectangle redraw{};
        for(int i=0;i<3;++i) {
            redraw=unite(redraw,unite(damage[i],next[i]));
            damage[i]=next[i];
        }
        if(redraw.width>0 && redraw.height>0) {
            int width=gtk_widget_get_allocated_width(sheet);
            int height=gtk_widget_get_allocated_height(sheet);
            int x=max(0,redraw.x-2),y=max(0,redraw.y-2);
            int right=min(width,redraw.x+redraw.width+2);
            int bottom=min(height,redraw.y+redraw.height+2);
            if(right>x && bottom>y)
                gtk_widget_queue_draw_area(sheet,x,y,right-x,bottom-y);
        }
        return;
    }
    bool restack=now()-raised>1;
    for(int i=0;i<3;i++) {
        auto r=next[i];
        auto& w=planes[i];
        if(!r.width) { hide_if(w); continue; }
        if(!w) {
            w=gtk_window_new(GTK_WINDOW_POPUP);
            gtk_window_set_default_size(GTK_WINDOW(w),r.width,r.height);
            transparent(w);
            draw_window(w,this,i);
        }
        auto window=gtk_widget_get_window(w);
        int x=bounds.x+r.x,y=bounds.y+r.y;
        bool show=!gtk_widget_get_visible(w);
        if(show || damage[i].width!=r.width || damage[i].height!=r.height)
            gtk_window_resize(GTK_WINDOW(w),r.width,r.height);
        if(show || damage[i].x!=x || damage[i].y!=y)
            gtk_window_move(GTK_WINDOW(w),x,y);
        if(!gdk_screen_is_composited(gtk_widget_get_screen(w))) {
            // Classic X11 without a compositing manager: build a 1-bit
            // bounding shape from the actual frame so there is no black box.
            auto bitmap=cairo_image_surface_create(CAIRO_FORMAT_ARGB32,r.width,r.height);
            auto c=cairo_create(bitmap);
            paint(c,i);
            cairo_destroy(c);
            auto region=gdk_cairo_region_create_from_surface(bitmap);
            gtk_widget_shape_combine_region(w,region);
            cairo_region_destroy(region);
            cairo_surface_destroy(bitmap);
            g_object_set_data(G_OBJECT(w),"shaped",GINT_TO_POINTER(1));
        } else if(g_object_get_data(G_OBJECT(w),"shaped")) {
            g_object_set_data(G_OBJECT(w),"shaped",nullptr);
            gtk_widget_shape_combine_region(w,nullptr);
        }
        if(show) {
            gtk_widget_show(w);
            restack=true;
        }
        if(restack)gdk_window_raise(window);
        gtk_widget_queue_draw(w);
        damage[i]={x,y,r.width,r.height};
    }
    if(restack)raised=now();
}
}
