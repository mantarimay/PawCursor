using System;
using Pocket;

namespace Pocket
{
    internal static partial class SteadyChecks
    {
        static void SoundFrame(Trial t,Effects effects)
        {
            Kitten k=t.Cat;
            if(t.Guide.Audible)
                effects.Step(k.state,t.Time/(double)t.Hz,false,k.hit,k.voice,k.motionCue);
        }

        static void Orbit(Partner role,int hz,float scale,int sign,double seconds,double radius,Effects sounds)
        {
            Trial t=new Trial(role,scale,hz);
            Vec start=t.At(710,430);
            t.Wait(start,2.65);
            double u=role.CatScale*scale;
            Vec center=t.Friend-new Vec(0,42*u);
            double angle=Math.Atan2(start.Y-center.Y,start.X-center.X);
            Vec next=start;
            int fell=-1,steps=(int)Math.Round(hz*seconds);
            double stars=0,rotation=0;
            sounds.ResetScene();sounds.Tested.Clear();
            for(int i=0;i<=steps;i++)
            {
                // Real hand movements are elliptical, noisy and rounded to pixels.
                double a=angle+sign*i*2*Math.PI/steps;
                double r=radius*u*(1+.12*Math.Sin(3*a));
                next=new Vec(Math.Round(center.X+Math.Cos(a)*r),Math.Round(center.Y+Math.Sin(a)*r*.78));
                double oldYaw=t.Cat.pose.yaw;
                t.Step(next);
                SoundFrame(t,sounds);
                if(t.Cat.state=="spinFall" && fell<0)fell=i;
                if(fell>=0)rotation+=Ease.Delta(t.Cat.pose.yaw-oldYaw);
            }
            string label=" lap "+sign+" "+seconds+"s r"+radius+" "+t.Cat.state;
            t.Assert(fell>=steps*.67 && fell<=steps,"wrong trigger time "+fell+label);
            for(int i=0;i<4*hz;i++)
            {
                double oldYaw=t.Cat.pose.yaw;
                t.Step(next);
                if(i<hz)rotation+=Ease.Delta(t.Cat.pose.yaw-oldYaw);
                stars=Math.Max(stars,t.Cat.pose.stars);
                SoundFrame(t,sounds);
            }
            t.Assert(rotation*sign<-3,"wrong spin direction "+rotation+label);
            t.Assert(stars>.55 && sounds.Tested.Contains("fall"),"missing stars/sound"+label);
            t.Assert(t.Cat.state!="spinFall","no recovery"+label);
            t.Wait(next,2);
            if(role.Spot==Partner.Smart)t.Assert(t.Clear(next),"did not yield after circle"+label);
        }

        static void Flight(Partner role,int hz,float scale,int direction,bool tap,Effects sounds)
        {
            var t=new Trial(role,scale,hz);
            Vec a=t.At(direction>0?235:1205,458);
            Vec b=t.At(direction>0?1110:330,342);
            t.Wait(a,2.5);
            bool flew=false,landed=false,ran=false,clicked=false;
            int impacts=0,drops=0;
            double height=0,distance=0;
            Vec launch=new Vec();
            sounds.ResetScene();sounds.Tested.Clear();
            for(int i=0;i<hz*4;i++)
            {
                double v=Math.Min(1,i/(hz*.19));
                Vec p=a+(b-a)*(v*v*(3-2*v));
                bool down=tap && !clicked && t.Cat.state=="pounce" && t.Cat.pose.offset.y>22;
                if(down)clicked=true;
                t.Step(p,new FrameInput{press=down?1:0});
                SoundFrame(t,sounds);
                var cat=t.Cat;
                if(cat.hit==1)impacts++;
                if(cat.state=="run" && !flew)ran=true;
                if(cat.state=="pounce")
                {
                    if(!flew)launch=t.Here;
                    flew=true;
                    height=Math.Max(height,cat.pose.offset.y);
                    distance=Math.Max(distance,(t.Here-launch).Length/(scale*role.CatScale));
                    if(cat.motionCue=="drop")
                    {
                        drops++;
                        if(role.Spot==Partner.Smart)t.Assert(t.Clear(b),"landed over pointer");
                    }
                }
                else if(flew)landed=true;
            }
            t.Assert(ran && flew && landed && height>32 && distance>74,
                "bad flight, run "+ran+" height "+height+" length "+distance);
            t.Assert(drops==1 && sounds.Tested.Contains("drop"),"landing sound count "+drops);
            t.Assert(impacts==(tap?1:0),"lost or duplicate click on landing");
            if(role.Spot==Partner.Smart)t.Assert(t.Clear(b),"did not park safely");
        }

        static void PairCircle(int hz,int size,int sign,Effects sounds)
        {
            var role=Roles[4];role.Size=size;
            var t=new Trial(role,1.5f,hz);
            Vec start=t.At(720,430);
            t.Wait(start,3);
            double u=t.Cast.Unit;
            Vec center=t.Friend-new Vec(0,42*u);
            Vec p=start;
            int count=0;
            double stars=0;
            sounds.ResetScene();sounds.Tested.Clear();
            t.Cast.Sound+=delegate(Cue c)
            {
                if(c==Cue.Dizzy)count++;
                sounds.Doll(c,t.Time/(double)hz);
            };
            for(int i=0;i<6*hz;i++)
            {
                if(i<=hz)
                {
                    double a=sign*i*Math.PI*2/hz;
                    p=center+new Vec(81*Math.Cos(a),67*Math.Sin(a))*u;
                }
                t.Step(p);
                var k=t.Cast.Duet.Cat;
                if(k.state=="spinFall")
                {
                    stars=Math.Max(stars,k.pose.stars);
                    t.Assert(!t.Cast.Duet.Crossing && Math.Abs(t.Here.X-t.Friend.X)>94*u,
                        "unsafe duet crossing while dizzy");
                }
            }
            t.Assert(count==1 && stars>.5 && sounds.Tested.Contains("fall"),"duet circle "+count+" stars "+stars);
            t.Assert(t.Cast.Duet.Cat.state!="spinFall","duet did not recover");
            Vec after=t.Friend;
            t.Wait(t.At(1190,490),3);
            t.Assert((t.Friend-after).Length>125,"duet stuck after circle");
        }

        static void WorkSafely()
        {
            for(int i=0;i<11;i++)
            {
                var role=Roles[0];
                if(i==8)role.Spot=Partner.Custom;
                role.Pin=new System.Drawing.Point(-690,180);
                var t=new Trial(role,1f,60);
                Vec p=t.At(660,382);
                t.Wait(p,2.4);
                Vec mouse=p;
                Vec center=t.Here-new Vec(0,46);
                for(int j=0;j<252;j++)
                {
                    double a=j*Math.PI/28;
                    if(i==9)a=Math.PI*Math.Sin(j*Math.PI/51)*.66; // arc, then back
                    if(j<120)
                    {
                        mouse=center+new Vec(95*Math.Cos(a),87*Math.Sin(a));
                        if(i==7)mouse+=new Vec(315,5);
                        if(i==10)mouse=p+new Vec(9*Math.Sin(a),7*Math.Cos(a));
                    }
                    else if(i<7 || i==8)mouse=t.At(1210,261);
                    FrameInput f=new FrameInput{dragging=i==0,leftHeld=i==0,precision=i==1,
                        noPointer=i==2,menu=i==3,reduced=i==4,busy=i==5,scroll=i==6 && j%7==0?120:0};
                    t.Step(mouse,f);
                    t.Assert(t.Cat.state!="spinFall" && (i==7 || t.Cat.state!="pounce"),
                        "unwanted "+t.Cat.state+" for routine task "+i);
                }
            }
        }

        static void FlickAfterRest()
        {
            foreach(int hz in new[]{30,60,120})
            foreach(int sign in new[]{-1,1})
            foreach(double seconds in new[]{.15,.96})
            for(int phase=0;phase<12;phase++)
            {
                var play=new MousePlay();
                var start=new Vec(350,188);
                var foot=new Vec(290,172);
                int pause=(int)Math.Round((2+phase*.029)*hz);
                int frames=(int)Math.Round(seconds*hz);
                bool flick=false;
                for(int i=-pause;i<=frames;i++)
                {
                    var p=start+new Vec(sign*307*Math.Max(0,i)/(double)frames,0);
                    bool fell=play.Push(p,foot,1.56,1,(i+pause)/(double)hz,true);
                    Verify.Check(!fell,"straight move turned into a circle");
                    flick|=play.Flick;
                }
                Verify.Check(flick==(seconds<.36),"flick after pause "+hz+" / "+phase+" / "+seconds);
            }
            Console.WriteLine("PASS  144 quick and slow pulls at different rest intervals, both directions");
        }

        static void Startle()
        {
            var t=new Trial(Roles[0],1,60);
            var p=t.At(780,409);
            t.Wait(p,3);
            Vec chest=t.Here-new Vec(0,30);
            t.Wait(chest,.1);
            t.Assert(t.Cat.state=="startle","missing quick startle");
            t.Wait(chest,1.4);
            t.Assert(t.Cat.state!="startle","startle never settled");
        }

        public static void MouseActions()
        {
            using(var sounds=new Effects(true))
            {
                sounds.SetVolume(35);
                Startle();WorkSafely();FlickAfterRest();
                foreach(int spot in new[]{Partner.Smart,Partner.Playful})
                foreach(int size in new[]{0,1,2})
                foreach(int hz in new[]{30,60,120})
                foreach(int sign in new[]{1,-1})
                {
                    var role=Roles[0];role.Size=size;role.Spot=spot;
                    float dpi=hz==30?1f:hz==60?1.5f:2f;
                    if(spot==Partner.Smart)PairCircle(hz,size,sign,sounds);
                    Flight(role,hz,dpi,sign,sign>0,sounds);
                    Orbit(role,hz,dpi,sign,.42,82,sounds);
                    Orbit(role,hz,dpi,sign,1.25,108,sounds);
                    Orbit(role,hz,dpi,sign,3.3,67,sounds);
                }
            }
            Console.WriteLine("PASS  Real pointer flight, landing, click buffering, circles in both directions, stars, sound and recovery");
        }
    }
}

sealed partial class StudioWindow
{
    internal void MouseActions()
    {
        BeginDraft(new State{Book=new Roster(),Dpi=1});
        for(int size=0;size<3;size++)
        {
            drafts[0].Size=size;
            foreach(int sign in new[]{-1,1})
            {
                ResetStage();
                for(int n=0;n<115;n++)StepPreview(.02);
                inside=true;
                Vec center=StageFoot()-new Vec(0,KittenZoom*42);
                for(int n=0;n<=65;n++)
                {
                    double a=n*sign*Math.PI/32;
                    stagePointer=new System.Drawing.PointF((float)(center.X+94*Math.Cos(a)),
                        (float)(center.Y+75*Math.Sin(a)));
                    StepPreview(.02);
                }
                Verify.Check(previewKitten.state=="spinFall","stage circle "+size+" "+sign+" "+previewKitten.state);
                ResetStage();
                StepPreview(.02);inside=true;
                stagePointer=new System.Drawing.PointF(14,188);
                for(int n=0;n<100;n++)StepPreview(.02);
                bool jumped=false;
                for(int n=0;n<60;n++)
                {
                    stagePointer.X=Math.Min(346,14+42*n);
                    StepPreview(.02);
                    if(previewKitten.state=="pounce" && previewKitten.pose.offset.y>24)jumped=true;
                }
                Verify.Check(jumped,"stage leap "+size);
            }
        }
        Console.WriteLine("PASS  Live Studio pointer circles and chase gestures for all three sizes");
    }
}
