using System;
using System.Drawing;

namespace Pocket
{
    internal static class ClassicChecks
    {
        static void Need(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException("Classic: "+message);
        }
        static readonly RectangleF Work=new RectangleF(-2150,-380,2120,1280);
        static double maxGap,maxError;
        static int points,impacts;
        static FrameInput Frame(Vec p,int tick,int hz,double unit)
        {
            return new FrameInput{x=p.X,y=p.Y,time=1+tick/(double)hz,dt=1d/hz,unit=unit,reset=tick==0};
        }
        static void Follow(int hz,int size,float dpi,int kind,int id)
        {
            var role=Partner.New(kind,id);
            role.Size=size;role.Spot=Partner.Classic;
            Partner saved;
            Need(Partner.TryRead(role.Serialize(),out saved) && saved.Equals(role),"preference round trip");
            var guide=new DesktopGuide();
            var cat=new Kitten();
            var cast=new Companions();
            double unit=role.CatScale*dpi;
            Vec home=new Vec(-1160,270),offset=new Vec(),mate=new Vec();
            for(int i=0;i<hz*3;i++)
            {
                Vec point=i<hz*2?home:new Vec(home.X+(i%2==0?-420:440),home.Y+140*Math.Sin(i));
                var f=Frame(point,i,hz,unit);
                if(kind==0)guide.Cat(cat,role,Work,dpi,f);
                else guide.Cast(cast,role,Work,dpi,f);
                Vec foot=kind==0?new Vec(cat.x+Work.X,cat.y+Work.Y):cast.Actors.Actor(cast.Actors.Count/2).Foot;
                if(i==0)
                {
                    offset=foot-point;
                    if(role.Duo)mate=cast.Duet.CatFoot-point;
                }
                double delta=(foot-point-offset).Length;
                if(role.Duo)delta=Math.Max(delta,(cast.Duet.CatFoot-point-mate).Length);
                maxGap=Math.Max(maxGap,delta);points++;
                Need(delta<.005,"delayed movement "+kind+"/"+id+" "+delta);
                if(kind==0)
                {
                    Need(offset.Length/unit<33,"too far");
                    if(i>=hz*2)Need(cat.state!="sit" && cat.state!="sleep","seated slide");
                }
                Need(guide.Alpha==255,"unexpected transparency");
            }
            foreach(Vec p in new[]{new Vec(Work.Left,Work.Top),new Vec(Work.Right,Work.Top),
                new Vec(Work.Right,Work.Bottom),new Vec(Work.Left,Work.Bottom)})
            {
                var f=Frame(p,points++,hz,unit);
                if(kind==0)guide.Cat(cat,role,Work,dpi,f);
                else guide.Cast(cast,role,Work,dpi,f);
                Need(guide.Footprint.IntersectsWith(Work),"outside work area");
            }
        }

        static void Strike(int hz,int size,float dpi)
        {
            var role=Partner.New(Partner.Cat,0);role.Spot=Partner.Classic;role.Size=size;
            double unit=role.CatScale*dpi;
            var cat=new Kitten();
            var guide=new DesktopGuide();
            int count=0;
            for(int i=0;i<5*hz;i++)
            {
                int t=i%hz,sec=i/hz;
                Vec point=new Vec(-1472+sec*207,225+sec*12);
                var f=Frame(point,i,hz,unit);
                if(t==0 && sec>=1 && sec<=3)f.press=1<<(sec-1);
                f.leftHeld=sec==1 && t<hz/12;
                guide.Cat(cat,role,Work,dpi,f);
                if(cat.hit==0)continue;
                Need(!f.leftHeld && cat.hit==++count && guide.Audible,"tap order");
                Posture pose=cat.pose;
                V toe=cat.hit==3?(pose.fl+pose.fr)*.5:pose.Foot(cat.hit-1);
                V pad=(Pursuit.Forward(pose.yaw)*(toe.z+1.8)+Pursuit.Right(pose.yaw)*toe.x)/
                    Math.Sqrt(pose.scale)+pose.offset;
                Vec world=new Vec(cat.x+Work.Left+pad.x*unit,cat.y+Work.Top+pad.z*unit*Axes.Below);
                double error=(world-point).Length/unit;
                maxError=Math.Max(maxError,error); impacts++;
                Need(error<3.5 && toe.y<.1,"contact missed: "+error+" at "+hz+" Hz, paw "+cat.hit);
            }
            Need(count==3,"missing tap");
        }

        static void Shake(bool fast)
        {
            var cat=new Kitten();
            var guide=new DesktopGuide();
            var role=Partner.New(0,0);role.Spot=Partner.Classic;
            bool seen=false;
            for(int i=0;i<240;i++)
            {
                double x=i<120?0:(fast?68:41)*Math.Sin((i-120)/60d*Math.PI*(fast?16:4));
                guide.Cat(cat,role,Work,1,Frame(new Vec(-1000+x,270),i,60,1));
                if(cat.state==(fast?"spinFall":"purr360"))seen=true;
            }
            Need(seen,"shake "+fast);
        }

        static void Guard()
        {
            var guide=new DesktopGuide();
            var cat=new Kitten();
            var role=Partner.New(0,0);role.Spot=Partner.Classic;
            Vec point=new Vec(-1180,176);
            int i=0;
            Action<FrameInput> tick=delegate(FrameInput f){
                f.x=point.X;f.y=point.Y;f.unit=1;f.dt=1d/60;f.time=1+i/60d;f.reset=i++==0;
                guide.Cat(cat,role,Work,1,f);
            };
            tick(new FrameInput());
            double baseY=cat.y;
            tick(new FrameInput{press=1,leftHeld=true});
            double parked=0;
            for(int n=0;n<45;n++)
            {
                point+=new Vec(9,0);
                tick(new FrameInput{leftHeld=true,dragging=true,grab=true,scroll=1});
                if(n==0)parked=cat.x;
                Need(cat.x==parked && guide.Alpha==255 && !guide.Audible && cat.hit==0 && !cat.ball,"drag");
            }
            for(int n=0;n<45;n++)
            {
                tick(new FrameInput());Need(cat.hit==0 && cat.state!="pawLeft","phantom tap");
            }
            tick(new FrameInput{textPointer=true,press=1});
            Need(cat.y<baseY-20 && guide.Alpha==255 && !guide.Audible,"default text clearance");
            guide.Policy=ClassicFollow.HideOnText;
            tick(new FrameInput{textPointer=true});Need(guide.Alpha==0,"opt-in text hide");
            guide.Policy=ClassicFollow.ShowOnText;
            tick(new FrameInput{textPointer=true});Need(guide.Alpha==255 && guide.Audible,"show over text");
            guide.Policy=0;
            for(int n=0;n<24;n++)tick(new FrameInput{leftHeld=true,press=n==0?1:0});
            for(int n=0;n<30;n++){tick(new FrameInput());Need(cat.hit==0,"long press became a tap");}
            tick(new FrameInput{menu=true});Need(!guide.Audible && guide.Alpha==255,"menu");
            tick(new FrameInput{precision=true});Need(!guide.Audible && guide.Alpha==255,"crosshair");
            guide.Policy=ClassicFollow.HideOnText;
            role.Spot=Partner.Smart;
            tick(new FrameInput{textPointer=true});Need(guide.Alpha==255,"leaked policy");
        }

        static int nativeSamples,nativeImpacts;
        static double impactMiss;

        // Exercise the same guide that the Windows overlay uses. The legacy
        // compatibility path above also covers fixed, reduced-motion positioning.
        static void WindowMotion(int hz,int size,float dpi)
        {
            Partner role=Partner.New(Partner.Cat,0);role.Spot=Partner.Classic;role.Size=size;
            var guide=DesktopGuide.ForDesktop();
            Need(guide.Directional && guide.KeepClear && guide.Policy==ClassicFollow.HideOnText,"Windows defaults");
            var cat=new Kitten();
            double unit=role.ClassicScale*dpi;
            Vec home=new Vec(-1350,200),east=home+new Vec(405,0),asleep=new Vec();
            for(int i=0;i<=6*hz;i++)
            {
                Vec p=home+new Vec(405*Math.Max(0,1-Math.Abs(1-i/(double)hz)),0);
                var f=Frame(p,i,hz,unit);
                guide.Cat(cat,role,Work,dpi,f);
                Vec at=new Vec(cat.x+Work.X,cat.y+Work.Y);
                nativeSamples++;
                Need((at-p).Length<145*unit,"escaped the pointer");
                if(i==hz)Need(at.X<east.X-12*unit && cat.pose.yaw>.6,"right-facing travel");
                if(i==2*hz)Need(at.X>home.X+12*unit && cat.pose.yaw<-.6,"turn on reversal");
                if(i==4*hz)Need(cat.state=="sit" && !cat.path.pivoting,"turn completed before sitting");
                if(i==5*hz)Need(cat.state=="lieDown","lie down");
                if(i==6*hz){Need(cat.state=="sleep","nap");asleep=at;}
            }
            for(int n=1;n<=hz/3;n++)
            {
                var twitch=Frame(home+new Vec(n%2*unit,0),6*hz+n,hz,unit);
                guide.Cat(cat,role,Work,dpi,twitch);
                Need(cat.state=="sleep" && (new Vec(cat.x+Work.X,cat.y+Work.Y)-asleep).Length<.5*unit,"sleep drift");
            }
            var wake=Frame(east,6*hz+hz/3+1,hz,unit);
            guide.Cat(cat,role,Work,dpi,wake);
            Need(cat.state!="sleep" && cat.state!="sit" && (new Vec(cat.x+Work.X,cat.y+Work.Y)-east).Length<145*unit,"wake on warp");
            var tip=new Vec(-1097,196);
            for(int i=0;i<4*hz;i++)
            {
                var f=Frame(tip,i,hz,unit);
                if(i>0 && i%hz==0)f.press=1<<(i/hz-1);
                guide.Cat(cat,role,Work,dpi,f);
                if(cat.hit==0)continue;
                Need(cat.hit==i/hz && guide.Audible,"unexpected impact");
                var pose=cat.pose;
                V toe=cat.hit==3?(pose.fl+pose.fr)*.5:pose.Foot(cat.hit-1);
                V pad=(Pursuit.Forward(pose.yaw)*(toe.z+1.8)+Pursuit.Right(pose.yaw)*toe.x)/
                    Math.Sqrt(pose.scale)+pose.offset;
                Vec at=new Vec(cat.x+Work.X+pad.x*unit,cat.y+Work.Y+pad.z*unit*Axes.Below);
                double miss=(at-tip).Length/unit;
                Need(miss<3.5 && toe.y<.1,"missed pointer "+miss);
                nativeImpacts++;
                impactMiss=Math.Max(miss,impactMiss);
            }
        }

        static void WindowGuard(int hz)
        {
            var role=Partner.New(0,0);role.Spot=Partner.Classic;
            var guide=DesktopGuide.ForDesktop();
            var cat=new Kitten();
            int tick=0;
            Vec p=new Vec(-1100,200);
            Action<FrameInput> step=delegate(FrameInput f){
                f.x=p.X;f.y=p.Y;f.time=1+(double)tick/hz;f.dt=1d/hz;f.unit=.64;f.reset=tick++==0;
                guide.Cat(cat,role,Work,1,f);nativeSamples++;
            };
            step(new FrameInput());
            step(new FrameInput{busy=true});
            Need(guide.Alpha==255 && guide.Audible,"busy cursor");
            foreach(var blocked in new[]{new FrameInput{textPointer=true},new FrameInput{precision=true},
                new FrameInput{noPointer=true},new FrameInput{obscured=true},new FrameInput{menu=true}})
            {
                var f=blocked;
                f.press=1;f.scroll=1;f.volume=1;
                step(f);
                Need(guide.Alpha<255 && guide.Alpha>0 && !guide.Audible,"fade-out and mute");
                for(int i=0;i<hz/4;i++)
                {
                    byte old=guide.Alpha;
                    step(blocked);
                    Need(guide.Alpha<=old && cat.hit==0 && !cat.ball,"protected action");
                }
                Need(guide.Alpha==0,"did not hide");
                p+=new Vec(p.X< -1100?450:-450,0);
                step(new FrameInput());
                Need(guide.Alpha>0 && guide.Alpha<255 && (new Vec(cat.x+Work.X,cat.y+Work.Y)-p).Length<48,"show at new position");
                for(int i=0;i<hz/3;i++){step(new FrameInput());Need(cat.hit==0,"stale click on restore");}
                Need(guide.Alpha==255 && guide.Audible,"restore");
            }
            for(int i=0;i<hz/4;i++)step(new FrameInput{textPointer=true});
            p+=new Vec(0,-15);
            step(new FrameInput());
            Need(guide.Alpha==0,"covered the line just selected");
            step(new FrameInput{press=2});
            Need(guide.Alpha>0 && guide.Audible,"new input lost while leaving text");
            for(int i=0;i<hz/4;i++)step(new FrameInput{textPointer=true});
            p+=new Vec(0,-94);
            step(new FrameInput());
            Need(guide.Alpha>0 && cat.y+Work.Y-p.Y>77,"arrow tail crossed the ears on return");
            guide.KeepClear=false;
            for(int i=0;i<hz/3;i++){p+=new Vec(0,-1);step(new FrameInput());}
            Need(cat.y+Work.Y-p.Y<45,"clearance switch ignored");
            guide.KeepClear=true;
            step(new FrameInput{press=1,textPointer=true,leftHeld=true});
            for(int i=0;i<hz/3;i++)step(new FrameInput{leftHeld=true,dragging=true,canGrab=true});
            Need(!guide.Audible && guide.Alpha==0 && !cat.ball,"selection crossed the field boundary");
            for(int i=0;i<hz/3;i++)step(new FrameInput());
            step(new FrameInput{press=1,leftHeld=true,canGrab=true});
            p+=new Vec(28,0);
            for(int i=0;i<hz/3;i++)step(new FrameInput{textPointer=true,leftHeld=true,dragging=true,canGrab=true});
            Need(guide.Alpha==255 && guide.Audible && cat.ball,"drag crossing text");
            step(new FrameInput());
            guide.Policy=0;
            for(int n=0;n<hz/3;n++)step(new FrameInput{textPointer=true});
            Need(guide.Alpha==255 && !guide.Audible,"step aside");
            guide.Policy=ClassicFollow.ShowOnText;
            step(new FrameInput{textPointer=true});
            Need(guide.Alpha==255 && guide.Audible,"keep following");
            guide.Policy=ClassicFollow.HideOnText;
            step(new FrameInput{precision=true,reduced=true});
            Need(guide.Alpha==0 && !guide.Audible,"reduce motion");
            role.Spot=Partner.Smart;
            step(new FrameInput{textPointer=true});
            Need(guide.Alpha==255,"no leakage outside Classic");
        }

        static void WindowRoster(Partner role)
        {
            var guide=DesktopGuide.ForDesktop();
            var cat=new Kitten();
            var cast=new Companions();
            role.Spot=Partner.Classic;
            for(int i=0;i<100;i++)
            {
                Vec p=new Vec(-1170+180*Math.Sin(i*.12),220+110*Math.Cos(i*.12));
                if(i>=96)p=new Vec(i%2==0?Work.Left:Work.Right,i<98?Work.Top:Work.Bottom);
                var f=Frame(p,i,60,role.ClassicScale*1.25);
                f.textPointer=i>=42 && i<63;
                if(i==19)f.press=1;
                if(role.Kind==Partner.Cat)guide.Cat(cat,role,Work,1.25f,f);
                else guide.Cast(cast,role,Work,1.25f,f);
                if(i==55)Need(guide.Alpha==0 && !guide.Audible,"blocked companion");
                if(i>=84)Need(guide.Alpha==255 && guide.Audible,"visible companion");
                Need(guide.Footprint.IntersectsWith(Work),"companion off screen");
                nativeSamples++;
            }
        }

        static void Windows()
        {
            foreach(int hz in new[]{30,60,120,144})
            {
                WindowGuard(hz);
                for(int size=0;size<3;size++)foreach(float dpi in new[]{1f,1.25f,2f})WindowMotion(hz,size,dpi);
            }
            Need(nativeImpacts==108,"lost a click");
            for(int id=0;id<Cat.CoatCount;id++)WindowRoster(Partner.New(0,id));
            WindowRoster(Partner.New(1,0));WindowRoster(Partner.New(2,25));
            WindowRoster(Partner.New(2,40));WindowRoster(Partner.New(3,0));
            Console.WriteLine("PASS  Windows guide: {0} samples, {1} stationary impacts, max tip miss {2:F3} model units",nativeSamples,nativeImpacts,impactMiss);
        }

        public static void Run()
        {
            Windows();
            foreach(int hz in new[]{30,60,120,144})
                for(int size=0;size<3;size++)
                foreach(float dpi in new[]{1f,1.25f,2f})
                {
                    Follow(hz,size,dpi,0,0);Strike(hz,size,dpi);
                    Follow(hz,size,dpi,1,0);Follow(hz,size,dpi,2,25);
                    Follow(hz,size,dpi,2,40);Follow(hz,size,dpi,3,0);
                }
            for(int id=1;id<Cat.CoatCount;id++)Follow(60,1,1,0,id);
            Shake(false);Shake(true);Guard();
            Console.WriteLine("PASS  Classic: {0} samples, max attachment drift {1:F4}px, {2} impacts, max projected error {3:F3} model units",points,maxGap,impacts,maxError);
        }
    }
}
