using System;
using System.Drawing;
using System.Drawing.Drawing2D;

partial class DesktopCat
{
    readonly Pocket.DesktopGuide guide=Pocket.DesktopGuide.ForDesktop();
    readonly Kitten kitten = new Kitten();
    Cat model;
    int density;

    void EndRenderer()
    {
        if (model != null)
        {
            model.Dispose();
            model = null;
        }
    }

    Pose Render(Input input)
    {
        float unit = scale * dpi;
        var frame = new FrameInput
        {
            time = input.time,
            dt = input.dt,
            x = input.pointer.X,
            y = input.pointer.Y,
            width = area.Width,
            height = area.Height,
            unit = unit,
            press = test?input.press:input.raw,
            dragging = input.dragging, precision = input.precision, menu = input.menu,
            leftHeld = input.leftHeld, textPointer=input.textPointer,
            noPointer = input.noPointer, reduced = reducedMotion, caret=caret,
            scroll = input.scroll,
            volume = input.volume,
            toy = input.toy,
            grab = input.grab, canGrab=yarn, obscured=input.obscured, shapeUnavailable=false,
            busy = input.busy,
            reset = input.reset,
            fastRest = test,
            toyReaction = input.toyReaction,
            demo = input.demo
        };

        if(test){frame.animal=coat;kitten.Step(frame);}
        else guide.Cat(kitten,DesktopRole,area,dpi,frame);

        Point origin=PaintCat(kitten.x,kitten.y,unit,test?coat:DesktopRole.Id,kitten.pose,input.time);
        if(!test)guide.Mark(bmpGraphics,area.X+origin.X,area.Y+origin.Y);
        float drawX=(float)(kitten.x-origin.X), drawY=(float)(kitten.y-origin.Y);
        var pose = new Pose
        {
            origin = new Point(area.X + origin.X, area.Y + origin.Y),
            state = kitten.state,
            hit = kitten.hit,
            voice = kitten.voice,
            motionCue = kitten.motionCue
        };

        if (kitten.ball)
        {
            V grip = model.Grip;
            pose.ball = new PointF(drawX + (float)(grip.x * unit), drawY + (float)((grip.y + 6) * unit));
        }

        return pose;
    }

    Point PaintCat(double x,double y,float unit,int id,Posture posture,double time)
    {
        int need = unit > 1.85f ? 3 : 2;
        if (model == null || need != density)
        {
            if (model != null)
                model.Dispose();
            model = new Cat(need);
            density = need;
        }

        int ox = (int)Math.Round(x - side * .5);
        int oy = (int)Math.Round(y - side * .7);
        float drawX = (float)(x - ox);
        float drawY = (float)(y - oy);

        ClearDib();
        model.DrawDirect(dibPixels, side, bmpGraphics, drawX, drawY, unit, id, posture, time);
        return new Point(ox,oy);
    }
}
