using CoreSimulation.Data.Models;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Godot;

namespace GameClient;

/// <summary>
/// Debug hitbox overlay (Pushbox yellow, Hurtbox green, Hitbox red, Projectiles orange/purple dashed).
/// Toggle visibility with F1 to align pixel art against collision boxes.
/// </summary>
public partial class GreyboxDebugRenderer : Node2D
{
    public const float PixelsPerUnit = 16f;

    public bool OverlayEnabled { get; set; } = false;
    private BattleSimulation? _sim;

    public override void _Ready()
    {
        ZIndex = 50;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = OverlayEnabled;
    }

    public void ToggleOverlay()
    {
        OverlayEnabled = !OverlayEnabled;
        Visible = OverlayEnabled;
        if (OverlayEnabled) QueueRedraw();
    }

    public void SetSimulation(BattleSimulation sim)
    {
        _sim = sim;
        if (OverlayEnabled) QueueRedraw();
    }

    public override void _Draw()
    {
        if (!OverlayEnabled || _sim is null) return;

        DrawArena(_sim.Arena);
        DrawProjectiles(_sim.GetActiveProjectilesDebugView());
        DrawFighter(_sim.GetFighterDebugView(0), new Color(0.35f, 0.75f, 1.0f));
        DrawFighter(_sim.GetFighterDebugView(1), new Color(1.0f, 0.55f, 0.35f));
    }

    private void DrawArena(ArenaData arena)
    {
        var b = arena.Bounds;
        float left = b.LeftX.ToFloat() * PixelsPerUnit;
        float right = b.RightX.ToFloat() * PixelsPerUnit;
        float floorY = -b.FloorY.ToFloat() * PixelsPerUnit;
        float ceilY = -b.CeilingY.ToFloat() * PixelsPerUnit;

        DrawLine(new Vector2(left, floorY), new Vector2(right, floorY), new Color(0.8f, 0.9f, 1f, 0.75f), 1.5f);
        DrawLine(new Vector2(left, floorY), new Vector2(left, ceilY), new Color(0.8f, 0.9f, 1f, 0.6f), 1.5f);
        DrawLine(new Vector2(right, floorY), new Vector2(right, ceilY), new Color(0.8f, 0.9f, 1f, 0.6f), 1.5f);

        foreach (var plat in arena.Platforms)
        {
            float px = plat.Left.ToFloat() * PixelsPerUnit;
            float pw = plat.Width.ToFloat() * PixelsPerUnit;
            float py = -plat.Y.ToFloat() * PixelsPerUnit;
            DrawLine(new Vector2(px, py), new Vector2(px + pw, py), Colors.Cyan, 1.5f);
        }
    }

    private void DrawProjectiles(ProjectileDebugView[] projectiles)
    {
        foreach (var p in projectiles)
        {
            if (p.IsTelegraph)
                DrawDashedRect(p.Rect, new Color(0.75f, 0.25f, 1f, 0.14f), new Color(0.85f, 0.4f, 1f, 0.95f));
            else
                DrawFixedRect(p.Rect, new Color(1f, 0.55f, 0.1f, 0.28f), new Color(1f, 0.65f, 0.15f, 1f));
        }
    }

    private void DrawFighter(FighterDebugView f, Color labelColor)
    {
        var hurtColor = f.IsInvulnerable
            ? new Color(0.6f, 0.95f, 1f, 0.3f)
            : new Color(0.1f, 0.9f, 0.25f, 0.18f);
        DrawFixedRect(f.Hurtbox, hurtColor, new Color(0.1f, 1f, 0.3f, 0.9f));
        DrawFixedRect(f.Pushbox, new Color(1f, 0.9f, 0.1f, 0.15f), new Color(1f, 0.9f, 0.1f, 0.9f));

        foreach (var hb in f.ActiveHitboxes)
            DrawFixedRect(hb, new Color(1f, 0.15f, 0.15f, 0.35f), new Color(1f, 0.15f, 0.15f, 1f));

        var center = new Vector2(f.Hurtbox.CenterX.ToFloat() * PixelsPerUnit, -f.Hurtbox.CenterY.ToFloat() * PixelsPerUnit);
        var tip = center + new Vector2(f.Facing * 14f, 0f);
        DrawLine(center, tip, Colors.White, 1.5f);

        var font = ThemeDB.FallbackFont;
        if (font is null) return;
        float topY = -f.Hurtbox.Top.ToFloat() * PixelsPerUnit - 6f;
        float x = f.Position.X.ToFloat() * PixelsPerUnit - 24f;
        string tag = f.PlayerIndex == 0 ? "P1" : "P2";
        DrawString(font, new Vector2(x, topY - 12f), $"{tag} [{f.StateLabel}] f:{f.StateFrame}", HorizontalAlignment.Left, -1, 8, labelColor);
    }

    private void DrawFixedRect(FixedRect r, Color fill, Color border)
    {
        var rect = ToRect2(r);
        DrawRect(rect, fill, true);
        DrawRect(rect, border, false, 1f);
    }

    private void DrawDashedRect(FixedRect r, Color fill, Color border)
    {
        var rect = ToRect2(r);
        DrawRect(rect, fill, true);
        Vector2 tl = rect.Position, tr = new(rect.End.X, rect.Position.Y), br = rect.End, bl = new(rect.Position.X, rect.End.Y);
        DrawDashedLine(tl, tr, border, 1f, 3f);
        DrawDashedLine(tr, br, border, 1f, 3f);
        DrawDashedLine(br, bl, border, 1f, 3f);
        DrawDashedLine(bl, tl, border, 1f, 3f);
    }

    private static Rect2 ToRect2(FixedRect r) => new(
        r.Left.ToFloat() * PixelsPerUnit,
        -r.Top.ToFloat() * PixelsPerUnit,
        r.Width.ToFloat() * PixelsPerUnit,
        r.Height.ToFloat() * PixelsPerUnit);
}
