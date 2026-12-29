using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Pocket;

// Common simulation for the Studio stage and the transparent desktop window.
// All points are physical pixels on the desktop and logical pixels on the stage.
internal sealed class Companions
{
    public readonly Scene Actors = new Scene();
    public readonly Together Duet = new Together();
    public Partner Role { get; private set; }
    public event Action<Cue> Sound;
    public double Unit { get { return Actors.Unit; } }
    public bool Calm { get { return Actors.Still && (!Role.Duo || Duet.Cat.state=="sit" || Duet.Cat.state=="sleep"); } }
    double nextRoll;

    public Companions()
    {
        Actors.Performed += delegate(Cue cue)
        {
            if (Role.Duo) Duet.React(cue);
            if (Sound!=null) Sound(cue);
        };
    }
    public void Start(Partner role, RectangleF bounds, float dpi, Vec pointer, bool stage)
    {
        if(!role.Valid || role.Kind==0) throw new ArgumentException("No figure selected");
        Role=role;
        nextRoll=0;
        double u=role.DollScale*dpi;
        if(stage) u=(role.Group?1.21:1.74)*(role.Size==0?.78:role.Size==1?1:1.16);
        if(role.Duo)
        {
            if(stage) u=role.Size==0?.615:role.Size==1?.751:.846;
            u=Math.Min(u,Math.Min(bounds.Width/427.0,bounds.Height/299.0));
        }
        Actors.Start(role.ArtId,u,bounds,pointer,stage);
        if(role.Duo)
        {
            Duet.Start(Actors,bounds,pointer,stage);
            if(!stage && role.Fixed)Duet.Pin(role.Station(bounds));
        }
        else if(!stage && role.Fixed)Actors.Pin(role.Station(bounds));
    }
    public bool WatchCat(MousePlay play,Vec pointer,double dpi,double time,bool allowed)
    {
        if(!Role.Duo)return false;
        bool fall=play.Push(pointer,Duet.CatFoot,Unit,dpi,time,allowed && Duet.CanCircle);
        Duet.Watching=play.Watching;
        if(fall)
        {
            Duet.Clockwise=play.Clockwise;
            Duet.Tumble=true;
            if(Sound!=null)Sound(Cue.Dizzy);
        }
        return Duet.Watching || Duet.Tumble;
    }
    public static Cue Gesture(int press,int wheel,int count)
    {
        if ((press&4) != 0) return count == 5 ? Cue.Wave : Cue.Cheer;
        if ((press&2) != 0) return Cue.Love;
        if ((press&1) != 0) return Cue.Pop;
        return wheel == 0 ? Cue.None : Cue.Tumble;
    }
    public void React(int mask,int scroll,Vec pointer)
    {
        Cue cue=Gesture(mask,scroll,Actors.Count);
        if(cue==Cue.None) return;
        if(cue==Cue.Tumble)
        {
            if(Actors.Time<nextRoll) return;
            nextRoll=Actors.Time+.53;
        }
        // Sample stores negative raw delta. This preserves PawPocket Live's
        // original roll direction and keeps the cat's own wheel convention.
        int sign=cue==Cue.Tumble ? (scroll<0?-1:1) :
            (pointer.X<Actors.Actor(Actors.Count/2).Foot.X?-1:1);
        Actors.Act(cue,sign);
    }
    public void Demo(int key,int direction)
    {
        switch(key)
        {
            case 0: Actors.Act(Cue.Pop,direction); break;
            case 1: Actors.Act(Cue.Love,direction); break;
            case 2: Actors.Act(Cue.Tumble,direction); break;
            case 3: Actors.Act(Cue.Cheer,direction); break;
            case 4: Actors.Act(Cue.Wave,direction); break;
            case 5: Actors.Act(Cue.Nap,direction); break;
            case 6: case 7: Actors.TryExpression(key-4); break;
            case 8: if(Role.Duo) Duet.Chase(); break;
            case 9: if(Role.Duo) Duet.Settle(); break;
            case 10: Actors.Wake(); if(Role.ArtId==0)Actors.Actor(0).ClearExpression();break;
        }
#if PAW_ANIMALS
        if(Sound!=null){
            if((key==6||key==7)&&Role.ArtId==0)Sound(key==6?Cue.Wow:Cue.Grin);
            if((key==8||key==9)&&Role.Duo)Sound(key==8?Cue.Chase:Cue.Settle);
            if(key==10)Sound(Cue.Rise);
        }
#endif
    }
    public void Step(double dt,Vec pointer,bool input)
    {
        Advance(dt,pointer,pointer,input,false,true);
    }

    // Keep eyes on the actual pointer, even when the destination is offset.
    public void Advance(double dt, Vec pointer, Vec destination, bool input, bool guided, bool react, bool attached=false)
    {
        bool anchored=Role.Fixed && !Actors.OnStage;
        Jumper lead=Actors.Actor(Actors.Count/2);
        bool airborne=lead.Airborne;
        if(attached)
        {
            if(Role.Duo) Duet.Attach(dt,destination);
            else Actors.Pin(destination);
        }
        else if(Role.Duo) Duet.Guide(dt,destination,input && !anchored,guided);
        else if(guided && !anchored)Actors.SetTarget(destination);
        Actors.Step(dt,pointer,!attached && !guided && !anchored && !Role.Duo && !Actors.OnStage,react);
        if(Role.Duo) Duet.Step(dt,attached);
        if(airborne && !lead.Airborne && Sound!=null)Sound(Cue.None);
    }
    public void Draw(Graphics g, Cat model)
    {
        if(Role.Duo)
        {
            var state=g.Save();
            Vec foot=Duet.CatFoot;
            g.TranslateTransform((float)foot.X,(float)foot.Y);
            g.ScaleTransform((float)Unit,(float)Unit);
            model.Draw(g,6,Duet.Cat.pose,Actors.Time);
            g.Restore(state);
        }
        PenKit.Quality(g);
        Art.DrawScene(g,Actors);
    }
}
