namespace CoreSimulation.Math;

/// <summary>
/// Deterministic fixed-point number (int32, SCALE = 1000, 1.0 = 1 logical unit = 16px).
/// All intermediate multiplications/divisions widen to int64 and truncate toward zero.
/// </summary>
public readonly struct FixedInt : IEquatable<FixedInt>, IComparable<FixedInt>
{
    public const int Scale = 1000;
    public const int TickRate = 60;

    public static readonly FixedInt Zero = new(0);
    public static readonly FixedInt One = new(Scale);
    public static readonly FixedInt Half = new(Scale / 2);

    public readonly int Raw;

    private FixedInt(int raw) => Raw = raw;

    public static FixedInt FromRaw(int raw) => new(raw);
    public static FixedInt FromInt(int value) => new(checked(value * Scale));
    public static FixedInt FromDouble(double value) => new((int)(value * Scale));
    public static FixedInt FromDecimal(decimal value) => new((int)decimal.Truncate(value * Scale));

    public float ToFloat() => (float)Raw / Scale;
    public double ToDouble() => (double)Raw / Scale;
    public int ToIntTruncated() => Raw / Scale;

    /// <summary>Converts a per-second value (units/s or units/s²) into a per-tick delta at 60Hz.</summary>
    public FixedInt PerTick() => new((int)((long)Raw / TickRate));

    public static FixedInt Mul(FixedInt a, FixedInt b)
        => new((int)(((long)a.Raw * b.Raw) / Scale));

    public static FixedInt Div(FixedInt a, FixedInt b)
    {
        if (b.Raw == 0)
            throw new DivideByZeroException("FixedInt division by zero.");
        return new((int)(((long)a.Raw * Scale) / b.Raw));
    }

    public static FixedInt Abs(FixedInt value) => new(value.Raw < 0 ? -value.Raw : value.Raw);
    public static FixedInt Min(FixedInt a, FixedInt b) => a.Raw <= b.Raw ? a : b;
    public static FixedInt Max(FixedInt a, FixedInt b) => a.Raw >= b.Raw ? a : b;
    public static FixedInt Clamp(FixedInt value, FixedInt min, FixedInt max)
        => value.Raw < min.Raw ? min : (value.Raw > max.Raw ? max : value);

    public static FixedInt operator +(FixedInt a, FixedInt b) => new(a.Raw + b.Raw);
    public static FixedInt operator -(FixedInt a, FixedInt b) => new(a.Raw - b.Raw);
    public static FixedInt operator -(FixedInt a) => new(-a.Raw);
    public static FixedInt operator *(FixedInt a, FixedInt b) => Mul(a, b);
    public static FixedInt operator /(FixedInt a, FixedInt b) => Div(a, b);
    public static FixedInt operator *(FixedInt a, int scalar) => new((int)((long)a.Raw * scalar));
    public static FixedInt operator /(FixedInt a, int scalar) => new((int)((long)a.Raw / scalar));

    public static bool operator ==(FixedInt a, FixedInt b) => a.Raw == b.Raw;
    public static bool operator !=(FixedInt a, FixedInt b) => a.Raw != b.Raw;
    public static bool operator <(FixedInt a, FixedInt b) => a.Raw < b.Raw;
    public static bool operator <=(FixedInt a, FixedInt b) => a.Raw <= b.Raw;
    public static bool operator >(FixedInt a, FixedInt b) => a.Raw > b.Raw;
    public static bool operator >=(FixedInt a, FixedInt b) => a.Raw >= b.Raw;

    public bool Equals(FixedInt other) => Raw == other.Raw;
    public override bool Equals(object? obj) => obj is FixedInt other && Equals(other);
    public override int GetHashCode() => Raw;
    public int CompareTo(FixedInt other) => Raw.CompareTo(other.Raw);
    public override string ToString() => ToDouble().ToString("0.###");
}
