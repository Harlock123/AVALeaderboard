using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using AVALeaderboard.Engine;
using AVALeaderboard.Models;

namespace AVALeaderboard.Views;

/// <summary>
/// The view from behind the golfer. The ground is drawn pixel by pixel into a small picture (each pixel cast down to
/// the course to see what lies there), redrawn only when the camera moves; trees, the flag, the ball and the golfer
/// are drawn over it, scaled up, every frame.
/// </summary>
public sealed partial class GameCanvas
{
    public const int ViewW = 512, ViewH = 280, ViewScale = 2;
    public const double Horizon = 92;
    public const double Focal = 410;
    public const double EyeBack = 9, EyeHeight = 2.2;
    public static readonly Rect ViewRect = new(0, 0, ViewW * ViewScale, ViewH * ViewScale);

    private WriteableBitmap? _view;
    private int _viewVersion = -1;
    private Hole? _viewHole;

    private readonly record struct Camera(Vec Eye, Vec Dir, Vec Right);

    private Camera Cam()
    {
        var dir = Vec.FromBearing(Engine.ViewBearing);
        return new Camera(Engine.ViewFrom - dir * EyeBack, dir, dir.Right);
    }

    /// <summary>A point in the air to the screen: its position, and how many screen pixels a yard is there.</summary>
    private Point? Project(Vec3 p, out double scale)
    {
        var cam = Cam();
        var rel = p.Ground - cam.Eye;
        double depth = rel.Dot(cam.Dir);
        scale = 0;
        if (depth < 0.5) return null;
        double lateral = rel.Dot(cam.Right);
        scale = Focal / depth * ViewScale;
        return new Point((ViewW / 2.0 + lateral * Focal / depth) * ViewScale, (Horizon - (p.Z - EyeHeight) * Focal / depth) * ViewScale);
    }

    private const uint SkyTop = 0xFF4A86CC, SkyLow = 0xFFB4D2EC, Haze = 0xFFA6C4DA;

    private static uint GroundColor(Surface s, Vec w, double dist)
    {
        int gx = (int)Math.Floor(w.X), gy = (int)Math.Floor(w.Y);
        uint noise = (uint)((gx * 73856093) ^ (gy * 19349663)) % 7;
        uint c = s switch
        {
            Surface.Fairway => (int)Math.Floor(w.Y / 9) % 2 == 0 ? 0xFF4DA94Au : 0xFF57B653u,
            Surface.Tee => 0xFF5DBB58,
            Surface.Green => ((int)Math.Floor(w.X * 0.7) + (int)Math.Floor(w.Y * 0.7)) % 2 == 0 ? 0xFF68CD61u : 0xFF65CA5Eu,
            Surface.Fringe => 0xFF58BC52,
            Surface.Rough => noise < 3 ? 0xFF2F7C33u : 0xFF337F36u,
            Surface.Bunker => noise < 3 ? 0xFFE2D28Eu : 0xFFDCCB86u,
            Surface.Water => (gy + gx / 3) % 5 == 0 ? 0xFF4A8CD0u : 0xFF2E70B8u,
            _ => noise < 4 ? 0xFF1D4A24u : 0xFF22512Au,
        };
        double fog = Math.Clamp((dist - 120) / 520, 0, 0.75);
        return fog <= 0 ? c : Mix(c, Haze, fog);
    }

    private static uint Mix(uint a, uint b, double t)
    {
        uint Ch(int sh) => (uint)(((a >> sh) & 0xFF) * (1 - t) + ((b >> sh) & 0xFF) * t) << sh;
        return 0xFF000000 | Ch(16) | Ch(8) | Ch(0);
    }

    /// <summary>Draws the sky, the distant woods and the ground into the small picture, if the camera has moved.</summary>
    private unsafe void RenderGround()
    {
        var g = Engine;
        _view ??= new WriteableBitmap(new PixelSize(ViewW, ViewH), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        if (_viewVersion == g.ViewVersion && _viewHole == g.Hole) return;
        _viewVersion = g.ViewVersion;
        _viewHole = g.Hole;
        var hole = g.Hole;
        var cam = Cam();
        using var fb = _view.Lock();
        for (int y = 0; y < ViewH; y++)
        {
            uint* row = (uint*)((byte*)fb.Address + y * fb.RowBytes);
            if (y < Horizon)
            {
                uint sky = Mix(SkyTop, SkyLow, y / Horizon);
                for (int x = 0; x < ViewW; x++) row[x] = sky;
                continue;
            }
            double dy = y - Horizon + 0.5;
            double dist = EyeHeight * Focal / dy;
            for (int x = 0; x < ViewW; x++)
            {
                double lat = (x - ViewW / 2.0 + 0.5) * dist / Focal;
                var w = cam.Eye + cam.Dir * dist + cam.Right * lat;
                row[x] = dist > 900 ? Haze : GroundColor(hole.At(w), w, dist);
            }
        }
        // The far woods along the horizon, rising and falling with the bearing.
        double b = g.ViewBearing;
        for (int x = 0; x < ViewW; x++)
        {
            double a = b + (x - ViewW / 2.0) / Focal;
            int h = (int)(5 + 3 * Math.Sin(a * 7) + 2 * Math.Sin(a * 19 + 1) + 1.5 * Math.Sin(a * 41));
            for (int k = 0; k < h; k++)
            {
                int y = (int)Horizon - 1 - k;
                uint* row = (uint*)((byte*)fb.Address + y * fb.RowBytes);
                row[x] = Mix(0xFF2E5C4C, SkyLow, 0.35 + k * 0.03);
            }
        }
    }

    private void DrawView(DrawingContext dc)
    {
        RenderGround();
        using (dc.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
            dc.DrawImage(_view!, new Rect(0, 0, ViewW, ViewH), ViewRect);
        using var clip = dc.PushClip(ViewRect);
        var g = Engine;
        var hole = g.Hole;
        var cam = Cam();

        // Trees and the flag, far to near.
        var sprites = new List<(double Depth, Action Draw)>();
        foreach (var t in hole.Trees)
        {
            double depth = (t.Pos - cam.Eye).Dot(cam.Dir);
            if (depth < 1 || depth > 900) continue;
            sprites.Add((depth, () => DrawTree(dc, t, depth)));
        }
        double pinDepth = (hole.Pin - cam.Eye).Dot(cam.Dir);
        if (pinDepth > 1) sprites.Add((pinDepth, () => DrawFlag(dc, hole.Pin, pinDepth)));
        foreach (var p in g.Players.Where(p => p != g.Current && !p.Holed))
        {
            double d = (p.Ball - cam.Eye).Dot(cam.Dir);
            if (d > 1) sprites.Add((d, () => DrawBall(dc, Vec3.On(p.Ball), p.Color, shadow: false)));
        }
        foreach (var (_, draw) in sprites.OrderByDescending(s => s.Depth)) draw();

        // The golfer and the ball.
        bool flying = g.State is GameState.Flight or GameState.Result && g.Flight is not null;
        if (g.State is GameState.Address or GameState.Swing or GameState.Flight or GameState.Result)
            DrawGolfer(dc);
        if (flying)
        {
            var path = g.Flight!.Path;
            int i = Math.Clamp((int)g.FlightPoint, 0, path.Count - 1);
            var at = path[i];
            if (g.State == GameState.Result && g.Flight.Outcome is Outcome.Water or Outcome.OutOfBounds) { }
            else DrawBall(dc, at, 0xFFFFFFFF, shadow: true);
        }
        else if (g.State is GameState.Address or GameState.Swing)
            DrawBall(dc, Vec3.On(g.Current.Ball), 0xFFFFFFFF, shadow: false);
    }

    private void DrawTree(DrawingContext dc, Tree t, double depth)
    {
        var basePt = Project(Vec3.On(t.Pos), out double s);
        if (basePt is not { } b || s <= 0) return;
        if (b.X < -t.Radius * s * 2 || b.X > ViewRect.Width + t.Radius * s * 2) return;
        double fog = Math.Clamp((depth - 120) / 520, 0, 0.7);
        uint trunk = Mix(0xFF5A3A20, Haze, fog), crown = Mix(0xFF1E5E2A, Haze, fog), light = Mix(0xFF2E7A34, Haze, fog);
        double trunkW = Math.Max(1, t.Radius * 0.25 * s), trunkH = t.Height * 0.4 * s;
        dc.FillRectangle(Brush(trunk), new Rect(b.X - trunkW / 2, b.Y - trunkH, trunkW, trunkH));
        var c = new Point(b.X, b.Y - t.Height * 0.62 * s);
        dc.DrawEllipse(Brush(crown), null, c, t.Radius * s, t.Height * 0.4 * s);
        dc.DrawEllipse(Brush(light), null, c + new Point(-t.Radius * s * 0.3, -t.Height * 0.12 * s), t.Radius * s * 0.55, t.Height * 0.22 * s);
    }

    private void DrawFlag(DrawingContext dc, Vec pin, double depth)
    {
        var foot = Project(Vec3.On(pin), out double s);
        var top = Project(Vec3.On(pin, 2.6), out _);
        if (foot is not { } f || top is not { } t) return;
        double w = Math.Max(1, 0.05 * s);
        dc.DrawEllipse(Brush(0xFF103010), null, f, Math.Max(1.5, 0.12 * s), Math.Max(0.8, 0.05 * s));
        dc.DrawLine(Pen(0xFFF0F0F0, w), f, t);
        double fl = 0.9 * s, fh = 0.55 * s;
        double wave = Math.Sin(_clock * 6) * fh * 0.15;
        dc.DrawGeometry(Brush(0xFFE83A2A), null, Poly(t, t + new Point(fl, fh * 0.5 + wave), t + new Point(0, fh)));
        if (depth < 600 && Engine.State is GameState.Address or GameState.Swing)
            Text(dc, $"{Math.Round(Vec.Distance(Engine.Current.Ball, pin))}", t + new Point(0, -12), 20, Brush(0xFFF2F2F2), center: true);
    }

    private void DrawBall(DrawingContext dc, Vec3 at, uint color, bool shadow)
    {
        if (shadow && at.Z > 0.05 && Project(Vec3.On(at.Ground), out double ss) is { } sh)
            dc.DrawEllipse(Brush(0x55000000), null, sh, Math.Max(1.5, 0.07 * ss), Math.Max(0.8, 0.03 * ss));
        if (Project(at, out double s) is not { } p) return;
        double r = Math.Max(2, 0.045 * s);
        dc.DrawEllipse(Brush(color), Pen(0x99000000, 1), p, r, r);
    }

    /// <summary>The golfer, standing to the left of the ball, swinging with the meter.</summary>
    private void DrawGolfer(DrawingContext dc)
    {
        var g = Engine;
        var ball = g.State is GameState.Flight or GameState.Result ? g.ShotFrom : g.Current.Ball;
        var cam = Cam();
        var feet3 = Vec3.On(ball - cam.Right * 0.75);
        if (Project(feet3, out double s) is not { } feet) return;
        var ballPt = Project(Vec3.On(ball), out _) ?? feet;
        bool putt = g.Club.IsPutter;
        double reach = putt ? 0.45 : 1;
        // The swing: 0 at address, back (negative) with the meter, through (positive) once struck.
        double phi = g.State switch
        {
            GameState.Swing => -Math.Max(0, g.MeterValue) * 2.6 * reach,
            GameState.Flight or GameState.Result => Math.Min(1, g.StateTime * 5 + (g.State == GameState.Result ? 1 : 0)) * 2.8 * reach,
            _ => 0,
        };
        uint shirt = g.Current.Color == 0xFFE8E8F0 ? 0xFFF0F0F0 : g.Current.Color;
        var hip = feet + new Point(0.05 * s, -0.85 * s);
        var shoulder = hip + new Point(0.22 * s, -0.55 * s);
        // Legs, then the trousers' seat, the shirt, the head and cap.
        dc.DrawLine(Pen(0xFF2A2A3A, 0.16 * s), feet + new Point(-0.15 * s, 0), hip);
        dc.DrawLine(Pen(0xFF2A2A3A, 0.16 * s), feet + new Point(0.22 * s, 0), hip);
        dc.DrawLine(Pen(shirt, 0.3 * s), hip, shoulder);
        var head = shoulder + new Point(0.12 * s, -0.2 * s);
        dc.DrawEllipse(Brush(0xFFE0B48A), null, head, 0.12 * s, 0.13 * s);
        dc.DrawEllipse(Brush(0xFF1E2A50), null, head + new Point(0.02 * s, -0.06 * s), 0.13 * s, 0.07 * s);
        // Arms and club, swung about the shoulders.
        var toBall = ballPt - shoulder;
        double rest = Math.Atan2(toBall.Y, toBall.X);
        double a = rest - phi;
        var arm = new Point(Math.Cos(a), Math.Sin(a));
        var hands = shoulder + arm * (0.62 * s);
        double clubLen = putt ? 0.55 : 1.0;
        double ca = a - phi * 0.25;
        var head2 = hands + new Point(Math.Cos(ca), Math.Sin(ca)) * (clubLen * s);
        dc.DrawLine(Pen(shirt, 0.1 * s), shoulder, hands);
        dc.DrawLine(Pen(0xFFB0B0B8, Math.Max(1.5, 0.03 * s)), hands, head2);
        dc.DrawEllipse(Brush(0xFF202020), null, head2, 0.05 * s, 0.035 * s);
        dc.DrawEllipse(Brush(0xFFF0F0F0), null, hands, 0.05 * s, 0.05 * s);
    }
}
