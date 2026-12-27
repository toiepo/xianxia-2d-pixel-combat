namespace CoreSimulation.Math;

public readonly struct FixedVec2 : IEquatable<FixedVec2>
{
    public static readonly FixedVec2 Zero = new(FixedInt.Zero, FixedInt.Zero);

    public readonly FixedInt X;
    public readonly FixedInt Y;

    public FixedVec2(FixedInt x, FixedInt y)
    {
        X = x;
        Y = y;
    }

    public static FixedVec2 operator +(FixedVec2 a, FixedVec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static FixedVec2 operator -(FixedVec2 a, FixedVec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static FixedVec2 operator -(FixedVec2 a) => new(-a.X, -a.Y);

    public static bool operator ==(FixedVec2 a, FixedVec2 b) => a.X == b.X && a.Y == b.Y;
    public static bool operator !=(FixedVec2 a, FixedVec2 b) => !a.Equals(b);

    public bool Equals(FixedVec2 other) => X == other.X && Y == other.Y;
    public override bool Equals(object? obj) => obj is FixedVec2 other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(X, Y);
    public override string ToString() => $"({X}, {Y})";
}
