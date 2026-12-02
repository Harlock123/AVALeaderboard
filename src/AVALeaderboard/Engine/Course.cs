using AVALeaderboard.Models;

namespace AVALeaderboard.Engine;

/// <summary>What the ball lies on. Out of bounds is everything beyond the rough.</summary>
public enum Surface { OutOfBounds, Rough, Fairway, Tee, Fringe, Green, Bunker, Water }

/// <summary>A tree: a trunk on the ground and a crown that stops a ball flying lower than its top.</summary>
public sealed record Tree(Vec Pos, double Radius, double Height);

/// <summary>An ellipse on the ground: a green, a bunker, a pond.</summary>
public sealed record Patch(Vec Center, double Rx, double Ry, double Angle)
{
    public bool Contains(Vec p, double grow = 0)
    {
        var d = p - Center;
        double c = Math.Cos(Angle), s = Math.Sin(Angle);
        double u = d.X * c + d.Y * s, v = -d.X * s + d.Y * c;
        double a = Rx + grow, b = Ry + grow;
        return u * u / (a * a) + v * v / (b * b) <= 1;
    }
}

/// <summary>How a course is laid out: fairway widths, how wooded, how wet, how windy, how sloping its greens.</summary>
public sealed record CourseStyle(string Name, string Blurb, int Seed, double Fairway, double Trees, double Water, int Bunkers, double MaxWind, double MaxSlope);

/// <summary>
/// One hole: the tee, a centre line bending toward the green, and everything laid out round it. The ground is kept as
/// a grid of one-yard tiles, so finding what lies anywhere is a quick lookup.
/// </summary>
public sealed class Hole
{
    public const double Corridor = 48;

    public int Number { get; }
    public int Par { get; }
    public Vec Tee => new(0, 0);
    public Vec Pin { get; private set; }
    public Patch Green { get; private set; } = new(new Vec(0, 0), 1, 1, 0);
    public IReadOnlyList<Vec> Line { get; }
    public List<Patch> Bunkers { get; } = [];
    public List<Patch> Ponds { get; } = [];
    public List<Tree> Trees { get; } = [];
    /// <summary>Which way the green falls, and how steeply (as a pull on a rolling ball, yards per second²).</summary>
    public Vec Slope { get; private set; }
    /// <summary>The wind for this hole: the direction it blows toward, in miles an hour.</summary>
    public Vec Wind { get; private set; }
    public int Yards { get; }

    private readonly double _fairwayHalf, _fairwayStart, _fairwayEnd;
    private readonly double _wobble;
    private readonly Surface[,] _grid;
    public double MinX { get; }
    public double MinY { get; }
    public int GridWidth { get; }
    public int GridHeight { get; }

    public Hole(int number, int par, CourseStyle style, int seed)
    {
        var rng = new Random(seed);
        Number = number;
        Par = par;
        double length = par switch
        {
            3 => 135 + rng.Next(80),
            4 => 340 + rng.Next(110),
            _ => 480 + rng.Next(85),
        };
        // The centre line: straight for a short hole, one bend for a four, two for a five.
        var line = new List<Vec> { new(0, 0) };
        int bends = par == 3 ? 0 : par == 4 ? 1 : 2;
        double x = 0;
        for (int i = 1; i <= bends; i++)
        {
            x += (rng.NextDouble() * 2 - 1) * (par == 4 ? 45 : 38);
            line.Add(new Vec(x, length * i / (bends + 1.0) + (rng.NextDouble() - 0.5) * 30));
        }
        x += (rng.NextDouble() * 2 - 1) * 25;
        line.Add(new Vec(x * 0.6, length));
        // Stretch so the line's length matches the hole's.
        double drawn = 0;
        for (int i = 1; i < line.Count; i++) drawn += Vec.Distance(line[i - 1], line[i]);
        line = line.Select(p => p * (length / drawn)).ToList();
        Line = line;
        Yards = (int)Math.Round(length);
        _fairwayHalf = style.Fairway * (0.85 + rng.NextDouble() * 0.3);
        _fairwayStart = par == 3 ? length + 99 : 70 + rng.Next(30);
        _fairwayEnd = length - 26;
        _wobble = rng.NextDouble() * 10;

        var gc = line[^1];
        double incoming = (line[^1] - line[^2]).Bearing;
        Green = new Patch(gc, 11 + rng.NextDouble() * 5, 13 + rng.NextDouble() * 5, -incoming + (rng.NextDouble() - 0.5) * 0.8);
        Pin = gc + new Vec((rng.NextDouble() - 0.5) * Green.Rx, (rng.NextDouble() - 0.5) * Green.Ry);
        double slopeAt = rng.NextDouble() * Math.PI * 2;
        Slope = Vec.FromBearing(slopeAt) * (style.MaxSlope * (0.3 + rng.NextDouble() * 0.7));
        double windAt = rng.NextDouble() * Math.PI * 2;
        Wind = Vec.FromBearing(windAt) * Math.Round(style.MaxWind * rng.NextDouble());

        // Greenside bunkers, and a fairway bunker or two where the drives come down.
        int greenside = 1 + rng.Next(Math.Max(1, style.Bunkers));
        for (int i = 0; i < greenside; i++)
        {
            double a = incoming + Math.PI + (rng.NextDouble() - 0.5) * 3.4;
            var dir = Vec.FromBearing(a);
            double r = Math.Max(Green.Rx, Green.Ry) + 5;
            Bunkers.Add(new Patch(gc + dir * r, 4 + rng.NextDouble() * 4, 3 + rng.NextDouble() * 2.5, rng.NextDouble() * Math.PI));
        }
        if (par > 3)
            for (int i = 0; i < Math.Min(2, style.Bunkers / 2 + rng.Next(2)); i++)
            {
                double s = 225 + rng.Next(40);
                var (p, side) = PointAlong(s);
                double off = (rng.Next(2) == 0 ? -1 : 1) * (_fairwayHalf + rng.NextDouble() * 4);
                Bunkers.Add(new Patch(p + side * off, 5 + rng.NextDouble() * 5, 3.5 + rng.NextDouble() * 2, rng.NextDouble() * Math.PI));
            }

        // Water: across the hole, in front of a short hole's green, or along one side.
        if (rng.NextDouble() < style.Water)
        {
            int kind = par == 3 ? 1 : rng.Next(3);
            if (kind == 0)
            {
                double s = 110 + rng.Next(50);
                var (p, side) = PointAlong(s);
                Ponds.Add(new Patch(p, _fairwayHalf + 22, 9 + rng.NextDouble() * 6, -(PointAlong(s + 1).P - p).Bearing));
            }
            else if (kind == 1)
            {
                var front = gc - Vec.FromBearing(incoming) * (Math.Max(Green.Rx, Green.Ry) + 14);
                Ponds.Add(new Patch(front, Green.Rx + 14, 8 + rng.NextDouble() * 5, -incoming));
            }
            else
            {
                double s = length * (0.45 + rng.NextDouble() * 0.25);
                var (p, side) = PointAlong(s);
                double off = (rng.Next(2) == 0 ? -1 : 1) * (_fairwayHalf + 12 + rng.NextDouble() * 8);
                Ponds.Add(new Patch(p + side * off, 12 + rng.NextDouble() * 6, 24 + rng.NextDouble() * 20, -(PointAlong(s + 1).P - p).Bearing));
            }
            // Never over the tee or the green.
            Ponds.RemoveAll(w => w.Contains(Tee, 8) || w.Contains(Pin, 4) || w.Contains(gc, 2));
        }

        // The ground, a yard at a time.
        MinX = line.Min(p => p.X) - Corridor - 20;
        MinY = -25;
        GridWidth = (int)Math.Ceiling(line.Max(p => p.X) + Corridor + 20 - MinX);
        GridHeight = (int)Math.Ceiling(length + 50 - MinY);
        _grid = new Surface[GridWidth, GridHeight];
        for (int gy = 0; gy < GridHeight; gy++)
            for (int gx = 0; gx < GridWidth; gx++)
                _grid[gx, gy] = Classify(new Vec(MinX + gx + 0.5, MinY + gy + 0.5));

        // Trees along the edges of the rough, thicker on wooded courses, and never on anything but rough.
        int perSide = (int)(length / 100 * style.Trees);
        for (int i = 0; i < perSide * 2 + rng.Next(3); i++)
        {
            double s = rng.NextDouble() * (length + 30);
            var (p, side) = PointAlong(s);
            double off = (i % 2 == 0 ? 1 : -1) * (_fairwayHalf + 6 + rng.NextDouble() * (Corridor - _fairwayHalf - 6));
            var at = p + side * off;
            if (At(at) != Surface.Rough || Trees.Any(t => Vec.Distance(t.Pos, at) < 6)) continue;
            if (Vec.Distance(at, Tee) < 20) continue;
            Trees.Add(new Tree(at, 2.5 + rng.NextDouble() * 2.5, 10 + rng.NextDouble() * 9));
        }
    }

    /// <summary>The point a distance along the centre line, and the direction to its right there.</summary>
    public (Vec P, Vec Right) PointAlong(double s)
    {
        for (int i = 1; i < Line.Count; i++)
        {
            double seg = Vec.Distance(Line[i - 1], Line[i]);
            if (s <= seg || i == Line.Count - 1)
            {
                var dir = (Line[i] - Line[i - 1]).Normalized;
                return (Line[i - 1] + dir * Math.Min(s, seg), dir.Right);
            }
            s -= seg;
        }
        return (Line[^1], new Vec(1, 0));
    }

    /// <summary>How far along the centre line a point is, and how far off it.</summary>
    public (double Along, double Off) Measure(Vec p)
    {
        double best = double.MaxValue, along = 0, travelled = 0;
        for (int i = 1; i < Line.Count; i++)
        {
            var a = Line[i - 1];
            var ab = Line[i] - a;
            double len = ab.Length;
            double t = Math.Clamp((p - a).Dot(ab) / (len * len), 0, 1);
            double d = Vec.Distance(p, a + ab * t);
            if (d < best) { best = d; along = travelled + t * len; }
            travelled += len;
        }
        return (along, best);
    }

    private Surface Classify(Vec p)
    {
        if (Ponds.Any(w => w.Contains(p))) return Surface.Water;
        if (Bunkers.Any(b => b.Contains(p))) return Surface.Bunker;
        if (Green.Contains(p)) return Surface.Green;
        if (Green.Contains(p, 2.5)) return Surface.Fringe;
        if (Math.Abs(p.X) < 5 && p.Y > -4 && p.Y < 4) return Surface.Tee;
        var (along, off) = Measure(p);
        double length = Yards;
        if (along >= _fairwayStart && along <= _fairwayEnd && off < _fairwayHalf + 2 * Math.Sin(along * 0.06 + _wobble))
            return Surface.Fairway;
        // The rough: along the hole within the corridor, and round the green.
        if (p.Y > -18 && (off < Corridor && along < length - 2 || Vec.Distance(p, Line[^1]) < 38))
            return Surface.Rough;
        return Surface.OutOfBounds;
    }

    /// <summary>What lies at a point.</summary>
    public Surface At(Vec p)
    {
        int gx = (int)Math.Floor(p.X - MinX), gy = (int)Math.Floor(p.Y - MinY);
        if (gx < 0 || gy < 0 || gx >= GridWidth || gy >= GridHeight) return Surface.OutOfBounds;
        return _grid[gx, gy];
    }
}

/// <summary>A course of eighteen holes in one style.</summary>
public sealed class Course
{
    /// <summary>Par for each hole, front nine then back: 72 in all.</summary>
    public static readonly int[] Pars = [4, 4, 3, 5, 4, 3, 4, 4, 5, 4, 3, 4, 5, 4, 4, 3, 5, 4];

    public CourseStyle Style { get; }
    public string Name => Style.Name;
    public IReadOnlyList<Hole> Holes { get; }

    public Course(CourseStyle style)
    {
        Style = style;
        Holes = Pars.Select((par, i) => new Hole(i + 1, par, style, style.Seed * 1000 + i * 7 + 1)).ToList();
    }

    public static readonly IReadOnlyList<CourseStyle> Styles =
    [
        new("MEADOWBROOK", "WIDE FAIRWAYS, A FEW PONDS, A GENTLE BREEZE", 11, 22, 3, 0.25, 2, 10, 0.18),
        new("CEDAR HOLLOW", "NARROW FAIRWAYS THROUGH THE WOODS", 23, 15, 11, 0.2, 2, 8, 0.25),
        new("BLUEWATER BAY", "WATER ON NEARLY EVERY HOLE", 37, 19, 3, 0.85, 3, 14, 0.25),
        new("GALE POINT", "OPEN LINKS: BUNKERS, AND A STRONG WIND", 41, 20, 0.6, 0.15, 5, 24, 0.3),
    ];

    private static readonly Dictionary<int, Course> Cache = [];

    public static Course Get(int index)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue(index, out var c)) Cache[index] = c = new Course(Styles[index]);
            return c;
        }
    }
}
