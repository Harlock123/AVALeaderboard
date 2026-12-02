using System.Diagnostics;
using AVALeaderboard.Engine;
using AVALeaderboard.Models;

namespace AVALeaderboard.Tests;

/// <summary>Not a test: the computer golfer plays each course, hole by hole, for tuning. Run with GOLF_BALANCE=1.</summary>
public sealed class BalanceProbe(ITestOutputHelper output)
{
    [Fact]
    public void Report()
    {
        if (Environment.GetEnvironmentVariable("GOLF_BALANCE") != "1") return;
        int level = int.Parse(Environment.GetEnvironmentVariable("GOLF_LEVEL") ?? "2");
        double spread = double.Parse(Environment.GetEnvironmentVariable("GOLF_SPREAD") ?? "0", System.Globalization.CultureInfo.InvariantCulture);
        var dir = Path.Combine(Path.GetTempPath(), "golf-balance-" + Guid.NewGuid().ToString("N"));
        for (int c = 0; c < Course.Styles.Count; c++)
        {
            var sw = Stopwatch.StartNew();
            var g = new GameEngine(1, RecordTable.Load(dir)) { Silent = true };
            g.SetChoices(c, 18, level, 1);
            g.StartRound();
            var pilot = new AttractPilot(3) { Spread = spread };
            int water = 0, ob = 0, trees = 0;
            var holes = new List<string>();
            for (int i = 0; i < 60 * 60 * 120 && g.State is not (GameState.RoundOver or GameState.HighScores or GameState.EnterInitials); i++)
            {
                var before = g.State;
                pilot.Act(g, Field.Step);
                g.Step();
                if (before == GameState.Flight && g.State == GameState.Result && g.Flight is { } f)
                {
                    if (f.Outcome == Outcome.Water) water++;
                    if (f.Outcome == Outcome.OutOfBounds) ob++;
                    if (f.HitTree) trees++;
                }
            }
            var p = g.Players[0];
            output.WriteLine($"== {g.Course.Name}: {p.Card.Sum()} ({g.ToPar(p):+#;-#;E}) water {water} ob {ob} trees {trees}  {sw.Elapsed.TotalSeconds:0.0}s  state {g.State}");
            output.WriteLine("   pars  " + string.Join(" ", g.Course.Holes.Select(h => h.Par)));
            output.WriteLine("   card  " + string.Join(" ", p.Card));
            output.WriteLine("   yards " + string.Join(" ", g.Course.Holes.Select(h => h.Yards)));
        }
    }
}
