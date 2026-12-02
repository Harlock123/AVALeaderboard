using AVALeaderboard.Engine;
using AVALeaderboard.Models;

namespace AVALeaderboard.Tests;

public sealed class GameplayTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "golf-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private GameEngine NewRound(int course = 0, int holes = 18, int level = 2, int players = 1, int seed = 7)
    {
        var g = new GameEngine(seed, RecordTable.Load(_dir)) { Silent = true };
        g.SetChoices(course, holes, level, players);
        g.StartRound();
        g.Press();     // past the hole's introduction
        Assert.Equal(GameState.Address, g.State);
        return g;
    }

    /// <summary>A hole with open ground: no trees, no water, for testing the flight itself.</summary>
    private static Hole OpenHole()
    {
        var style = new CourseStyle("TEST", "", 99, 25, 0, 0, 1, 0, 0);
        return new Hole(1, 5, style, 5);
    }

    private static readonly Vec Calm = new(0, 0);

    // ----- the courses ---------------------------------------------------------------------------

    [Fact]
    public void Every_hole_has_a_tee_a_green_with_the_pin_and_its_par_length()
    {
        foreach (var style in Course.Styles)
        {
            var c = new Course(style);
            Assert.Equal(18, c.Holes.Count);
            Assert.Equal(72, c.Holes.Sum(h => h.Par));
            foreach (var h in c.Holes)
            {
                Assert.Equal(Surface.Tee, h.At(h.Tee));
                Assert.Equal(Surface.Green, h.At(h.Pin));
                Assert.InRange(h.Yards, h.Par == 3 ? 130 : h.Par == 4 ? 330 : 470, h.Par == 3 ? 220 : h.Par == 4 ? 460 : 570);
                Assert.All(h.Trees, t => Assert.Equal(Surface.Rough, h.At(t.Pos)));
                Assert.All(h.Ponds, w => Assert.False(w.Contains(h.Pin)));
                // The line from tee to green runs over ground you can play from (not out of bounds).
                for (double s = 10; s < h.Yards; s += 10)
                    Assert.NotEqual(Surface.OutOfBounds, h.At(h.PointAlong(s).P));
            }
        }
    }

    [Fact]
    public void The_courses_differ_as_their_styles_say()
    {
        var woods = new Course(Course.Styles[1]);
        var bay = new Course(Course.Styles[2]);
        var links = new Course(Course.Styles[3]);
        Assert.True(woods.Holes.Sum(h => h.Trees.Count) > links.Holes.Sum(h => h.Trees.Count) * 3);
        Assert.True(bay.Holes.Count(h => h.Ponds.Count > 0) > links.Holes.Count(h => h.Ponds.Count > 0));
        Assert.True(links.Holes.Max(h => h.Wind.Length) > woods.Holes.Max(h => h.Wind.Length));
    }

    // ----- clubs and the flight ------------------------------------------------------------------

    [Fact]
    public void Clubs_go_shorter_down_the_bag_and_lies_cost_distance()
    {
        for (int i = 1; i < Club.All.Count - 1; i++) Assert.True(Club.All[i].Carry < Club.All[i - 1].Carry);
        Assert.True(Club.Putter.IsPutter);
        var five = Club.All[6];
        Assert.True(five.CarryFrom(Surface.Rough) < five.CarryFrom(Surface.Fairway));
        Assert.True(five.CarryFrom(Surface.Bunker) < five.CarryFrom(Surface.Rough));
        var sand = Club.All.First(c => c.Short == "SW");
        Assert.True(sand.CarryFrom(Surface.Bunker) > five.CarryFrom(Surface.Bunker) * 0.8);
    }

    [Fact]
    public void A_full_shot_on_a_still_day_carries_its_clubs_distance()
    {
        var h = OpenHole();
        foreach (var club in Club.All.Take(Club.All.Count - 1))
        {
            var f = Physics.Fly(h, h.Tee, Surface.Tee, new Shot(club, 1, 0, 0), Calm);
            Assert.InRange(f.Carry, club.Carry * 0.97, club.Carry * 1.03);
            Assert.True(Vec.Distance(h.Tee, f.Rest) >= f.Carry);
            Assert.Equal(0, f.Rest.X, 1.5);
        }
    }

    [Fact]
    public void Low_shots_run_on_and_high_ones_check_up()
    {
        var h = OpenHole();
        var driver = Physics.Fly(h, h.Tee, Surface.Tee, new Shot(Club.Driver, 1, 0, 0), Calm);
        var wedge = Physics.Fly(h, h.Tee, Surface.Tee, new Shot(Club.All[11], 1, 0, 0), Calm);
        Assert.True(Vec.Distance(h.Tee, driver.Rest) - driver.Carry > Vec.Distance(h.Tee, wedge.Rest) - wedge.Carry);
    }

    [Fact]
    public void The_wind_carries_the_ball_with_it()
    {
        var h = OpenHole();
        var club = Club.All[6];
        double Carry(Vec wind) => Physics.Fly(h, h.Tee, Surface.Tee, new Shot(club, 1, 0, 0), wind).Carry;
        Assert.True(Carry(new Vec(0, 20)) > Carry(Calm) + 5);
        Assert.True(Carry(new Vec(0, -20)) < Carry(Calm) - 5);
        var cross = Physics.Fly(h, h.Tee, Surface.Tee, new Shot(club, 1, 0, 0), new Vec(20, 0));
        Assert.True(cross.Path[cross.Landed].X > 5);
    }

    [Fact]
    public void An_early_snap_hooks_left_and_a_late_one_slices_right()
    {
        var h = OpenHole();
        var hook = Physics.Fly(h, h.Tee, Surface.Tee, new Shot(Club.Driver, 1, -1, 0), Calm);
        var slice = Physics.Fly(h, h.Tee, Surface.Tee, new Shot(Club.Driver, 1, 1, 0), Calm);
        Assert.True(hook.Path[hook.Landed].X < -10);
        Assert.True(slice.Path[slice.Landed].X > 10);
    }

    [Fact]
    public void Water_and_out_of_bounds_and_trees()
    {
        var bay = new Course(Course.Styles[2]);
        var h = bay.Holes.First(x => x.Ponds.Count > 0);
        var pond = h.Ponds[0];
        var at = pond.Center + new Vec(0, -40);
        var f = Physics.Fly(h, at, Surface.Fairway, new Shot(Club.All.First(c => c.Short == "PW"), 40 / 110.0, 0, (pond.Center - at).Bearing), Calm);
        Assert.Equal(Outcome.Water, f.Outcome);
        Assert.NotEqual(Surface.Water, h.At(f.Drop));

        var off = Physics.Fly(h, h.Tee, Surface.Tee, new Shot(Club.Driver, 1, 0, Angles.Deg(80)), Calm);
        Assert.Equal(Outcome.OutOfBounds, off.Outcome);

        var woods = new Course(Course.Styles[1]);
        var th = woods.Holes.First(x => x.Trees.Count > 0);
        var tree = th.Trees[0];
        var from = tree.Pos + new Vec(0, -30);
        var into = Physics.Fly(th, from, Surface.Rough, new Shot(Club.All[3], 1, 0, (tree.Pos - from).Bearing), Calm);
        Assert.True(into.HitTree);
        // It drops near whichever tree it struck (another may stand in the way), well short of where it was going.
        Assert.True(Vec.Distance(into.Rest, into.Tree!.Pos) < into.Tree.Radius + 6);
        Assert.True(into.Path.Max(p => p.Z) < 15);
    }

    // ----- putting -------------------------------------------------------------------------------

    private static Hole FlatGreen()
    {
        var style = new CourseStyle("TEST", "", 5, 25, 0, 0, 1, 0, 0);
        return new Hole(1, 3, style, 9);
    }

    [Fact]
    public void A_putt_at_the_right_pace_drops_and_a_hard_one_lips_out()
    {
        var h = FlatGreen();
        var from = h.Pin + new Vec(0, -4);
        Assert.Equal(Surface.Green, h.At(from));
        double PowerFor(double yards) => yards / Physics.PuttReach;
        var good = Physics.Fly(h, from, Surface.Green, new Shot(Club.Putter, PowerFor(4.5), 0, 0), Calm);
        Assert.Equal(Outcome.Holed, good.Outcome);
        var hard = Physics.Fly(h, from, Surface.Green, new Shot(Club.Putter, 1, 0, 0), Calm);
        Assert.NotEqual(Outcome.Holed, hard.Outcome);
        var weak = Physics.Fly(h, from, Surface.Green, new Shot(Club.Putter, PowerFor(2.5), 0, 0), Calm);
        Assert.Equal(Outcome.Rest, weak.Outcome);
        Assert.InRange(Vec.Distance(weak.Rest, from), 2.2, 2.8);
    }

    [Fact]
    public void A_sloping_green_breaks_the_putt()
    {
        var c = new Course(Course.Styles[3]);
        var h = c.Holes.OrderByDescending(x => x.Slope.Length).First();
        var dir = h.Slope.Normalized;
        var from = h.Pin - dir.Right * 4;
        var f = Physics.Fly(h, from, Surface.Green, new Shot(Club.Putter, 4.5 / Physics.PuttReach, 0, (h.Pin - from).Bearing), Calm);
        var drift = (f.Rest - from).Dot(dir);
        Assert.True(drift > 0.05, $"drift {drift}");
    }

    // ----- the swing meter -----------------------------------------------------------------------

    [Fact]
    public void Three_presses_set_the_power_and_the_snap()
    {
        var g = NewRound(level: 2);
        g.Press();
        Assert.Equal(GameState.Swing, g.State);
        Assert.Equal(MeterPhase.Back, g.Meter);
        g.Idle((int)(0.5 * g.Level.BackSeconds * 60));
        g.Press();
        Assert.InRange(g.Power, 0.47, 0.53);
        Assert.Equal(MeterPhase.Down, g.Meter);
        // Press a little early: above the snap line, a hook.
        while (g.MeterValue > g.Level.SnapWindow * 0.5) g.Step();
        g.Press();
        Assert.Equal(GameState.Flight, g.State);
        Assert.True(g.Snap < -0.2);
        Assert.Equal(1, g.Current.Strokes);
    }

    [Fact]
    public void A_novice_swings_on_the_second_press_and_never_hooks()
    {
        var g = NewRound(level: 0);
        Assert.Equal(0, g.Wind.Length);
        g.Press();
        g.Idle(40);
        g.Press();
        Assert.Equal(GameState.Flight, g.State);
        Assert.Equal(0, g.Snap);
    }

    [Fact]
    public void Leaving_the_meter_alone_swings_at_full_power_and_slices()
    {
        var g = NewRound(level: 1);
        g.Press();
        g.Idle(60 * 4);
        Assert.Equal(1, g.Power);
        Assert.True(g.Snap > 1);
    }

    [Fact]
    public void Aim_and_club_change_only_at_address()
    {
        var g = NewRound();
        double aim = g.Aim;
        g.AimBy(0.1);
        Assert.Equal(aim + 0.1, g.Aim, 6);
        g.ChangeClub(1);
        Assert.Equal(1, g.ClubIndex);
        g.Press();
        g.AimBy(0.2);
        g.ChangeClub(1);
        Assert.Equal(aim + 0.1, g.Aim, 6);
        Assert.Equal(1, g.ClubIndex);
    }

    [Fact]
    public void The_suggested_club_fits_the_distance()
    {
        var g = NewRound();
        Assert.Equal(0, g.ClubIndex);                         // a driver off the first tee
        var h = g.Hole;
        g.PlaceBall(h.Pin + new Vec(0, -5));
        Assert.True(g.Club.IsPutter);
        var fairway = Enumerable.Range(0, 400).Select(s => h.PointAlong(h.Yards - s).P).First(p => h.At(p) == Surface.Fairway && Vec.Distance(p, h.Pin) is > 110 and < 140);
        g.PlaceBall(fairway);
        Assert.InRange(g.Club.CarryFrom(Surface.Fairway), Vec.Distance(fairway, h.Pin) * 0.93, Vec.Distance(fairway, h.Pin) * 1.3);
    }

    // ----- strokes, penalties, turns -------------------------------------------------------------

    [Fact]
    public void Water_costs_a_stroke_and_a_drop()
    {
        var g = NewRound(course: 2);
        int hole = g.Course.Holes.ToList().FindIndex(x => x.Ponds.Count > 0);
        g.GoToHole(hole);
        var pond = g.Hole.Ponds[0];
        var at = pond.Center + new Vec(0, -35);
        if (g.Hole.At(at) is Surface.Water or Surface.OutOfBounds) at = pond.Center + new Vec(0, 35);
        g.PlaceBall(at);
        g.Aim = (pond.Center - at).Bearing;
        g.SetClub(Club.All.Count - 3);
        g.Hit(35 / Club.All[^3].CarryFrom(g.Current.Lie));
        g.RunShot();
        Assert.Equal(Outcome.Water, g.Flight!.Outcome);
        Assert.Equal(2, g.Current.Strokes);
        Assert.NotEqual(Surface.Water, g.Hole.At(g.Current.Ball));
    }

    [Fact]
    public void Out_of_bounds_is_stroke_and_distance()
    {
        var g = NewRound();
        g.Aim = Angles.Deg(85);
        g.Hit(1);
        g.RunShot();
        Assert.Equal(Outcome.OutOfBounds, g.Flight!.Outcome);
        Assert.Equal(2, g.Current.Strokes);
        Assert.Equal(g.Hole.Tee, g.Current.Ball);
    }

    [Fact]
    public void The_player_furthest_from_the_hole_plays_next_and_the_best_score_has_the_honour()
    {
        var g = NewRound(players: 2);
        Assert.Equal(0, g.Turn);
        g.Aim = (g.Hole.Pin - g.Current.Ball).Bearing;
        g.Hit(1);
        g.RunShot();
        g.Press();
        Assert.Equal(1, g.Turn);                  // the second player is still on the tee
        g.Hit(0.3);
        g.RunShot();
        g.Press();
        Assert.Equal(1, g.Turn);                  // and is now further back
        // Hole out both: the first in fewer strokes, so he has the honour next.
        foreach (var p in g.Players) p.Ball = g.Hole.Pin + new Vec(0, -2);
        g.Players[0].Strokes = 2;
        g.Players[1].Strokes = 5;
        for (int i = 0; i < 6 && g.State != GameState.Leaderboard; i++)
        {
            if (g.State == GameState.Result) { g.Press(); continue; }
            g.PlaceBall(g.Current.Ball);
            g.Aim = (g.Hole.Pin - g.Current.Ball).Bearing;
            g.Hit(2.4 / Physics.PuttReach);
            g.RunShot();
        }
        Assert.Equal(GameState.Leaderboard, g.State);
        Assert.Equal(3, g.Players[0].Card[0]);
        Assert.Equal(6, g.Players[1].Card[0]);
        g.Press();
        g.Press();
        Assert.Equal(1, g.HoleIndex);
        Assert.Equal(0, g.Turn);
    }

    [Fact]
    public void Holing_out_scores_against_par()
    {
        var g = NewRound();
        var h = g.Hole;
        g.Current.Strokes = 2;     // a birdie putt on a par 4
        g.PlaceBall(h.Pin + new Vec(0, -2));
        g.Aim = (h.Pin - g.Current.Ball).Bearing;
        g.Hit(2.4 / Physics.PuttReach);
        g.RunShot();
        Assert.Equal(Outcome.Holed, g.Flight!.Outcome);
        Assert.Equal("BIRDIE!", g.Message);
        Assert.Equal(3, g.Current.Card[0]);
        Assert.Equal(-1, g.ToPar(g.Current));
    }

    [Fact]
    public void A_player_picks_up_after_ten()
    {
        var g = NewRound();
        g.Current.Strokes = GameEngine.MaxStrokes - 1;
        g.Hit(0.2);
        g.RunShot();
        Assert.True(g.Current.Holed);
        Assert.Equal(GameEngine.MaxStrokes, g.Current.Card[0]);
    }

    [Fact]
    public void A_nine_hole_round_ends_after_the_ninth_with_the_card_and_a_record()
    {
        var g = NewRound(holes: 9);
        var pilot = new AttractPilot(1);
        for (int i = 0; i < 60 * 60 * 60 && g.State is not (GameState.RoundOver or GameState.EnterInitials or GameState.HighScores); i++)
        {
            pilot.Act(g, Field.Step);
            g.Step();
        }
        Assert.Equal(GameState.RoundOver, g.State);
        Assert.Equal(8, g.HoleIndex);
        Assert.All(g.Players[0].Card.Take(9), s => Assert.InRange(s, 1, GameEngine.MaxStrokes));
        Assert.All(g.Players[0].Card.Skip(9), s => Assert.Equal(0, s));
        g.Press();
        Assert.Equal(GameState.EnterInitials, g.State);     // the computer's round beats the made-up records
        g.Initials!.Type('A');
        g.Initials.Type('C');
        g.Initials.Type('E');
        g.Step();
        Assert.Equal(GameState.HighScores, g.State);
        Assert.Equal("ACE", g.Records.Entries[g.NewEntryIndex].Initials);
        Assert.Equal(9, g.Records.Entries[g.NewEntryIndex].Holes);
    }

    // ----- whole rounds --------------------------------------------------------------------------

    [Fact]
    public void The_computer_golfer_plays_every_course_in_par_or_near_it()
    {
        for (int c = 0; c < Course.Styles.Count; c++)
        {
            var g = NewRound(course: c, level: 2);
            var pilot = new AttractPilot(1);
            for (int i = 0; i < 60 * 60 * 120 && g.State != GameState.RoundOver; i++)
            {
                pilot.Act(g, Field.Step);
                g.Step();
            }
            Assert.Equal(GameState.RoundOver, g.State);
            Assert.True(g.ToPar(g.Players[0]) <= 3, $"{g.Course.Name}: {g.ToPar(g.Players[0])}");
        }
    }

    [Fact]
    public void The_same_seed_plays_the_same_round()
    {
        int Play()
        {
            var g = NewRound(course: 3, holes: 9, seed: 42);
            var pilot = new AttractPilot(5) { Spread = 1 };
            for (int i = 0; i < 60 * 600 && g.State != GameState.RoundOver; i++)
            {
                pilot.Act(g, Field.Step);
                g.Step();
            }
            return g.Players[0].Card.Sum() * 1000 + (int)g.Current.Ball.X;
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void The_demonstration_starts_by_itself_and_ends_with_the_records()
    {
        var g = new GameEngine(5, RecordTable.Load(_dir)) { Silent = true };
        g.Idle((int)(GameEngine.TitleIdleSeconds * 60) + 2);
        Assert.True(g.Demo);
        for (int i = 0; i < 60 * 30 && g.Players[0].Strokes == 0; i++) g.Step();
        Assert.True(g.Players[0].Strokes > 0);
        for (int i = 0; i < 60 * (GameEngine.AttractSeconds + 60) && g.State != GameState.HighScores; i++) g.Step();
        Assert.Equal(GameState.HighScores, g.State);
        g.Idle((int)(GameEngine.HighScoreSeconds * 60) + 2);
        Assert.Equal(GameState.Title, g.State);
    }

    [Fact]
    public void The_title_sets_up_the_round()
    {
        var g = new GameEngine(5, RecordTable.Load(_dir)) { Silent = true };
        g.MenuChange(1);                       // course
        Assert.Equal(1, g.CourseIndex);
        g.MenuMove(1); g.MenuChange(1);        // holes
        Assert.Equal(9, g.HolesToPlay);
        g.MenuMove(1); g.MenuChange(-1);       // level
        Assert.Equal(0, g.LevelIndex);
        g.MenuMove(1); g.MenuChange(1); g.MenuChange(1);   // players
        Assert.Equal(3, g.PlayerCount);
        g.PressStart();
        Assert.Equal(GameState.HoleIntro, g.State);
        Assert.Equal(3, g.Players.Count);
        Assert.Equal(Course.Styles[1].Name, g.Course.Name);
    }

    [Fact]
    public void Pause_stops_the_meter()
    {
        var g = NewRound();
        g.Press();
        g.Idle(20);
        double v = g.MeterValue;
        g.Pause();
        g.Idle(60);
        Assert.Equal(v, g.MeterValue);
        g.Resume();
        g.Idle(5);
        Assert.True(g.MeterValue > v);
    }

    // ----- records, initials, sounds -------------------------------------------------------------

    [Fact]
    public void The_best_rounds_are_the_lowest_and_are_kept()
    {
        var t = RecordTable.Load(_dir);
        Assert.Equal(RecordTable.Size, t.Entries.Count);
        Assert.True(t.Entries.Zip(t.Entries.Skip(1)).All(p => p.First.ToPar <= p.Second.ToPar));
        Assert.False(t.Qualifies(t.Entries[^1].ToPar));
        Assert.Equal(0, t.Insert("LOW", t.Best - 1, 2, 18));
        t.Save();
        var again = RecordTable.Load(_dir);
        Assert.Equal("LOW", again.Entries[0].Initials);
        Assert.Equal(2, again.Entries[0].Course);
    }

    [Fact]
    public void Initials_can_be_typed_or_dialled()
    {
        var e = new InitialsEntry("AAA");
        e.Type('g');
        e.Cycle(1);
        e.Advance();
        e.Type('F');
        Assert.True(e.IsDone);
        Assert.Equal("GBF", e.Initials);
    }

    [Fact]
    public void Every_sound_has_a_file()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Sounds");
        foreach (var s in Enum.GetValues<Sfx>())
            Assert.True(File.Exists(Path.Combine(folder, $"{s}.wav")), $"missing Sounds/{s}.wav");
    }
}
