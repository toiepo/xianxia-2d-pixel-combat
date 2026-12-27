using CoreSimulation.Data.Models;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Godot;

namespace GameClient;

/// <summary>
/// Renders arena floor, walls, one-way platforms, and fighter Debug Boxes
/// (Pushbox yellow, Hurtbox green, Hitbox red) converting Core Y-up to Godot Y-down.
/// </summary>
public partial class GreyboxDebugRenderer : Node2D
{
    public const float PixelsPerUnit = 16f;

    private BattleSimulation? _sim;

    public void SetSimulation(BattleSimulation sim)
    {
        _sim = sim;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_sim is null) return;

        DrawArena(_sim.Arena);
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

        // Floor slab
        DrawRect(new Rect2(left, floorY, right - left, 48f), new Color(0.18f, 0.2f, 0.25f));
        DrawLine(new Vector2(left, floorY), new Vector2(right, floorY), new Color(0.8f, 0.85f, 0.9f), 2f);

        // Walls
        DrawLine(new Vector2(left, floorY), new Vector2(left, ceilY), new Color(0.65f, 0.7f, 0.8f), 2f);
        DrawLine(new Vector2(right, floorY), new Vector2(right, ceilY), new Color(0.65f, 0.7f, 0.8f), 2f);

        // One-way platforms (defined by center_x and top y)
        foreach (var plat in arena.Platforms)
        {
            float px = plat.Left.ToFloat() * PixelsPerUnit;
            float pw = plat.Width.ToFloat() * PixelsPerUnit;
            float py = -plat.Y.ToFloat() * PixelsPerUnit;
            DrawRect(new Rect2(px, py, pw, 6f), new Color(0.32f, 0.42f, 0.52f));
            DrawLine(new Vector2(px, py), new Vector2(px + pw, py), new Color(0.75f, 0.9f, 1f), 1.5f);
        }
    }

    private void DrawFighter(FighterDebugView f, Color labelColor)
    {
        // Hurtbox (Green)
        DrawFixedRect(f.Hurtbox, new Color(0.1f, 0.9f, 0.25f, 0.22f), new Color(0.1f, 1f, 0.3f, 0.9f));

        // Pushbox (Yellow)
        DrawFixedRect(f.Pushbox, new Color(1f, 0.9f, 0.1f, 0.2f), new Color(1f, 0.9f, 0.1f, 0.95f));

        // Hitboxes (Red)
        foreach (var hb in f.ActiveHitboxes)
            DrawFixedRect(hb, new Color(1f, 0.15f, 0.15f, 0.35f), new Color(1f, 0.15f, 0.15f, 1f));

        // Facing arrow
        var center = ToGodot(f.Hurtbox.CenterX, f.Hurtbox.CenterY);
        var tip = center + new Vector2(f.Facing * 14f, 0f);
        DrawLine(center, tip, Colors.White, 1.5f);
        DrawLine(tip, tip + new Vector2(-f.Facing * 4f, -3f), Colors.White, 1.5f);
        DrawLine(tip, tip + new Vector2(-f.Facing * 4f, 3f), Colors.White, 1.5f);

        // Overhead state + HP + Combo text
        var font = ThemeDB.FallbackFont;
        if (font is null) return;
        float textY = -f.Hurtbox.Top.ToFloat() * PixelsPerUnit - 6f;
        float textX = f.Position.X.ToFloat() * PixelsPerUnit - 34f;
        string tag = f.PlayerIndex == 0 ? "P1" : "P2";
        string text = $"{tag} [{f.StateLabel}]\nHP:{f.Hp}/{f.MaxHp} C:{f.ComboCount}";
        DrawString(font, new Vector2(textX, textY - 12f), text, HorizontalAlignment.Left, -1, 10, labelColor);
    }

    private void DrawFixedRect(FixedRect r, Color fill, Color border)
    {
        float x = r.Left.ToFloat() * PixelsPerUnit;
        float y = -r.Top.ToFloat() * PixelsPerUnit;
        float w = r.Width.ToFloat() * PixelsPerUnit;
        float h = r.Height.ToFloat() * PixelsPerUnit;
        var rect = new Rect2(x, y, w, h);
        DrawRect(rect, fill, true);
        DrawRect(rect, border, false, 1f);
    }

    private static Vector2 ToGodot(FixedInt x, FixedInt y)
        => new(x.ToFloat() * PixelsPerUnit, -y.ToFloat() * PixelsPerUnit);
}
