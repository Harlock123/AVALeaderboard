using AVALeaderboard.Models;

namespace AVALeaderboard.Engine;

/// <summary>
/// The computer golfer, for the demonstration and the tests' rounds. Before each shot it plans with the game's own
/// physics: a target (the pin, or a lay-up along the fairway short of trouble), the club that reaches it, and an aim
/// and power refined until the simulated ball finishes there, in that hole's wind. Then it swings through the meter like
/// anyone else, pressing as the marker reaches its marks.
/// </summary>
public sealed class AttractPilot(int seed)
{
    private readonly Random _rng = new(seed);
    private (double Aim, int Club, double Power, double Snap)? _plan;
    private double _wait;

    /// <summary>How much its power and snap wander (0: exact).</summary>
    public double Spread { get; init; }

    public void Act(GameEngine g, double dt)
    {
        _wait -= dt;
        switch (g.State)
        {
            case GameState.Address:
                if (_plan is null)
                {
                    var p = Plan(g);
                    double jitter = Spread * (_rng.NextDouble() - 0.5);
                    _plan = (p.Aim, p.Club, Math.Clamp(p.Power + jitter * (Club.All[p.Club].IsPutter ? 0.04 : 0.06), 0.02, 1), Spread * (_rng.NextDouble() - 0.5) * 0.7);
                    _wait = Spread > 0 ? 0.8 : 0;
                }
                if (_wait > 0) return;
                g.Aim = _plan.Value.Aim;
                g.SetClub(_plan.Value.Club);
                g.Press();
                break;
            case GameState.Swing when _plan is { } plan:
                if (g.Meter == MeterPhase.Back && g.MeterValue + 1.0 / 60 / g.Level.BackSeconds > plan.Power) g.Press();
                else if (g.Meter == MeterPhase.Down && g.MeterValue - 1.0 / 60 / GameEngine.DownSeconds < -plan.Snap * g.Level.SnapWindow) g.Press();
                break;
            case GameState.Flight:
                _plan = null;
                break;
            case GameState.HoleIntro or GameState.Result or GameState.Leaderboard:
                if (g.StateTime > (Spread > 0 ? 1.5 : 0)) g.Press();
                break;
        }
    }

    /// <summary>The shot to play now: aim, club, power.</summary>
    public static (double Aim, int Club, double Power) Plan(GameEngine g)
    {
        var hole = g.Hole;
        var me = g.Current;
        var ball = me.Ball;
        double toPin = Vec.Distance(ball, hole.Pin);
        if (me.Lie is Surface.Green or Surface.Fringe && toPin < 30 || me.Lie == Surface.Green)
            return Putt(g, ball, me.Lie);

        // The target: the pin if a club reaches it, otherwise a point along the line as far as the longest club goes.
        int longest = me.Lie == Surface.Tee ? 0 : 1;
        double reach = Club.All[longest].CarryFrom(me.Lie) * 1.08;
        var (along, _) = hole.Measure(ball);
        var candidates = new List<Vec>();
        if (toPin <= reach) candidates.Add(hole.Pin);
        for (double s = Math.Min(along + reach, hole.Yards - 30); s > along + 30; s -= 15)
            candidates.Add(hole.PointAlong(s).P);
        if (candidates.Count == 0) candidates.Add(hole.Pin);

        (double Aim, int Club, double Power)? best = null;
        double bestScore = double.MaxValue;
        foreach (var target in candidates)
        {
            if (hole.At(target) is Surface.Water or Surface.Bunker or Surface.OutOfBounds) continue;
            double d = Vec.Distance(ball, target);
            for (int c = longest; c < Club.All.Count - 1; c++)
            {
                double carry = Club.All[c].CarryFrom(me.Lie);
                if (carry < d * 0.8 && c != longest) continue;
                if (carry > d * 1.35 && c < Club.All.Count - 2) continue;
                var (aim, power, rest, outcome) = Refine(g, ball, me.Lie, c, target);
                double score = Vec.Distance(rest, hole.Pin) + (outcome is Outcome.Water or Outcome.OutOfBounds ? 400 : 0)
                    + (hole.At(rest) switch { Surface.Bunker => 25, Surface.Rough => 12, Surface.Water => 400, _ => 0 })
                    + Vec.Distance(rest, target) * 0.5;
                if (outcome == Outcome.Holed) score = -1;
                if (score < bestScore) { bestScore = score; best = (aim, c, power); }
            }
            if (best is not null && bestScore < 40 && target == hole.Pin) break;
        }
        return best ?? ((hole.Pin - ball).Bearing, longest, 1);
    }

    /// <summary>Aim and power for a club, adjusted a few times until the simulated ball comes to rest by the target.</summary>
    private static (double Aim, double Power, Vec End, Outcome Outcome) Refine(GameEngine g, Vec ball, Surface lie, int club, Vec target)
    {
        var hole = g.Hole;
        double aim = (target - ball).Bearing;
        double d = Vec.Distance(ball, target);
        double power = Math.Clamp(d / Club.All[club].CarryFrom(lie), 0.1, 1);
        Flight f = Physics.Fly(hole, ball, lie, new Shot(Club.All[club], power, 0, aim), g.Wind);
        for (int k = 0; k < 6; k++)
        {
            var err = f.Rest - target;
            var dir = Vec.FromBearing(aim);
            double longErr = err.Dot(dir), sideErr = err.Dot(dir.Right);
            aim -= Math.Atan2(sideErr, Math.Max(10, d));
            power = Math.Clamp(power - longErr / Club.All[club].CarryFrom(lie) * 0.9, 0.05, 1);
            f = Physics.Fly(hole, ball, lie, new Shot(Club.All[club], power, 0, aim), g.Wind);
        }
        return (aim, power, f.Rest, f.Outcome);
    }

    /// <summary>A putt: the line and the pace that drop it, found by trying lines either side and the pace for each.</summary>
    private static (double Aim, int Club, double Power) Putt(GameEngine g, Vec ball, Surface lie)
    {
        var hole = g.Hole;
        int putter = Club.All.Count - 1;
        double straight = (hole.Pin - ball).Bearing;
        double d = Vec.Distance(ball, hole.Pin);
        (double Aim, double Power) best = (straight, Math.Clamp((d + 0.5) / Physics.PuttReach, 0.01, 1));
        double bestD = double.MaxValue;
        for (double off = -0.3; off <= 0.3001; off += 0.01)
        {
            double aim = straight + off;
            // Pace: a little past the hole, so it has the legs to drop.
            double lo = 0.005, hi = 1;
            for (int k = 0; k < 14; k++)
            {
                double mid = (lo + hi) / 2;
                var f = Physics.Fly(hole, ball, lie, new Shot(Club.Putter, mid, 0, aim), new Vec(0, 0));
                if (f.Outcome == Outcome.Holed) { return (aim, putter, mid); }
                double along = (f.Rest - ball).Dot(Vec.FromBearing(aim));
                double dist = Vec.Distance(f.Rest, hole.Pin);
                if (dist < bestD) { bestD = dist; best = (aim, mid); }
                if (along < d + 0.4) lo = mid; else hi = mid;
            }
        }
        return (best.Aim, putter, best.Power);
    }
}
