#include "paw.hpp"

namespace paw {
namespace {
int mask(guint button) { return button==1?1:button==3?2:button==2?4:0; }
void clip(cairo_t* cr,double w,double h,double r) {
    cairo_new_sub_path(cr);
    cairo_arc(cr,w-r,r,r,-G_PI_2,0);
    cairo_arc(cr,w-r,h-r,r,0,G_PI_2);
    cairo_arc(cr,r,h-r,r,G_PI_2,G_PI);
    cairo_arc(cr,r,r,r,G_PI,G_PI+G_PI_2);
    cairo_close_path(cr);
    cairo_clip(cr);
}
void glow(cairo_t* cr,double x,double y,double outer) {
    cairo_save(cr);
    cairo_translate(cr,x,y);
    cairo_scale(cr,outer,outer);
    cairo_move_to(cr,0,-1);
    cairo_curve_to(cr,.08,-.2,.3,-.1,1,0);
    cairo_curve_to(cr,.3,.1,.08,.2,0,1);
    cairo_curve_to(cr,-.08,.2,-.3,.1,-1,0);
    cairo_curve_to(cr,-.3,-.1,-.08,-.2,0,-1);
    cairo_fill(cr);
    cairo_restore(cr);
}
}
void Studio::events(GtkWidget* area) {
    gtk_widget_add_events(area,GDK_ENTER_NOTIFY_MASK|GDK_LEAVE_NOTIFY_MASK|GDK_POINTER_MOTION_MASK|
        GDK_BUTTON_PRESS_MASK|GDK_BUTTON_RELEASE_MASK|GDK_SCROLL_MASK|GDK_SMOOTH_SCROLL_MASK);
    g_signal_connect(area,"draw",G_CALLBACK(+[](GtkWidget* w,cairo_t* cr,gpointer data)->gboolean{
        auto ui=static_cast<Studio*>(data);
        ui->draw(w,cr,w==ui->mini_canvas);
        return TRUE;
    }),this);
    g_signal_connect(area,"event",G_CALLBACK(+[](GtkWidget*,GdkEvent* e,gpointer data)->gboolean{
        auto& a=static_cast<Studio*>(data)->a;
        if(e->type==GDK_LEAVE_NOTIFY){a.inside=false;a.held=0;return FALSE;}
        if(e->type!=GDK_ENTER_NOTIFY && e->type!=GDK_MOTION_NOTIFY && e->type!=GDK_BUTTON_PRESS &&
           e->type!=GDK_BUTTON_RELEASE && e->type!=GDK_SCROLL)return FALSE;
        a.inside=true;
        gdk_event_get_coords(e,&a.pointer.x,&a.pointer.y);
        if(e->type==GDK_BUTTON_PRESS) {
            int b=mask(e->button.button);
            a.held|=b;
            a.react(b,0);
        }
        if(e->type==GDK_BUTTON_RELEASE)a.held&=~mask(e->button.button);
        if(e->type==GDK_SCROLL){
            double dy=e->scroll.direction==GDK_SCROLL_SMOOTH?e->scroll.delta_y:
                      e->scroll.direction==GDK_SCROLL_UP?-1:e->scroll.direction==GDK_SCROLL_DOWN?1:0;
            if(dy)a.react(0,dy>0?120:-120);
        }
        return TRUE;
    }),this);
}
void Studio::draw(GtkWidget* area,cairo_t* cr,bool small) {
    double w=gtk_widget_get_allocated_width(area),h=gtk_widget_get_allocated_height(area);
    cairo_save(cr);
    double left,top,right,bottom;
    cairo_clip_extents(cr,&left,&top,&right,&bottom);
    cairo_rectangle(cr,left,top,right-left,bottom-top);
    cairo_clip(cr);
    clip(cr,w,h,small?0:17);
    auto gradient=cairo_pattern_create_linear(0,0,w*.43,h);
    cairo_pattern_add_color_stop_rgb(gradient,0,.31,.30,.34);
    cairo_pattern_add_color_stop_rgb(gradient,1,.24,.23,.27);
    cairo_set_source(cr,gradient);cairo_paint(cr);
    cairo_pattern_destroy(gradient);
    cairo_set_source_rgba(cr,.48,.47,.51,.5);
    cairo_move_to(cr,0,h*.81);
    cairo_curve_to(cr,w*.36,h*.68,w*.72,h*.87,w,h*.71);
    cairo_line_to(cr,w,h);cairo_line_to(cr,0,h);
    cairo_fill(cr);
    cairo_set_source_rgba(cr,.72,.39,.25,.34);
    glow(cr,.155*w,.26*h,9);
    glow(cr,.81*w,.185*h,6);
    cairo_set_source_rgba(cr,.78,.76,.80,.62);
    glow(cr,.855*w,.355*h,11);
    glow(cr,.21*w,.165*h,5);
    if(a.picture.front.pixels && (a.request.flags&Stage) && a.preview!=small) {
        cairo_scale(cr,w/a.request.width,h/a.request.height);
        blit(cr,a.picture.front,0,0,1);
        a.desk->paint_toy(cr,{});
    }
    cairo_restore(cr);
}
void Studio::show_mini() {
    if(!mini) {
        mini=gtk_application_window_new(a.application);
        gtk_style_context_add_class(gtk_widget_get_style_context(mini),"paw");
        gtk_window_set_title(GTK_WINDOW(mini),"PawCursor");
        gtk_window_set_default_size(GTK_WINDOW(mini),370,290);
        gtk_window_set_keep_above(GTK_WINDOW(mini),TRUE);
        auto v=gtk_box_new(GTK_ORIENTATION_VERTICAL,0);
        gtk_container_add(GTK_CONTAINER(mini),v);
        mini_canvas=gtk_drawing_area_new();
        gtk_widget_set_size_request(mini_canvas,230,190);
        gtk_box_pack_start(GTK_BOX(v),mini_canvas,TRUE,TRUE,0);
        events(mini_canvas);
        auto open=gtk_button_new_with_label(a.word("show"));
        gtk_box_pack_start(GTK_BOX(v),open,FALSE,FALSE,0);
        g_signal_connect(open,"clicked",G_CALLBACK(+[](GtkWidget*,gpointer p){
            static_cast<Studio*>(p)->a.open();
        }),this);
        g_signal_connect(mini,"delete-event",G_CALLBACK(+[](GtkWidget*,GdkEvent*,gpointer data)->gboolean{
            static_cast<Studio*>(data)->a.quit();
            return TRUE;
        }),this);
    }
    auto content=gtk_bin_get_child(GTK_BIN(mini));
    auto children=gtk_container_get_children(GTK_CONTAINER(content));
    gtk_button_set_label(GTK_BUTTON(g_list_last(children)->data),a.word("show"));
    g_list_free(children);
    gtk_widget_show_all(mini);
}
void Studio::clear() {
    if(win)gtk_widget_destroy(win);
    if(mini)gtk_widget_destroy(mini);
    win=mini=nullptr;
}
}
