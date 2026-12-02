using Avalonia;
using Avalonia.Media;
using AVALeaderboard.Engine;

namespace AVALeaderboard.Views;

public sealed partial class GameCanvas
{
    /// <summary>The title's lines: course, holes, level, players, start (the mouse and the drawing share these).</summary>
    public static Rect MenuRect(int i) => new(ScreenWidth / 2 - 330, 330 + i * 62, 660, 54);

    private static string ToParText(int n) => n == 0 ? "E" : n > 0 ? $"+{n}" : n.ToString();

    private void DrawTitle(DrawingContext dc)
    {
        var g = Engine;
        dc.FillRectangle(Brush(0x88000000), new Rect(0, 0, ScreenWidth, ScreenHeight));
        double cx = ScreenWidth / 2;
        Text(dc, "AVA", new Point(cx, 56), 52, Dim, center: true);
        Text(dc, "LEADERBOARD", new Point(cx, 120), 110, Brush(0xFFFFE07A), center: true);
        Text(dc, "GOLF FOR ONE TO FOUR PLAYERS", new Point(cx, 186), 32, White, center: true);
        Text(dc, "SWING: PRESS TO START, PRESS TO SET POWER, PRESS ON THE SNAP LINE", new Point(cx, 238), 24, White, center: true);
        Text(dc, "EARLY HOOKS LEFT, LATE SLICES RIGHT.  MIND THE WIND, THE WATER AND THE TREES.", new Point(cx, 266), 24, Dim, center: true);

        string[] labels = ["COURSE", "HOLES", "LEVEL", "PLAYERS", ""];
        string[] values =
        [
            g.Course.Name, g.HolesToPlay == 18 ? "18" : "9 (FRONT NINE)", g.Level.Name, g.PlayerCount.ToString(), "TEE OFF",
        ];
        string[] notes = [g.Course.Style.Blurb, g.HolesToPlay == 18 ? "PAR 72" : "PAR 36", g.Level.Blurb, "TAKING TURNS: FURTHEST FROM THE HOLE PLAYS", "PRESS ENTER"];
        for (int i = 0; i < GameEngine.MenuItems; i++)
        {
            var r = MenuRect(i);
            bool on = i == g.MenuIndex;
            dc.FillRectangle(Brush(on ? 0xCC1E4A30 : 0x99101C16), r);
            if (on) dc.DrawRectangle(null, Pen(0xFFFFD84A, 2), r);
            if (i < 4)
            {
                Text(dc, labels[i], new Point(r.X + 20, r.Y + 18), 26, Dim);
                Text(dc, $"<  {values[i]}  >", new Point(r.X + 190, r.Y + 18), 32, on ? Gold : White);
                Text(dc, notes[i], new Point(r.X + 190, r.Y + 42), 18, Dim);
            }
            else Text(dc, values[i], r.Center, 40, on && _clock % 1 < 0.65 ? Gold : White, center: true);
        }
        Text(dc, "UP/DOWN CHOOSE   LEFT/RIGHT CHANGE   ENTER TEES OFF   MOUSE, KEYBOARD OR GAMEPAD", new Point(cx, 664), 22, Dim, center: true);
        var best = g.Records.Entries.FirstOrDefault();
        if (best is not null) Text(dc, $"COURSE RECORD {ToParText(best.ToPar)}  {best.Initials}", new Point(cx, 700), 26, Cyan, center: true);
        Text(dc, "© 2026 LONNIE WATSON", new Point(cx, 740), 20, Dim, center: true);
    }

    private void DrawHoleIntro(DrawingContext dc)
    {
        var g = Engine;
        var h = g.Hole;
        dc.FillRectangle(Brush(0xD80A120E), ViewRect);
        DrawBigMap(dc, new Rect(560, 20, 400, 520));
        Text(dc, $"HOLE {h.Number}", new Point(60, 90), 96, Gold);
        Text(dc, $"PAR {h.Par}", new Point(60, 180), 64, White);
        Text(dc, $"{h.Yards} YARDS", new Point(60, 250), 52, White);
        Text(dc, g.Course.Name, new Point(60, 320), 34, Dim);
        double mph = g.Wind.Length;
        Text(dc, mph < 0.5 ? "NO WIND" : $"WIND {Math.Round(mph)} MPH", new Point(60, 370), 34, Cyan);
        if (h.Ponds.Count > 0) Text(dc, "WATER IN PLAY", new Point(60, 416), 30, Brush(0xFF5CB8FF));
        if (g.Players.Count > 1) Text(dc, $"{g.Current.Name} HAS THE HONOUR", new Point(60, 470), 30, Brush(g.Current.Color));
        if (_clock % 1 < 0.65) Text(dc, "PRESS SPACE", new Point(60, 520), 26, Dim);
    }

    /// <summary>The leaderboard after each hole: best first, with each player's score on the hole just played.</summary>
    private void DrawLeaderboard(DrawingContext dc, bool final)
    {
        var g = Engine;
        var box = new Rect(140, 30, 744, 500);
        dc.FillRectangle(Brush(0xF0102A1C), box);
        dc.DrawRectangle(null, Pen(0xFFFFD84A, 3), box);
        Text(dc, "LEADERBOARD", new Point(box.Center.X, box.Y + 50), 72, Gold, center: true);
        Text(dc, $"{g.Course.Name}  -  AFTER HOLE {g.Hole.Number}", new Point(box.Center.X, box.Y + 104), 28, Dim, center: true);
        double y = box.Y + 160;
        Text(dc, "POS", new Point(box.X + 40, y), 26, Dim);
        Text(dc, "PLAYER", new Point(box.X + 130, y), 26, Dim);
        Text(dc, "HOLE", new Point(box.X + 430, y), 26, Dim, center: true);
        Text(dc, "THRU", new Point(box.X + 540, y), 26, Dim, center: true);
        Text(dc, "TOTAL", new Point(box.X + 660, y), 26, Dim, center: true);
        var leaders = g.Leaders();
        for (int i = 0; i < leaders.Count; i++)
        {
            var p = leaders[i];
            y = box.Y + 220 + i * 60;
            int tp = g.ToPar(p);
            int pos = leaders.FindIndex(q => g.ToPar(q) == tp) + 1;
            bool tied = leaders.Count(q => g.ToPar(q) == tp) > 1;
            int last = p.Card[g.HoleIndex];
            Text(dc, (tied ? "T" : "") + pos, new Point(box.X + 40, y), 44, White);
            Text(dc, p.Name, new Point(box.X + 130, y), 44, Brush(p.Color));
            Text(dc, last.ToString(), new Point(box.X + 430, y), 44, last < g.Hole.Par ? Green : last > g.Hole.Par ? Red : White, center: true);
            Text(dc, g.Thru(p).ToString(), new Point(box.X + 540, y), 44, White, center: true);
            Text(dc, ToParText(tp), new Point(box.X + 660, y), 48, tp < 0 ? Red : tp == 0 ? White : Brush(0xFF7AB0FF), center: true);
        }
        if (!final && _clock % 1 < 0.65)
            Text(dc, g.HoleIndex + 1 >= g.HolesToPlay ? "PRESS SPACE FOR THE CARD" : "PRESS SPACE FOR THE NEXT HOLE", new Point(box.Center.X, box.Bottom - 30), 26, Dim, center: true);
    }

    /// <summary>The card at the end of the round: every hole, every player.</summary>
    private void DrawScorecard(DrawingContext dc)
    {
        var g = Engine;
        var box = new Rect(24, 24, 976, 516);
        dc.FillRectangle(Brush(0xF4F2EEDC), box);
        dc.DrawRectangle(null, Pen(0xFF2E5A3E, 3), box);
        var ink = Brush(0xFF1E2A22);
        var faint = Brush(0xFF6A7A6E);
        Text(dc, $"{g.Course.Name}  -  THE CARD", new Point(box.Center.X, box.Y + 36), 50, Brush(0xFF2E5A3E), center: true);
        int halves = g.HolesToPlay == 18 ? 2 : 1;
        double cellW = 56, x0 = box.X + 150;
        for (int half = 0; half < halves; half++)
        {
            double y0 = box.Y + 84 + half * 210;
            Text(dc, "HOLE", new Point(box.X + 20, y0), 24, faint);
            Text(dc, "PAR", new Point(box.X + 20, y0 + 30), 24, faint);
            int parSum = 0;
            for (int i = 0; i < 9; i++)
            {
                var h = g.Course.Holes[half * 9 + i];
                parSum += h.Par;
                Text(dc, h.Number.ToString(), new Point(x0 + i * cellW, y0), 24, faint, center: true);
                Text(dc, h.Par.ToString(), new Point(x0 + i * cellW, y0 + 30), 26, ink, center: true);
            }
            Text(dc, half == 0 ? "OUT" : "IN", new Point(x0 + 9 * cellW + 10, y0), 24, faint, center: true);
            Text(dc, parSum.ToString(), new Point(x0 + 9 * cellW + 10, y0 + 30), 26, ink, center: true);
            for (int pi = 0; pi < g.Players.Count; pi++)
            {
                var p = g.Players[pi];
                double y = y0 + 64 + pi * 34;
                Text(dc, p.Name, new Point(box.X + 20, y), 26, Brush(p.Color == 0xFFE8E8F0 ? 0xFF1E2A22 : p.Color));
                int sum = 0;
                for (int i = 0; i < 9; i++)
                {
                    int hi = half * 9 + i;
                    int s = p.Card[hi];
                    sum += s;
                    if (s == 0) continue;
                    int par = g.Course.Holes[hi].Par;
                    var c = new Point(x0 + i * cellW, y);
                    // Circled for under par, boxed for over.
                    if (s < par) dc.DrawEllipse(null, Pen(0xFFC03020, 2), c, 15, 14);
                    if (s > par) dc.DrawRectangle(null, Pen(0xFF2A4AA0, 2), new Rect(c.X - 14, c.Y - 13, 28, 26));
                    Text(dc, s.ToString(), c, 28, ink, center: true);
                }
                Text(dc, sum.ToString(), new Point(x0 + 9 * cellW + 10, y), 28, ink, center: true);
            }
        }
        double tx = box.Right - 150;
        Text(dc, "TOTAL", new Point(tx, box.Y + 84), 24, faint, center: true);
        for (int pi = 0; pi < g.Players.Count; pi++)
        {
            var p = g.Players[pi];
            Text(dc, $"{p.Card.Take(g.HolesToPlay).Sum()}  ({ToParText(g.ToPar(p))})", new Point(tx, box.Y + 148 + pi * 34), 30, ink, center: true);
        }
        var winner = g.Leaders().First();
        if (g.Players.Count > 1) Text(dc, $"{winner.Name} WINS AT {ToParText(g.ToPar(winner))}", new Point(box.Center.X, box.Bottom - 30), 34, Brush(0xFF2E5A3E), center: true);
        else Text(dc, $"A ROUND OF {winner.Card.Take(g.HolesToPlay).Sum()}, {ToParText(g.ToPar(winner))}", new Point(box.Center.X, box.Bottom - 30), 34, Brush(0xFF2E5A3E), center: true);
    }

    private void DrawRecords(DrawingContext dc)
    {
        dc.FillRectangle(Brush(0xC8000000), new Rect(0, 0, ScreenWidth, ScreenHeight));
        Text(dc, "THE BEST ROUNDS", new Point(ScreenWidth / 2, 90), 64, Gold, center: true);
        double y = 170;
        Text(dc, "PLACE", new Point(170, y), 28, Dim);
        Text(dc, "SCORE", new Point(380, y), 28, Dim, right: true);
        Text(dc, "NAME", new Point(430, y), 28, Dim);
        Text(dc, "COURSE", new Point(530, y), 28, Dim);
        Text(dc, "HOLES", new Point(850, y), 28, Dim, right: true);
        var table = Engine.Records.Entries;
        for (int i = 0; i < table.Count; i++)
        {
            var e = table[i];
            bool fresh = i == Engine.NewEntryIndex;
            if (fresh && _clock % 0.5 > 0.35) continue;
            var brush = fresh ? Gold : i == 0 ? Cyan : White;
            string place = i switch { 0 => "1ST", 1 => "2ND", 2 => "3RD", _ => $"{i + 1}TH" };
            y = 214 + i * 42;
            Text(dc, place, new Point(170, y), 38, brush);
            Text(dc, ToParText(e.ToPar), new Point(380, y), 38, brush, right: true);
            Text(dc, e.Initials, new Point(430, y), 38, brush);
            Text(dc, Course.Styles[Math.Clamp(e.Course, 0, Course.Styles.Count - 1)].Name, new Point(530, y), 38, brush);
            Text(dc, e.Holes.ToString(), new Point(850, y), 38, brush, right: true);
        }
        if (_clock % 1 < 0.65)
            Text(dc, "PRESS ENTER OR CLICK", new Point(ScreenWidth / 2, 690), 36, White, center: true);
    }

    private void DrawInitials(DrawingContext dc)
    {
        var entry = Engine.Initials;
        if (entry is null) return;
        var box = new Rect(ScreenWidth / 2 - 300, 180, 600, 220);
        dc.FillRectangle(Brush(0xF010241A), box);
        dc.DrawRectangle(null, Pen(0xFFFFD84A, 2), box);
        Text(dc, "ONE OF THE BEST ROUNDS!", new Point(box.Center.X, box.Y + 34), 44, Gold, center: true);
        var best = Engine.Leaders().First();
        Text(dc, $"{best.Name}  {ToParText(Engine.ToPar(best))}", new Point(box.Center.X, box.Y + 74), 30, White, center: true);
        for (int i = 0; i < RecordTable.InitialsLength; i++)
        {
            var at = new Point(box.Center.X - 60 + i * 60, box.Y + 130);
            bool cursor = i == entry.Cursor;
            Text(dc, entry.Initials[i].ToString(), at, 72, cursor ? Gold : White, center: true);
            if (cursor && _clock % 0.6 < 0.4) dc.FillRectangle(Gold, new Rect(at.X - 18, at.Y + 32, 36, 4));
        }
        Text(dc, "TYPE, OR UP/DOWN AND SPACE.  ENTER WHEN DONE", new Point(box.Center.X, box.Bottom - 22), 22, Dim, center: true);
    }
}
