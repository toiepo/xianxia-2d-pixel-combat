using CoreSimulation.Data.Models;
using CoreSimulation.Math;
using Godot;

namespace GameClient;

/// <summary>
/// Tracks horizontal midpoint of both fighters and clamps to arena bounds (480x270 viewport = 30 units wide).
/// </summary>
public partial class ArenaCameraController : Camera2D
{
    public const float PixelsPerUnit = 16f;
    public const float HalfViewportUnits = 15f; // 480 / 16 / 2
    public const float CameraYOffsetPx = -96f; // Centers floor near bottom of 270px viewport

    public void UpdateCamera(FixedVec2 p1Pos, FixedVec2 p2Pos, ArenaBounds bounds)
    {
        float midX = (p1Pos.X.ToFloat() + p2Pos.X.ToFloat()) * 0.5f;
        float minCamX = bounds.LeftX.ToFloat() + HalfViewportUnits;
        float maxCamX = bounds.RightX.ToFloat() - HalfViewportUnits;

        float clampedX = minCamX <= maxCamX
            ? Mathf.Clamp(midX, minCamX, maxCamX)
            : (bounds.LeftX.ToFloat() + bounds.RightX.ToFloat()) * 0.5f;

        Position = new Vector2(clampedX * PixelsPerUnit, CameraYOffsetPx);
    }
}
