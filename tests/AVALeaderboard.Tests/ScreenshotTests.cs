using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using AVALeaderboard.Engine;
using AVALeaderboard.Models;
using AVALeaderboard.Views;

namespace AVALeaderboard.Tests;

/// <summary>
/// Draws the game in a real (headless) window at the moments worth showing. Set GOLF_SHOTS to a folder to save them as
/// PNGs: the README's screenshots come from here.
/// </summary>
public sealed class ScreenshotTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "golf-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private (Window W, GameCanvas Canvas, GameEngine G) Open(int seed = 11)
    {
        var g = new GameEngine(seed, RecordTable.Load(_dir)) { Silent = true };
        var canvas = new GameCanvas(g, new SoundManager(silent: true), startTimer: false);
        var w = new Window { Width = 1024, Height = 768, Content = canvas };
        w.Show();
        Pump();
        return (w, canvas, g);
    }

    private static void Pump()
    {
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
    }

    private static void Shot(Window w, GameCanvas c, string name, double clock = 0.2)
    {
        c.SetClock(clock);
        c.InvalidateVisual();
        Pump();
        var dir = Environment.GetEnvironmentVariable("GOLF_SHOTS");
        var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        frame.Save(Path.Combine(dir, $"AVALeaderboard-{name}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    private static void Round(GameEngine g, int course, int players = 1, int level = 1, int holes = 18)
    {
        g.SetChoices(course, holes, level, players);
        g.StartRound();
    }

    /// <summary>The computer plays until the condition holds.</summary>
    private static void PlayUntil(GameEngine g, Func<bool> done, int seconds = 3000, double spread = 0)
    {
        var pilot = new AttractPilot(3) { Spread = spread };
        for (int i = 0; i < 60 * seconds && !done(); i++)
        {
            pilot.Act(g, Field.Step);
            g.Step();
        }
        Assert.True(done());
    }

    [AvaloniaFact]
    public void The_title_screen()
    {
        var (w, c, g) = Open();
        g.Idle(30);
        Shot(w, c, "title");
        w.Close();
    }

    [AvaloniaFact]
    public void A_holes_introduction()
    {
        var (w, c, g) = Open();
        Round(g, 2);
        int hole = g.Course.Holes.ToList().FindIndex(h => h.Par == 4 && h.Ponds.Count > 0);
        g.GoToHole(Math.Max(0, hole));
        // Back to the introduction for that hole.
        typeof(GameEngine).GetMethod("StartHole", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(g, null);
        Shot(w, c, "intro");
        w.Close();
    }

    [AvaloniaFact]
    public void On_the_tee()
    {
        var (w, c, g) = Open();
        Round(g, 1);
        g.GoToHole(1);
        Shot(w, c, "tee");
        w.Close();
    }

    [AvaloniaFact]
    public void The_backswing()
    {
        var (w, c, g) = Open();
        Round(g, 0, level: 2);
        g.GoToHole(3);
        g.Press();
        g.Idle((int)(0.72 * g.Level.BackSeconds * 60));
        Assert.Equal(MeterPhase.Back, g.Meter);
        Shot(w, c, "swing");
        w.Close();
    }

    [AvaloniaFact]
    public void A_drive_in_the_air()
    {
        var (w, c, g) = Open();
        Round(g, 3, level: 2);
        g.GoToHole(4);
        g.Hit(1, 0.3);
        while (g.Flight!.Path[(int)g.FlightPoint].Z < 9 && g.State == GameState.Flight) g.Step();
        g.Idle(14);
        Assert.Equal(GameState.Flight, g.State);
        Shot(w, c, "flight");
        w.Close();
    }

    [AvaloniaFact]
    public void Lining_up_a_putt()
    {
        var (w, c, g) = Open();
        Round(g, 1, level: 1);
        g.GoToHole(5);
        var h = g.Hole;
        var at = h.Pin + (h.Tee - h.Pin).Normalized * 6;
        g.PlaceBall(at);
        Assert.True(g.Club.IsPutter);
        Shot(w, c, "putt");
        w.Close();
    }

    [AvaloniaFact]
    public void Through_the_woods()
    {
        var (w, c, g) = Open();
        Round(g, 1, level: 1);
        g.GoToHole(0);
        var h = g.Hole;
        var at = Enumerable.Range(0, 300).Select(s => h.PointAlong(s).P).First(p => h.At(p) == Surface.Fairway && Vec.Distance(p, h.Pin) is > 150 and < 190);
        g.PlaceBall(at);
        Shot(w, c, "approach");
        w.Close();
    }

    [AvaloniaFact]
    public void A_birdie()
    {
        var (w, c, g) = Open();
        Round(g, 0, level: 1);
        g.Current.Strokes = 2;
        var h = g.Hole;
        g.PlaceBall(h.Pin + (h.Tee - h.Pin).Normalized * 3);
        g.Aim = (h.Pin - g.Current.Ball).Bearing;
        g.Hit(3.4 / Physics.PuttReach);
        g.RunShot();
        Assert.Equal("BIRDIE!", g.Message);
        g.Idle(10);
        Shot(w, c, "birdie");
        w.Close();
    }

    [AvaloniaFact]
    public void The_leaderboard()
    {
        var (w, c, g) = Open(seed: 5);
        Round(g, 3, players: 4, level: 1);
        PlayUntil(g, () => g.State == GameState.Leaderboard && g.HoleIndex == 2, spread: 1.6);
        var names = new[] { "LONNIE", "AVA", "SAM", "JO" };
        for (int i = 0; i < 4; i++) typeof(Player).GetProperty("Name")!.SetValue(g.Players[i], names[i]);
        Shot(w, c, "leaderboard");
        w.Close();
    }

    [AvaloniaFact]
    public void The_card_initials_and_the_records()
    {
        var (w, c, g) = Open(seed: 6);
        Round(g, 2, players: 2, level: 1, holes: 18);
        PlayUntil(g, () => g.State == GameState.RoundOver, seconds: 6000, spread: 1.2);
        Shot(w, c, "card");
        g.Press();
        if (g.State == GameState.EnterInitials)
        {
            g.Initials!.Type('A');
            g.Initials.Type('V');
            Shot(w, c, "initials");
            g.Initials.Type('A');
            g.Idle(3);
        }
        Assert.Equal(GameState.HighScores, g.State);
        g.Idle(20);
        Shot(w, c, "records");
        w.Close();
    }

    [AvaloniaFact]
    public void A_click_swings_and_the_title_takes_clicks()
    {
        var (w, c, g) = Open();
        c.Click(GameCanvas.MenuRect(1).Center);
        Assert.Equal(9, g.HolesToPlay);
        c.Click(GameCanvas.MenuRect(4).Center);
        Assert.Equal(GameState.HoleIntro, g.State);
        c.Click(new Avalonia.Point(500, 300));
        Assert.Equal(GameState.Address, g.State);
        c.Click(GameCanvas.ClubDownRect.Center);
        Assert.Equal(1, g.ClubIndex);
        c.Click(new Avalonia.Point(500, 300));
        Assert.Equal(GameState.Swing, g.State);
        w.Close();
    }
}
