namespace AVALeaderboard.Models;

/// <summary>The engine's clock and units: everything is measured in yards and seconds, on a flat course.</summary>
public static class Field
{
    /// <summary>The fixed step the game runs at: 60 updates a second.</summary>
    public const double Step = 1.0 / 60;
    /// <summary>Gravity, in yards per second squared.</summary>
    public const double Gravity = 10.73;
}

/// <summary>A point or direction on the ground, in yards. +Y runs from the tee toward the green.</summary>
public readonly record struct Vec(double X, double Y)
{
    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec operator *(Vec a, double k) => new(a.X * k, a.Y * k);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public Vec Normalized => Length < 1e-9 ? new Vec(0, 0) : this * (1 / Length);
    /// <summary>A unit vector at a bearing: 0 points up the course (+Y), and bearings grow clockwise (toward +X).</summary>
    public static Vec FromBearing(double radians) => new(Math.Sin(radians), Math.Cos(radians));
    public double Bearing => Math.Atan2(X, Y);
    /// <summary>The direction a quarter turn clockwise: to the right of this one.</summary>
    public Vec Right => new(Y, -X);
    public double Dot(Vec o) => X * o.X + Y * o.Y;
    public static double Distance(Vec a, Vec b) => (a - b).Length;
    public static Vec Lerp(Vec a, Vec b, double t) => a + (b - a) * t;
    public override string ToString() => $"({X:0.#}, {Y:0.#})";
}

/// <summary>A point in the air: X and Y on the ground, Z up.</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    public Vec Ground => new(X, Y);
    public static Vec3 On(Vec v, double z = 0) => new(v.X, v.Y, z);
    public override string ToString() => $"({X:0.#}, {Y:0.#}, {Z:0.#})";
}

public static class Angles
{
    public static double Diff(double a, double b) => Math.IEEERemainder(a - b, 2 * Math.PI);
    public static double Deg(double degrees) => degrees * Math.PI / 180;
}
