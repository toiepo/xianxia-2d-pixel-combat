using CoreSimulation.Data.Models;

namespace CoreSimulation.Math;

/// <summary>
/// Center-origin AABB in CoreSimulation coordinates (X+ right, Y+ up).
/// </summary>
public readonly struct FixedRect
{
    public readonly FixedInt CenterX;
    public readonly FixedInt CenterY;
    public readonly FixedInt Width;
    public readonly FixedInt Height;

    public FixedRect(FixedInt centerX, FixedInt centerY, FixedInt width, FixedInt height)
    {
        CenterX = centerX;
        CenterY = centerY;
        Width = width;
        Height = height;
    }

    public FixedInt HalfWidth => Width / 2;
    public FixedInt HalfHeight => Height / 2;
    public FixedInt Left => CenterX - HalfWidth;
    public FixedInt Right => CenterX + HalfWidth;
    public FixedInt Bottom => CenterY - HalfHeight;
    public FixedInt Top => CenterY + HalfHeight;

    public static FixedRect FromBoxDef(FixedVec2 origin, sbyte facing, in BoxDef box)
    {
        var ox = facing >= 0 ? box.OffsetX : -box.OffsetX;
        return new FixedRect(origin.X + ox, origin.Y + box.OffsetY, box.Width, box.Height);
    }

    public bool Overlaps(in FixedRect other)
        => Left < other.Right && Right > other.Left && Bottom < other.Top && Top > other.Bottom;

    /// <summary>Returns horizontal overlap depth (> 0 when overlapping on X).</summary>
    public FixedInt OverlapX(in FixedRect other)
    {
        var minRight = FixedInt.Min(Right, other.Right);
        var maxLeft = FixedInt.Max(Left, other.Left);
        var depth = minRight - maxLeft;
        return depth > FixedInt.Zero ? depth : FixedInt.Zero;
    }
}
