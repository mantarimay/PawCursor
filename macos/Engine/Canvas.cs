// A small compatibility surface for the shared scene renderer. No GDI+ or
// System.Drawing.Common is loaded. Points and rectangles use Drawing.Primitives.
using System;
using System.IO;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SkiaSharp;

namespace System.Drawing.Imaging
{
    internal enum PixelFormat { Format32bppPArgb }
    internal enum ImageLockMode { ReadOnly, WriteOnly, ReadWrite }
    internal readonly record struct BitmapData(nint Scan0, int Stride, ImageLockMode Access, int Width, int Height);
    internal sealed class ColorMatrix { public float Matrix33 = 1; }
    internal sealed class ImageAttributes : IDisposable
    {
        public byte Alpha { get; private set; } = 255;
        public void SetColorMatrix(ColorMatrix matrix) =>
            Alpha = (byte)Math.Clamp((int)Math.Round(255 * matrix.Matrix33), 0, 255);
        public void Dispose() { }
    }
}

namespace System.Drawing.Text { internal enum TextRenderingHint { AntiAliasGridFit } }

namespace System.Drawing.Drawing2D
{
    internal enum SmoothingMode { AntiAlias }
    internal enum PixelOffsetMode { HighQuality }
    internal enum InterpolationMode { HighQualityBicubic, Bilinear }
    internal enum CombineMode { Intersect }
    internal enum LineCap { Flat, Round }
    internal enum LineJoin { Round }
    internal enum FlushIntention { Sync }
    internal readonly struct Matrix(float a,float b,float c,float d,float x,float y) : IDisposable
    {
        internal readonly SKMatrix Value = new(a,c,x,b,d,y,0,0,1);
        public void Dispose() { }
    }
    internal sealed class LinearGradientBrush : IDisposable
    {
        internal readonly SKPaint Paint = new() { IsAntialias = true };
        public LinearGradientBrush(RectangleF rect, Color start, Color end, float angle)
        {
            float radians=angle*MathF.PI/180;
            float x=rect.X+rect.Width*.5f,y=rect.Y+rect.Height*.5f;
            float dx=MathF.Cos(radians),dy=MathF.Sin(radians);
            float radius=.5f*(Math.Abs(dx)*rect.Width+Math.Abs(dy)*rect.Height);
            using var gradient=SKShader.CreateLinearGradient(
                new SKPoint(x-radius*dx,y-radius*dy),new SKPoint(x+radius*dx,y+radius*dy),
                new[] { Graphics.Ink(start), Graphics.Ink(end) }, null, SKShaderTileMode.Clamp);
            Paint.Shader=gradient;
        }
        public void Dispose() => Paint.Dispose();
    }
    internal sealed class GraphicsPath : IDisposable
    {
        internal readonly SKPath Path = new() { FillType = SKPathFillType.EvenOdd };
        public void Dispose() => Path.Dispose();
        public void AddArc(float x, float y, float w, float h, float start, float sweep) =>
            Path.ArcTo(SKRect.Create(x, y, w, h), start, sweep, Path.IsEmpty);
        public void AddRectangle(RectangleF r) => Path.AddRect(Graphics.Rect(r));
        public void AddEllipse(RectangleF r) => Path.AddOval(Graphics.Rect(r));
        public void AddLine(float x0, float y0, float x1, float y1)
        {
            if (Path.IsEmpty) Path.MoveTo(x0,y0);
            else if (Path.LastPoint != new SKPoint(x0,y0)) Path.LineTo(x0,y0);
            Path.LineTo(x1,y1);
        }
        public void AddBezier(float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3)
        {
            if (Path.IsEmpty) Path.MoveTo(x0, y0);
            else if (Path.LastPoint != new SKPoint(x0, y0)) Path.LineTo(x0, y0);
            Path.CubicTo(x1, y1, x2, y2, x3, y3);
        }
        public void AddBeziers(PointF[] p)
        {
            Path.MoveTo(p[0].X, p[0].Y);
            for (int i = 1; i < p.Length; i += 3)
                Path.CubicTo(p[i].X, p[i].Y, p[i+1].X, p[i+1].Y, p[i+2].X, p[i+2].Y);
        }
        public void CloseFigure() => Path.Close();
    }
}

namespace System.Drawing
{
    internal enum GraphicsUnit { Pixel }
    internal sealed class Bitmap : IDisposable
    {
        internal SKBitmap Native { get; }
        internal int Width => Native.Width;
        internal int Height => Native.Height;
        public Size Size => new(Width, Height);
        internal PixelFormat PixelFormat => PixelFormat.Format32bppPArgb;
        internal nint Pixels => Native.GetPixels();
        internal static SKImageInfo Info(int w, int h) =>
            new(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        public Bitmap(int width, int height, PixelFormat format = PixelFormat.Format32bppPArgb)
        {
            Native = new SKBitmap(Info(width, height));
            Native.Erase(SKColors.Transparent);
        }
        public Bitmap(Stream png)
        {
            using var decoded = SKBitmap.Decode(png) ?? throw new InvalidDataException("Invalid sprite");
            Native = new SKBitmap(Info(decoded.Width, decoded.Height));
            using var c = new SKCanvas(Native);
            c.Clear();
            c.DrawBitmap(decoded, 0, 0);
        }
        public Bitmap Clone(Rectangle r, PixelFormat format)
        {
            var clone = new Bitmap(r.Width, r.Height);
            using var canvas = new SKCanvas(clone.Native);
            canvas.DrawBitmap(Native, -r.X, -r.Y);
            return clone;
        }
        public BitmapData LockBits(Rectangle r, ImageLockMode mode, PixelFormat format)
        {
            if (r.X < 0 || r.Y < 0 || r.Width < 0 || r.Height < 0 || r.Right > Width || r.Bottom > Height)
                throw new ArgumentOutOfRangeException(nameof(r));
            return new BitmapData(Pixels + checked(r.Y * Native.RowBytes + 4 * r.X), Native.RowBytes, mode, r.Width, r.Height);
        }
        public void UnlockBits(BitmapData d)
        {
            if (d.Access != ImageLockMode.ReadOnly) Native.NotifyPixelsChanged();
        }
        public Color GetPixel(int x, int y) => Color.FromArgb(unchecked((int)(uint)Native.GetPixel(x,y)));
        public void SetPixel(int x, int y, Color c) => Native.SetPixel(x, y, Graphics.Ink(c));
        public void Dispose() => Native.Dispose();
    }

    internal static class Brushes
    {
        internal static readonly SolidBrush White = new(Color.White);
        internal static readonly SolidBrush FloralWhite = new(Color.FloralWhite);
    }
    internal sealed class SolidBrush : IDisposable
    {
        internal readonly SKPaint Paint;
        public SolidBrush(Color c) => Paint = new SKPaint { IsAntialias = true, Color = Graphics.Ink(c) };
        public void Dispose() => Paint.Dispose();
    }
    internal sealed class Pen : IDisposable
    {
        internal readonly SKPaint Paint;
        public float Width { set => Paint.StrokeWidth = value; }
        public LineCap StartCap { set => Paint.StrokeCap = value == LineCap.Round ? SKStrokeCap.Round : SKStrokeCap.Butt; }
        public LineCap EndCap { set => StartCap = value; }
        public LineJoin LineJoin { set => Paint.StrokeJoin = SKStrokeJoin.Round; }
        public Pen(Color c, float width) => Paint = new SKPaint
        {
            IsAntialias = true, Color = Graphics.Ink(c), Style = SKPaintStyle.Stroke,
            StrokeWidth = width, StrokeJoin = SKStrokeJoin.Round
        };
        public void Dispose() => Paint.Dispose();
    }

    internal sealed class Graphics : IDisposable
    {
        internal SKCanvas Canvas { get; }
        readonly SKPaint imagePaint = new() { IsAntialias = true };
        // Colour and alpha always refer to premultiplied, top-down BGRA.
        internal static SKColor Ink(Color c) => new(c.R, c.G, c.B, c.A);
        internal static SKRect Rect(RectangleF r) => SKRect.Create(r.X, r.Y, r.Width, r.Height);
        public static Graphics FromImage(Bitmap b) => new(b.Native);
        internal Graphics(SKBitmap b) { Canvas = new SKCanvas(b); }
        public SmoothingMode SmoothingMode { set { } }
        public PixelOffsetMode PixelOffsetMode { set { } }
        public Text.TextRenderingHint TextRenderingHint { set { } }
        public InterpolationMode InterpolationMode { get; set; }
        public int Save() => Canvas.Save();
        public void Restore(int count) => Canvas.RestoreToCount(count);
        public void TranslateTransform(float x, float y) => Canvas.Translate(x, y);
        public void ScaleTransform(float x, float y) => Canvas.Scale(x, y);
        public void RotateTransform(float a) => Canvas.RotateDegrees(a);
        public void MultiplyTransform(Matrix m) => Canvas.Concat(m.Value);
        public void ResetTransform() => Canvas.ResetMatrix();
        public void SetClip(GraphicsPath p, CombineMode mode) => Canvas.ClipPath(p.Path, SKClipOperation.Intersect, true);
        public void Clear(Color c) => Canvas.Clear(Ink(c));
        public void Flush(FlushIntention mode) => Canvas.Flush();
        public void Dispose() { imagePaint.Dispose(); Canvas.Dispose(); }
        public void FillPath(SolidBrush b, GraphicsPath p) => Canvas.DrawPath(p.Path, b.Paint);
        public void DrawPath(Pen pen, GraphicsPath p) => Canvas.DrawPath(p.Path, pen.Paint);
        public void FillEllipse(SolidBrush b, float x, float y, float w, float h) =>
            Canvas.DrawOval(SKRect.Create(x, y, w, h), b.Paint);
        public void DrawEllipse(Pen pen, float x, float y, float w, float h) =>
            Canvas.DrawOval(SKRect.Create(x, y, w, h), pen.Paint);
        public void FillEllipse(LinearGradientBrush brush, RectangleF r) => Canvas.DrawOval(Rect(r), brush.Paint);
        public void DrawEllipse(Pen pen, RectangleF r) => Canvas.DrawOval(Rect(r), pen.Paint);
        public void DrawArc(Pen pen, float x, float y, float w, float h, float start, float sweep) =>
            Canvas.DrawArc(SKRect.Create(x, y, w, h), start, sweep, false, pen.Paint);
        public void DrawLine(Pen pen, float x0, float y0, float x1, float y1) =>
            Canvas.DrawLine(x0, y0, x1, y1, pen.Paint);
        public void DrawLine(Pen pen, PointF a, PointF b) => DrawLine(pen, a.X, a.Y, b.X, b.Y);
        public void DrawBezier(Pen pen, PointF a, PointF b, PointF c, PointF d) =>
            DrawBezier(pen, a.X, a.Y, b.X, b.Y, c.X, c.Y, d.X, d.Y);
        public void DrawBezier(Pen pen, float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3)
        {
            using var p = new SKPath();
            p.MoveTo(x0, y0);
            p.CubicTo(x1, y1, x2, y2, x3, y3);
            Canvas.DrawPath(p, pen.Paint);
        }
        void Lines(SKPaint paint, PointF[] pts, bool close)
        {
            using var path = new SKPath();
            path.MoveTo(pts[0].X, pts[0].Y);
            for (int i = 1; i < pts.Length; ++i) path.LineTo(pts[i].X, pts[i].Y);
            if (close) path.Close();
            Canvas.DrawPath(path, paint);
        }
        public void DrawLines(Pen p, PointF[] pts) => Lines(p.Paint, pts, false);
        public void DrawLines(Pen p, Point[] pts) => DrawLines(p, Array.ConvertAll(pts, a => (PointF)a));
        public void DrawPolygon(Pen p, PointF[] pts) => Lines(p.Paint, pts, true);
        public void FillPolygon(SolidBrush b, PointF[] pts) => Lines(b.Paint, pts, true);

        public void DrawImageUnscaled(Bitmap b, int x, int y) => Canvas.DrawBitmap(b.Native,x,y);
        public void DrawImage(Bitmap b, RectangleF dest) =>
            DrawImage(b, dest, new RectangleF(0, 0, b.Width, b.Height), GraphicsUnit.Pixel);
        public void DrawImage(Bitmap b, RectangleF dest, RectangleF src, GraphicsUnit unit) =>
            Image(b, dest, src, 255);
        void Image(Bitmap b, RectangleF dest, RectangleF src, byte alpha)
        {
            imagePaint.Color = SKColors.White.WithAlpha(alpha);
            var options = InterpolationMode == InterpolationMode.Bilinear
                ? new SKSamplingOptions(SKFilterMode.Linear)
                : new SKSamplingOptions(SKCubicResampler.Mitchell);
            // Draw synchronously from the existing buffer. Avoid a sprite copy per bone.
            using var pixels = b.Native.PeekPixels();
            using var image = SKImage.FromPixels(pixels);
            Canvas.DrawImage(image, Rect(src), Rect(dest), options, imagePaint);
            GC.KeepAlive(b);
        }
        public void DrawImage(Bitmap b, PointF[] pts, RectangleF src, GraphicsUnit units, ImageAttributes attr = null)
        {
            var a = pts[0]; var right = pts[1]; var down = pts[2];
            var m = new SKMatrix((right.X-a.X)/src.Width, (down.X-a.X)/src.Height, a.X,
                                 (right.Y-a.Y)/src.Width, (down.Y-a.Y)/src.Height, a.Y, 0, 0, 1);
            int count = Save();
            Canvas.Concat(m);
            Image(b, new RectangleF(0, 0, src.Width, src.Height), src, attr?.Alpha ?? 255);
            Restore(count);
        }
    }
}
