using System;
using System.Drawing;

namespace Pocket
{
    // A single set of flags is shared by all hosts. Zero is the migration
    // default: let selections pass, keep text legible and mark exact clicks.
    internal sealed class ClassicFollow
    {
        public const int AllowDrag=1, ShowOnText=2, HideOnText=4, NoMark=8;
        public static int Sanitize(int flags)
        {
            return flags<0 || flags>15 || (flags&6)==6 ? 0 : flags;
        }

        Vec pressAt, parked, click;
        bool pressed, holding, left, below;
        double held, textTime, wheelTime, ink;
        public bool Protected { get; private set; }
        public bool Hidden { get; private set; }
        public bool Near { get; private set; }
        public double Side { get { return left?-1:1; } }
        public Vec Anchor { get; private set; }

        // Each desktop supplies native cursor classification. Keep clearance
        // out of the gait integrator, so yielding never changes the stride.
        double opacity=1, padPress, away;
        bool startedHere, downBefore;
        Vec separation, bodyCenter, lastText;
        public byte Opacity { get { return (byte)Math.Round(255*opacity); } }
        public void Track(ref FrameInput f,Vec cursor,double dpi,int flags,bool keepClear,bool movingUp)
        {
            double dt=MathEx.Clamp(f.dt,.001,.1);
            if(f.reset)
            {
                startedHere=downBefore=false;
                held=away=ink=padPress=textTime=0;
                separation=new Vec();
                parked=bodyCenter=cursor;
                opacity=1;
            }
            bool fine=f.textPointer || f.precision;
            // Compositors may not expose the pointer at all. Leave a quiet
            // companion parked in that case, distinct from an explicitly
            // hidden system cursor on a desktop with pointer information.
            bool blocked=(f.noPointer && !f.shapeUnavailable) || f.menu || f.obscured;
            bool down=f.leftHeld;
            if(!down)startedHere=false;
            if(down && !downBefore)
            {
                startedHere=!blocked && !f.noPointer && !fine && !f.busy && (f.press&1)!=0;
                pressAt=cursor;
                held=0;
            }
            downBefore=down;
            held=down?held+dt:0;
            // Crossing a word while carrying an object isn't a text selection.
            bool carried=down && startedHere && (f.dragging || held>=.22 || (cursor-pressAt).Length>4*dpi);
            bool guarded=(flags&AllowDrag)==0;
            // With no cursor shape, a drag could be a text selection.
            // Only guard a real drag. Ordinary clicks still get their swat.
            bool selecting=down && guarded && (!startedHere || (f.shapeUnavailable && f.dragging));
            if(selecting)carried=false;
            bool special=(fine || selecting) && !carried;
            bool hide=blocked || (special && (flags&HideOnText)!=0);
            // Leaving a line upwards puts the trailing body back over the
            // text. Give it a moment to clear the line. Any new interaction
            // cancels the grace period immediately.
            if(hide && f.textPointer && !blocked && keepClear)
            {
                textTime=.32;
                lastText=cursor;
            }
            else if(textTime>0)
            {
                textTime=Math.Max(0,textTime-dt);
                double dy=lastText.Y-cursor.Y;
                bool clearing=movingUp && keepClear && (flags&HideOnText)!=0 && !blocked && !down &&
                    f.press==0 && f.scroll==0 && f.volume==0 && Math.Abs(lastText.X-cursor.X)<68*dpi &&
                    dy>0 && dy<103*f.unit+16*dpi && opacity<=0;
                if(!clearing)textTime=0;
                if(textTime>0)hide=true;
            }
            bool wait=f.noPointer || hide || selecting || (special && (flags&ShowOnText)==0);
            if(f.reset && hide)opacity=0;
            if(!hide && opacity<=0)
            {
                // Come back at the live cursor, never race in from a hidden window.
                f.reset=true;
                parked=cursor;
                separation=new Vec();
                away=0;
            }
            opacity=f.reduced?(hide?0:1):MathEx.Sat(opacity+(hide?-dt:dt)/.12);
            Hidden=hide;
            Protected=wait || f.reduced;
            Near=!Protected;
            ink=Math.Max(0,ink-dt);
            if(Protected)
            {
                f.press=f.scroll=f.volume=0;
                f.grab=false;
                ink=0;
            }
            else
            {
                f.grab=carried && f.canGrab;
                if(f.press!=0 && (flags&NoMark)==0){click=cursor;ink=.12;}
            }
            if((flags&NoMark)!=0)ink=0;
            if(!hide && !selecting)parked=cursor;
            Anchor=parked;
            // Opt-in sidestep for editors. The default is to clear a field.
            double lift=wait && !hide && !blocked ? 44*dpi:0;
            away=MathEx.Damp(away,lift,23,dt);
            Anchor=new Vec(Anchor.X,Anchor.Y-away);
        }

        public Vec Display(Vec foot,Vec cursor,RectangleF work,double unit,double dt,
            bool reset,bool keepClear,bool carrying,bool resting,double strike,double pointerTail)
        {
            Vec offset=foot-cursor;
            double span=Math.Max(.001,offset.Length);
            Vec ray=offset*(1/span);
            double blend=MathEx.Sat(span/(unit*12));
            padPress=MathEx.Damp(padPress,carrying?1:0,14,dt);
            double room=Math.Min(12*unit,.4*span)*(1-padPress);
            // Body envelope measured from the floor. Only reserve height when
            // the pointer is ABOVE the feet. Side travel stays close to the tip.
            double clearance=0;
            if(keepClear && ray.Y>0 && !carrying)
            {
                double w=ray.X/65, h=ray.Y/100;
                double outline=unit/Math.Sqrt(Math.Sqrt(w*w*w*w+h*h*h*h));
                // The pointer extends below its hotspot. Only the part
                // aligned with an upward motion needs room above the ears.
                double up=ray.Y*ray.Y;
                outline+=pointerTail*up*up;
                clearance=Math.Max(0,outline-span-room)*blend;
            }
            Vec desired=ray*clearance;
            if(reset)separation=desired;
            else if(!resting)separation+=(desired-separation)*(1-Math.Exp(-dt/.09));
            // As a paw lands, the paw pad itself marks the hotspot.
            // Never collapse the head clearance on an upward swat. Only
            // the small gap in front of the toe is within reach of a step.
            Vec gap=ray*room+separation;
            Vec draw=foot+gap-gap.Limit(16*unit)*strike;
            return new Vec(Fit(draw.X,work.Left+54*unit,work.Right-54*unit),
                Fit(draw.Y,work.Top+82*unit,work.Bottom-14*unit));
        }

        public Vec TrackFigure(Partner role,RectangleF work,double u,double dt,bool reset)
        {
            double half=role.Group?53:Wardrobe.Height(role.ArtId)*.5;
            Vec start=Anchor+new Vec(role.Group || role.Duo?0:28*u,-(half+12)*u);
            if(reset)bodyCenter=start;
            // Front-facing companions keep their feet below their centre of
            // mass. A small amount of side travel lets the pointer pass them.
            double x=MathEx.Clamp(bodyCenter.X,Anchor.X-38*u,Anchor.X+38*u);
            double y=MathEx.Clamp(bodyCenter.Y,start.Y-16*u,start.Y+10*u);
            double margin=(role.Group?134:role.Duo?90:45)*u;
            bodyCenter=new Vec(Fit(MathEx.Damp(x,Anchor.X,9,dt),work.Left+margin,work.Right-margin),
                Fit(MathEx.Damp(y,start.Y,27,dt),work.Top+half*u,work.Bottom-(half+6)*u));
            return bodyCenter;
        }

        public void Begin(ref FrameInput f,Vec cursor,RectangleF work,double dpi,int policy)
        {
            if(f.reset)
            {
                pressed=holding=left=below=false;
                held=textTime=wheelTime=ink=0;
            }
            double dt=MathEx.Clamp(f.dt,.001,.1);
            ink=Math.Max(0,ink-dt);
            wheelTime=Math.Max(0,wheelTime-dt);
            bool guard=(policy&AllowDrag)==0;
            bool edit=f.textPointer;
            // Only a caret on this line counts. A background editor may
            // continue to own the caret while the pointer is on its toolbar.
            if(!f.caret.IsEmpty)
            {
                RectangleF r=f.caret;
                r.Inflate((float)(18*dpi),(float)(3*dpi));
                edit|=r.Contains((float)cursor.X,(float)cursor.Y);
            }
            textTime=edit?.10:(f.press!=0?0:Math.Max(0,textTime-dt));
            bool text=textTime>0 && (policy&ShowOnText)==0;
            Hidden=text && (policy&HideOnText)!=0;
            if(guard)
            {
                if((f.press&1)!=0 && f.leftHeld)
                {
                    pressAt=cursor; pressed=true; held=0;
                    f.press&=~1;
                }
                if(pressed)
                {
                    held+=dt;
                    if((cursor-pressAt).Length>5*dpi || held>.22 || (f.press&6)!=0)pressed=false;
                }
            }
            else pressed=false;
            bool selecting=guard && (f.dragging || f.grab || f.precision || f.menu ||
                (f.leftHeld && !pressed));
            Protected=selecting || text || f.noPointer;
            if(Protected || f.reduced)
            {
                pressed=false;
                f.press=f.scroll=f.volume=0;
                f.grab=false;
                ink=0;
            }
            else if(guard)
            {
                // Preserve down/up within the same frame. A drag ending or
                // a long press must never turn into a slap on mouse-up.
                if(!f.leftHeld && pressed){f.press|=1;pressed=false;}
                if(f.scroll!=0)
                {
                    pressed=false;
                    if(wheelTime>0 || f.press!=0 || f.leftHeld)f.scroll=0;
                    wheelTime=.4;
                }
            }
            if(f.press!=0 && (policy&NoMark)==0){click=cursor;ink=.235;}
            if((policy&NoMark)!=0)ink=0;
            // Freeze the reference point for the whole drag, rather than
            // chasing the selection. Release is synchronous, with no tail.
            bool keep=selecting || f.noPointer;
            if(!holding || !keep)parked=cursor;
            holding=keep;
            Anchor=keep?parked:cursor;
            Near=!Protected;
            // Hysteresis only at the outer edges. Crossing the middle of a
            // display or reversing course never flips a companion.
            double u=Math.Max(.25,f.unit);
            double margin=Math.Min(99*u,work.Width*.42);
            if(Anchor.X>work.Right-margin)left=true;
            else if(Anchor.X<work.Right-margin-35*u || Anchor.X<work.Left+margin)left=false;
            if(Anchor.Y<work.Top+124*u)below=true;
            else if(Anchor.Y>work.Top+147*u)below=false;
        }

        public Vec Foot(double u,double reach,RectangleF work)
        {
            // The pointer lies at the contact pad on the projected ground.
            double step=reach*Math.Sqrt(.5);
            double x=Anchor.X+Side*step*u;
            double y=Anchor.Y-step*Axes.Below*u;
            if(!Near)y=Anchor.Y+(below?120:-39)*u;
            return new Vec(Fit(x,work.Left+62*u,work.Right-62*u),
                Fit(y,work.Top+83*u,work.Bottom-16*u));
        }
        static double Fit(double a,double lo,double hi)
        {
            return lo>hi?(lo+hi)*.5:MathEx.Clamp(a,lo,hi);
        }
        public Vec FigureCenter(Partner role,double u)
        {
            double half=Wardrobe.Height(role.ArtId)*.5;
            double h=role.Group?53:half;
            return Anchor+new Vec(role.Group || role.Duo?0:Side*39*u,
                (Near?-h-12:below?h+36:-h-39)*u);
        }
        // Draw into the existing click-through surface. Never replace the
        // OS cursor, intercept input or create a second topmost window.
        public void Paint(Graphics g,double x,double y,double dpi)
        {
            if(ink<=0 || Hidden)return;
            float r=(float)(Math.Max(1,dpi)*4.25);
            float cx=(float)(click.X-x),cy=(float)(click.Y-y);
            if(cx < -r-4 || cy < -r-4)return;
            int alpha=(int)(230*Math.Min(1,ink/.055));
            using(var edge=new Pen(Color.FromArgb(alpha,24,27,39),(float)(3*dpi)))
            using(var light=new Pen(Color.FromArgb(alpha,255,255,255),(float)(1.45*dpi)))
            {
                g.DrawEllipse(edge,cx-r,cy-r,2*r,2*r);
                g.DrawEllipse(light,cx-r,cy-r,2*r,2*r);
            }
        }
    }
}
