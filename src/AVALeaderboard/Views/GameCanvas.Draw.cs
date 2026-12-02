using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using AVALeaderboard.Engine;
using AVALeaderboard.Models;

namespace AVALeaderboard.Views;

public sealed partial class GameCanvas
{
    private static readonly Dictionary<uint, IBrush> BrushCache = [];
    private static readonly Dictionary<(uint, double), IPen> PenCache = [];
    private static readonly Typeface Retro = new(new FontFamily("avares://AVALeaderboard/Assets/Fonts#VT323"));

    private static IBrush Brush(uint argb)
    {
        if (!BrushCache.TryGetValue(argb, out var b))
            BrushCache[argb] = b = new ImmutableSolidColorBrush(Color.FromUInt32(argb));
        return b;
    }

    private static IPen Pen(uint argb, double width)
    {
        width = Math.Round(width * 4) / 4;
        if (!PenCache.TryGetValue((argb, width), out var p))
            PenCache[(argb, width)] = p = new ImmutablePen((IImmutableBrush)Brush(argb), width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        return p;
    }

    private static uint Alpha(uint argb, double a) => ((uint)Math.Clamp(a * 255, 0, 255) << 24) | (argb & 0xFFFFFF);

    private static readonly IBrush White = Brush(0xFFF2F2F2);
    private static readonly IBrush Gold = Brush(0xFFFFD84A);
    private static readonly IBrush Red = Brush(0xFFFF5A4A);
    private static readonly IBrush Green = Brush(0xFF6CF07A);
    private static readonly IBrush Cyan = Brush(0xFF5CE1FF);
    private static readonly IBrush Dim = Brush(0xFF8FA09A);
    private static readonly IBrush Panel = Brush(0xFF14241C);

    private const double PanelY = ViewH * ViewScale;
    public static readonly Rect MapRect = new(826, PanelY + 8, 190, 192);
    public static readonly Rect MeterRect = new(300, PanelY + 150, 420, 34);
    public static readonly Rect ClubUpRect = new(300, PanelY + 10, 40, 34);
    public static readonly Rect ClubDownRect = new(300, PanelY + 52, 40, 34);

    private void DrawScreen(DrawingContext dc)
    {
        var g = Engine;
        dc.FillRectangle(Brush(0xFF0A120E), new Rect(0, 0, ScreenWidth, ScreenHeight));
        switch (g.State)
        {
            case GameState.Title:
                DrawView(dc);
                dc.FillRectangle(Brush(0xFF0E2016), new Rect(0, PanelY, ScreenWidth, ScreenHeight - PanelY));
                DrawTitle(dc);
                return;
            case GameState.HighScores:
                DrawView(dc);
                dc.FillRectangle(Brush(0xFF0E2016), new Rect(0, PanelY, ScreenWidth, ScreenHeight - PanelY));
                DrawRecords(dc);
                return;
        }
        DrawView(dc);
        DrawPanel(dc);
        switch (g.State)
        {
            case GameState.HoleIntro:
                DrawHoleIntro(dc);
                break;
            case GameState.Leaderboard:
                DrawLeaderboard(dc, final: false);
                break;
            case GameState.RoundOver or GameState.EnterInitials:
                DrawScorecard(dc);
                if (g.State == GameState.EnterInitials) DrawInitials(dc);
                break;
            default:
                if (ShowMap) DrawBigMap(dc, new Rect(312, 10, 400, 540));
                DrawMessage(dc);
                break;
        }
        if (g.State == GameState.Paused) Overlay(dc, "PAUSED", "ANY KEY TO GO ON   ESC FOR THE TITLE");
        if (g.Demo) DrawDemoCaption(dc);
    }

    private void DrawMessage(DrawingContext dc)
    {
        var g = Engine;
        if (string.IsNullOrEmpty(g.Message)) return;
        if (g.State is not (GameState.Result or GameState.Address)) return;
        bool big = g.State == GameState.Result;
        var r = new Rect(ScreenWidth / 2 - 330, 14, 660, string.IsNullOrEmpty(g.Message2) ? 58 : 92);
        dc.FillRectangle(Brush(0x99000000), r);
        Text(dc, g.Message, new Point(r.Center.X, r.Y + 30), big ? 52 : 40, Brush(big ? g.MessageColor : g.Current.Color), center: true);
        if (!string.IsNullOrEmpty(g.Message2)) Text(dc, g.Message2, new Point(r.Center.X, r.Y + 70), 28, White, center: true);
    }

    // ----- the panel -----------------------------------------------------------------------------

    private void DrawPanel(DrawingContext dc)
    {
        var g = Engine;
        var p = g.Current;
        var hole = g.Hole;
        dc.FillRectangle(Panel, new Rect(0, PanelY, ScreenWidth, ScreenHeight - PanelY));
        dc.FillRectangle(Brush(0xFF2E5A3E), new Rect(0, PanelY, ScreenWidth, 3));

        // The player and the hole.
        Text(dc, p.Name, new Point(20, PanelY + 26), 38, Brush(p.Color));
        Text(dc, $"HOLE {hole.Number}   PAR {hole.Par}   {hole.Yards} YDS", new Point(20, PanelY + 62), 28, White);
        Text(dc, $"STROKE {p.Strokes + (p.Holed ? 0 : 1)}", new Point(20, PanelY + 94), 28, Gold);
        int toPar = g.ToPar(p);
        Text(dc, $"ROUND {(toPar == 0 ? "E" : toPar > 0 ? $"+{toPar}" : toPar.ToString())}", new Point(160, PanelY + 94), 28, toPar < 0 ? Green : toPar > 0 ? Red : White);
        double toPin = Vec.Distance(p.Ball, hole.Pin);
        Text(dc, g.Club.IsPutter || p.Lie == Surface.Green ? $"TO PIN {GameEngine.Feet(toPin)} FT" : $"TO PIN {Math.Round(toPin)} YDS", new Point(20, PanelY + 126), 28, White);
        Text(dc, $"LIE: {LieName(p.Lie)}", new Point(20, PanelY + 158), 28, p.Lie is Surface.Rough or Surface.Bunker ? Brush(0xFFFF9A6A) : Dim);
        Text(dc, $"{g.Course.Name}  ·  {g.Level.Name}", new Point(20, PanelY + 188), 22, Dim);

        // The club.
        bool canChange = g.State == GameState.Address && !g.Demo;
        dc.FillRectangle(Brush(canChange ? 0xFF24402E : 0xFF1A2E22), ClubUpRect);
        dc.FillRectangle(Brush(canChange ? 0xFF24402E : 0xFF1A2E22), ClubDownRect);
        dc.DrawGeometry(canChange ? White : Dim, null, Poly(ClubUpRect.Center + new Point(-9, 6), ClubUpRect.Center + new Point(9, 6), ClubUpRect.Center + new Point(0, -7)));
        dc.DrawGeometry(canChange ? White : Dim, null, Poly(ClubDownRect.Center + new Point(-9, -6), ClubDownRect.Center + new Point(9, -6), ClubDownRect.Center + new Point(0, 7)));
        Text(dc, g.Club.Name, new Point(352, PanelY + 36), 44, Gold);
        Text(dc, g.Club.IsPutter ? $"UP TO {Physics.PuttReach * 3:0} FT" : $"CARRIES {Math.Round(g.Club.CarryFrom(p.Lie))} YDS", new Point(352, PanelY + 74), 28, White);
        Text(dc, g.Level.Snap && !g.Club.IsPutter ? "SPACE: SWING, SET POWER, SNAP" : "SPACE: SWING, SET POWER", new Point(300, PanelY + 112), 22, Dim);
        DrawMeter(dc);
        DrawWind(dc, new Point(770, PanelY + 70));
        DrawSmallMap(dc);
    }

    private static string LieName(Surface s) => s switch
    {
        Surface.Tee => "TEE",
        Surface.Fairway => "FAIRWAY",
        Surface.Rough => "ROUGH",
        Surface.Green => "GREEN",
        Surface.Fringe => "FRINGE",
        Surface.Bunker => "BUNKER",
        _ => s.ToString().ToUpperInvariant(),
    };

    /// <summary>The swing meter: power fills to the right; the downswing comes back past the snap line.</summary>
    private void DrawMeter(DrawingContext dc)
    {
        var g = Engine;
        var r = MeterRect;
        double X(double v) => r.X + (v - GameEngine.MeterBottom) / (1 - GameEngine.MeterBottom) * r.Width;
        dc.FillRectangle(Brush(0xFF0A120E), r);
        // The snap window, either side of the snap line.
        if (g.Level.Snap && !g.Club.IsPutter)
            dc.FillRectangle(Brush(0xFF2E6A3A), new Rect(X(-g.Level.SnapWindow), r.Y, X(g.Level.SnapWindow) - X(-g.Level.SnapWindow), r.Height));
        // Quarter marks.
        foreach (double v in new[] { 0.25, 0.5, 0.75, 1.0 })
            dc.FillRectangle(Brush(0xFF3A5A48), new Rect(X(v) - 1, r.Y, 2, r.Height));
        dc.FillRectangle(White, new Rect(X(0) - 1.5, r.Y - 4, 3, r.Height + 8));
        double v0 = g.State switch
        {
            GameState.Swing => g.MeterValue,
            GameState.Flight or GameState.Result => g.Power,
            _ => 0,
        };
        if (g.State is GameState.Swing && g.Meter == MeterPhase.Back || g.State is GameState.Flight or GameState.Result)
            dc.FillRectangle(Brush(0xFFFFD84A), new Rect(X(0), r.Y + 6, Math.Max(0, X(v0) - X(0)), r.Height - 12));
        if (g.State == GameState.Swing && g.Meter == MeterPhase.Down)
        {
            dc.FillRectangle(Brush(0x66FFD84A), new Rect(X(0), r.Y + 6, X(g.Power) - X(0), r.Height - 12));
            dc.FillRectangle(Red, new Rect(X(g.MeterValue) - 2, r.Y - 6, 4, r.Height + 12));
        }
        dc.DrawRectangle(null, Pen(0xFF6A8A78, 1.5), r);
        if (g.Level.Snap && !g.Club.IsPutter) Text(dc, "SNAP", new Point(X(0), r.Bottom + 12), 18, Dim, center: true);
        Text(dc, "POWER", new Point(X(1) - 26, r.Bottom + 12), 18, Dim, center: true);
        if (g.State is GameState.Flight or GameState.Result && !g.Club.IsPutter && g.Level.Snap)
        {
            string snap = Math.Abs(g.Snap) < 0.35 ? "STRAIGHT" : g.Snap < 0 ? (g.Snap < -1 ? "BIG HOOK" : "HOOK") : (g.Snap > 1 ? "BIG SLICE" : "SLICE");
            Text(dc, $"{Math.Round(g.Power * 100)}%  {snap}", new Point(r.Right, r.Y - 14), 22, White, right: true);
        }
    }

    /// <summary>The wind: an arrow the way it blows, turned so up is the way the golfer faces.</summary>
    private void DrawWind(DrawingContext dc, Point c)
    {
        var g = Engine;
        dc.DrawEllipse(Brush(0xFF0A120E), Pen(0xFF3A5A48, 2), c, 42, 42);
        Text(dc, "WIND", c + new Point(0, -58), 20, Dim, center: true);
        double mph = g.Wind.Length;
        if (mph < 0.5)
        {
            Text(dc, "CALM", c, 24, White, center: true);
            return;
        }
        double a = g.Wind.Bearing - g.ViewBearing;
        var d = new Point(Math.Sin(a), -Math.Cos(a));
        var tip = c + d * 34;
        var tail = c - d * 30;
        var side = new Point(-d.Y, d.X);
        dc.DrawLine(Pen(0xFF5CE1FF, 4), tail, tip);
        dc.DrawGeometry(Cyan, null, Poly(tip + d * 4, tip - d * 12 + side * 9, tip - d * 12 - side * 9));
        Text(dc, $"{Math.Round(mph)} MPH", c + new Point(0, 62), 24, White, center: true);
    }

    // ----- maps ----------------------------------------------------------------------------------

    private readonly Dictionary<(Hole, int, int), WriteableBitmap> _maps = [];

    private static uint MapColor(Surface s) => s switch
    {
        Surface.Fairway => 0xFF4DA94A,
        Surface.Tee => 0xFF5DBB58,
        Surface.Green => 0xFF74D96C,
        Surface.Fringe => 0xFF5FC258,
        Surface.Rough => 0xFF2C6E30,
        Surface.Bunker => 0xFFE2D28E,
        Surface.Water => 0xFF2E70B8,
        _ => 0xFF153A1C,
    };

    /// <summary>The hole from above, fitted to a box (tee at the bottom), drawn once and kept.</summary>
    private unsafe (WriteableBitmap Bitmap, double Scale, Rect At) Map(Hole hole, Rect box)
    {
        double scale = Math.Min(box.Width / hole.GridWidth, box.Height / hole.GridHeight);
        int w = Math.Max(1, (int)(hole.GridWidth * scale)), h = Math.Max(1, (int)(hole.GridHeight * scale));
        var at = new Rect(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
        if (!_maps.TryGetValue((hole, w, h), out var bmp))
        {
            bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using var fb = bmp.Lock();
            for (int y = 0; y < h; y++)
            {
                uint* row = (uint*)((byte*)fb.Address + y * fb.RowBytes);
                for (int x = 0; x < w; x++)
                {
                    var wpt = new Vec(hole.MinX + (x + 0.5) / scale, hole.MinY + hole.GridHeight - (y + 0.5) / scale);
                    row[x] = MapColor(hole.At(wpt));
                }
            }
            _maps[(hole, w, h)] = bmp;
        }
        return (bmp, scale, at);
    }

    private static Point MapPoint(Hole hole, double scale, Rect at, Vec w) =>
        new(at.X + (w.X - hole.MinX) * scale, at.Y + (hole.MinY + hole.GridHeight - w.Y) * scale);

    private void DrawSmallMap(DrawingContext dc) => DrawMapIn(dc, MapRect, small: true);

    private void DrawBigMap(DrawingContext dc, Rect box)
    {
        dc.FillRectangle(Brush(0xE00A120E), box.Inflate(8));
        DrawMapIn(dc, box, small: false);
    }

    private void DrawMapIn(DrawingContext dc, Rect box, bool small)
    {
        var g = Engine;
        var hole = g.Hole;
        var (bmp, scale, at) = Map(hole, box);
        dc.DrawImage(bmp, new Rect(0, 0, bmp.PixelSize.Width, bmp.PixelSize.Height), at);
        foreach (var t in hole.Trees)
        {
            var tp = MapPoint(hole, scale, at, t.Pos);
            dc.DrawEllipse(Brush(0xFF0E3A16), null, tp, Math.Max(1.2, t.Radius * scale), Math.Max(1.2, t.Radius * scale));
        }
        var pin = MapPoint(hole, scale, at, hole.Pin);
        dc.DrawLine(Pen(0xFFF0F0F0, 1.5), pin, pin + new Point(0, small ? -9 : -16));
        dc.DrawGeometry(Brush(0xFFE83A2A), null, Poly(pin + new Point(0, small ? -9 : -16), pin + new Point(small ? 7 : 11, small ? -6 : -11), pin + new Point(0, small ? -4 : -7)));
        // The aim: a line from the ball as far as the club carries.
        if (g.State is GameState.Address or GameState.Swing)
        {
            var b = g.Current.Ball;
            double reach = g.Club.IsPutter ? Vec.Distance(b, hole.Pin) * 1.2 : g.Club.CarryFrom(g.Current.Lie);
            var end = b + Vec.FromBearing(g.Aim) * reach;
            dc.DrawLine(Pen(0xCCFFFFFF, 1.5), MapPoint(hole, scale, at, b), MapPoint(hole, scale, at, end));
        }
        if (g.State is GameState.Flight or GameState.Result && g.Flight is { } f)
        {
            int n = Math.Clamp((int)g.FlightPoint, 0, f.Path.Count - 1);
            for (int i = 1; i <= n; i += 2)
                dc.DrawLine(Pen(0xAAFFFFFF, 1.5), MapPoint(hole, scale, at, f.Path[i - 1].Ground), MapPoint(hole, scale, at, f.Path[i].Ground));
        }
        foreach (var p in g.Players.Where(p => !p.Holed || p == g.Current && g.State is GameState.Flight))
        {
            var bp = MapPoint(hole, scale, at, p == g.Current && g.State is GameState.Flight && g.Flight is { } fl ? fl.Path[Math.Clamp((int)g.FlightPoint, 0, fl.Path.Count - 1)].Ground : p.Ball);
            dc.DrawEllipse(Brush(p.Color), Pen(0xFF000000, 1), bp, small ? 3 : 4.5, small ? 3 : 4.5);
        }
    }

    // ----- helpers -------------------------------------------------------------------------------

    private static StreamGeometry Poly(params Point[] pts)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(pts[0], true);
            for (int i = 1; i < pts.Length; i++) ctx.LineTo(pts[i]);
            ctx.EndFigure(true);
        }
        return geo;
    }

    private static void Text(DrawingContext dc, string text, Point at, double size, IBrush brush, bool center = false, bool right = false)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Retro, size, brush);
        double x = center ? at.X - ft.Width / 2 : right ? at.X - ft.Width : at.X;
        dc.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
    }

    private static void Overlay(DrawingContext dc, string big, string small)
    {
        dc.FillRectangle(Brush(0xAA000000), ViewRect);
        Text(dc, big, new Point(ViewRect.Center.X, ViewRect.Center.Y - 20), 72, White, center: true);
        Text(dc, small, new Point(ViewRect.Center.X, ViewRect.Center.Y + 34), 28, Dim, center: true);
    }

    private void DrawDemoCaption(DrawingContext dc)
    {
        var r = new Rect(0, ViewRect.Bottom - 50, ScreenWidth, 44);
        dc.FillRectangle(Brush(0xAA000000), r);
        if (_clock % 1 < 0.65)
            Text(dc, "DEMONSTRATION  -  PRESS ENTER OR CLICK TO PLAY", r.Center, 30, Gold, center: true);
    }
}
