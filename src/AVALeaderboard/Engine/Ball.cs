using AVALeaderboard.Models;

namespace AVALeaderboard.Engine;

/// <summary>A club: how far it carries at full power from a good lie, and how steeply it launches.</summary>
public sealed record Club(string Name, string Short, double Carry, double Launch)
{
    public bool IsPutter => Carry == 0;

    public static readonly IReadOnlyList<Club> All =
    [
        new("DRIVER", "1W", 240, 11),
        new("3 WOOD", "3W", 220, 13),
        new("5 WOOD", "5W", 205, 15),
        new("2 IRON", "2I", 195, 16),
        new("3 IRON", "3I", 185, 18),
        new("4 IRON", "4I", 175, 20),
        new("5 IRON", "5I", 165, 23),
        new("6 IRON", "6I", 155, 26),
        new("7 IRON", "7I", 145, 30),
        new("8 IRON", "8I", 135, 34),
        new("9 IRON", "9I", 125, 38),
        new("PITCHING WEDGE", "PW", 110, 43),
        new("SAND WEDGE", "SW", 85, 50),
        new("PUTTER", "PT", 0, 0),
    ];

    public static Club Putter => All[^1];
    public static Club Driver => All[0];

    /// <summary>The carry from a lie: the rough grabs the club, sand smothers all but the sand wedge.</summary>
    public double CarryFrom(Surface lie) => lie switch
    {
        Surface.Tee => Carry,
        Surface.Fairway or Surface.Fringe or Surface.Green => this == Driver ? Carry * 0.9 : Carry,
        Surface.Rough => Carry * (this == Driver ? 0.72 : 0.85),
        Surface.Bunker => Carry * (Short == "SW" ? 0.9 : 0.5),
        _ => Carry,
    };
}

/// <summary>A swing: the club, how hard (0 to 1), the snap (0 is straight, below hooks left, above slices right) and the aim.</summary>
public readonly record struct Shot(Club Club, double Power, double Snap, double Aim);

public enum Outcome { Rest, Holed, Water, OutOfBounds }

/// <summary>Where a ball went: its path through the air and along the ground, where it stopped, and what happened.</summary>
public sealed class Flight
{
    public List<Vec3> Path { get; } = [];
    /// <summary>The step at which the ball first came down.</summary>
    public int Landed { get; set; }
    public Vec Rest { get; set; }
    public Outcome Outcome { get; set; }
    public bool HitTree => Tree is not null;
    /// <summary>The tree the ball struck, if any.</summary>
    public Tree? Tree { get; set; }
    public Surface Lie { get; set; }
    public double Carry { get; set; }
    /// <summary>Where to drop after the water: the last dry ground the ball passed over, on the way it came.</summary>
    public Vec Drop { get; set; }
}

/// <summary>
/// The ball's physics, in fixed steps: a launch at the club's angle, gravity, the wind, a hook or slice curling the
/// flight, trees, then a bounce and a roll that slows on each surface and runs downhill on the greens.
/// </summary>
public static class Physics
{
    public const double Dt = 1.0 / 60;
    /// <summary>The wind's push on a ball in the air, yards per second² for each mile an hour.</summary>
    public const double WindPush = 0.11;
    /// <summary>How hard a snap of 1 curls the flight, yards per second², and how far it starts it off line, radians.</summary>
    public const double Curl = 2.3;
    public const double Push = 0.042;
    /// <summary>A putt at full power rolls this far on a flat green.</summary>
    public const double PuttReach = 32;
    public const double CupRadius = 0.09;
    /// <summary>Faster than this, a ball over the cup lips out.</summary>
    public const double CupSpeed = 2.6;

    public static double Decel(Surface s) => s switch
    {
        Surface.Green => 2.0,
        Surface.Fringe => 4.5,
        Surface.Fairway or Surface.Tee => 6.5,
        Surface.Rough => 18,
        _ => 60,
    };

    /// <summary>How much of its speed a ball keeps when it comes down on a surface.</summary>
    private static double Keep(Surface s) => s switch
    {
        Surface.Fairway or Surface.Tee => 0.34,
        Surface.Green => 0.2,
        Surface.Fringe => 0.24,
        Surface.Rough => 0.1,
        _ => 0,
    };

    /// <summary>The whole shot, start to rest, in the given wind (miles an hour, the way it blows).</summary>
    public static Flight Fly(Hole hole, Vec from, Surface lie, Shot shot, Vec windMph)
    {
        var f = new Flight();
        if (shot.Club.IsPutter)
        {
            double v = Math.Sqrt(2 * Decel(Surface.Green) * PuttReach * Math.Clamp(shot.Power, 0, 1));
            f.Path.Add(Vec3.On(from));
            Roll(hole, f, from, Vec.FromBearing(shot.Aim) * v, putt: true);
            return f;
        }

        double carry = shot.Club.CarryFrom(lie) * Math.Clamp(shot.Power, 0, 1.05);
        double theta = Angles.Deg(shot.Club.Launch);
        double speed = Math.Sqrt(Math.Max(0.01, carry * Field.Gravity / Math.Sin(2 * theta)));
        double aim = shot.Aim + shot.Snap * Push;
        var dir = Vec.FromBearing(aim);
        var vel = new Vec3(dir.X * speed * Math.Cos(theta), dir.Y * speed * Math.Cos(theta), speed * Math.Sin(theta));
        var pos = Vec3.On(from);
        var right = Vec.FromBearing(shot.Aim).Right;
        var wind = windMph * WindPush;
        var curl = right * (shot.Snap * Curl * Math.Sqrt(Math.Clamp(shot.Power, 0.2, 1)));
        Vec lastDry = from;
        f.Path.Add(pos);
        for (int i = 0; i < 60 * 20; i++)
        {
            var a = new Vec3(wind.X + curl.X, wind.Y + curl.Y, -Field.Gravity);
            vel += a * Dt;
            pos += vel * Dt;
            // A tree's crown stops the ball dead; it drops at the foot.
            foreach (var t in hole.Trees)
                if (f.Tree is null && pos.Z < t.Height && Vec.Distance(pos.Ground, t.Pos) < t.Radius * (pos.Z < 2.5 ? 0.35 : 1))
                {
                    f.Tree = t;
                    vel = new Vec3(-vel.X * 0.08, -vel.Y * 0.08, Math.Min(vel.Z, 0) * 0.3);
                    pos = new Vec3(pos.X - (pos.X - t.Pos.X) * 0.1, pos.Y - (pos.Y - t.Pos.Y) * 0.1, pos.Z);
                    curl = new Vec(0, 0);
                    break;
                }
            var under = hole.At(pos.Ground);
            if (under is not (Surface.Water or Surface.OutOfBounds)) lastDry = pos.Ground;
            if (pos.Z <= 0)
            {
                pos = new Vec3(pos.X, pos.Y, 0);
                f.Path.Add(pos);
                f.Landed = f.Path.Count - 1;
                f.Carry = Vec.Distance(from, pos.Ground);
                var land = hole.At(pos.Ground);
                if (land == Surface.Water) return Wet(f, pos.Ground, lastDry, from);
                if (land == Surface.OutOfBounds) return Out(f, pos.Ground);
                var h = new Vec(vel.X, vel.Y) * Keep(land);
                // A steep, high shot checks up; a low one runs on.
                h *= Math.Clamp(1.25 - shot.Club.Launch / 60, 0.3, 1.1);
                Roll(hole, f, pos.Ground, h, putt: false);
                return f;
            }
            f.Path.Add(pos);
        }
        f.Rest = pos.Ground;
        f.Lie = hole.At(f.Rest);
        return f;
    }

    /// <summary>Rolling along the ground: slowing on each surface, falling with a green's slope, and the cup.</summary>
    private static void Roll(Hole hole, Flight f, Vec start, Vec vel, bool putt)
    {
        var pos = start;
        Vec lastDry = start;
        for (int i = 0; i < 60 * 30; i++)
        {
            var s = hole.At(pos);
            if (s == Surface.Water) { Wet(f, pos, lastDry, start); return; }
            if (s == Surface.OutOfBounds) { Out(f, pos); return; }
            lastDry = pos;
            double v = vel.Length;
            // The cup: slow enough over it and the ball drops.
            if (Vec.Distance(pos, hole.Pin) < CupRadius + 0.02 && v < CupSpeed)
            {
                f.Path.Add(Vec3.On(hole.Pin));
                f.Path.Add(Vec3.On(hole.Pin, -0.1));
                f.Rest = hole.Pin;
                f.Outcome = Outcome.Holed;
                f.Lie = Surface.Green;
                return;
            }
            var slope = s is Surface.Green or Surface.Fringe ? hole.Slope : new Vec(0, 0);
            if (v < 0.06 && slope.Length < 0.05 || v < 0.03 && slope.Length < Decel(s) * 0.3)
                break;
            double dv = Decel(s) * Dt;
            vel = v <= dv ? new Vec(0, 0) : vel * ((v - dv) / v);
            vel += slope * Dt;
            pos += vel * Dt;
            if (i % 2 == 0 || putt) f.Path.Add(Vec3.On(pos));
        }
        f.Path.Add(Vec3.On(pos));
        f.Rest = pos;
        f.Lie = hole.At(pos);
        f.Outcome = Outcome.Rest;
    }

    private static Flight Wet(Flight f, Vec at, Vec lastDry, Vec from)
    {
        f.Path.Add(Vec3.On(at));
        f.Outcome = Outcome.Water;
        f.Rest = at;
        f.Lie = Surface.Water;
        f.Drop = lastDry == from ? from : lastDry;
        return f;
    }

    private static Flight Out(Flight f, Vec at)
    {
        f.Path.Add(Vec3.On(at));
        f.Outcome = Outcome.OutOfBounds;
        f.Rest = at;
        f.Lie = Surface.OutOfBounds;
        return f;
    }
}
