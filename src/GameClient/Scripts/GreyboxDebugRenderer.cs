using CoreSimulation.Data.Models;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Godot;

namespace GameClient;

/// <summary>
/// Renders arena floor, walls, platforms, fighter Debug Boxes (Pushbox yellow, Hurtbox green, Hitbox red),
/// overhead Qi/Guard bars &amp; state text, and projectiles (orange active, dashed purple telegraph).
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
        DrawProjectiles(_sim.GetActiveProjectilesDebugView());
        DrawFighter(_sim.GetFighterDebugView(0), new Color(0.35f, 0.75f, 1.0f));
        DrawFighter(_sim.GetFighterDebugView(1), new Color(1.0f, 0.55f, 0.35f));

        if (_sim.SuperFreezeFrames > 0)
        {
            var font = ThemeDB.FallbackFont;
            if (font is not null)
                DrawString(font, new Vector2(-42f, -150f), "SUPER FREEZE", HorizontalAlignment.Left, -1, 14, Colors.Yellow);
        }
    }

    private void DrawArena(ArenaData arena)
    {
        var b = arena.Bounds;
        float left = b.LeftX.ToFloat() * PixelsPerUnit;
        float right = b.RightX.ToFloat() * PixelsPerUnit;
        float floorY = -b.FloorY.ToFloat() * PixelsPerUnit;
        float ceilY = -b.CeilingY.ToFloat() * PixelsPerUnit;

        DrawRect(new Rect2(left, floorY, right - left, 48f), new Color(0.18f, 0.2f, 0.25f));
        DrawLine(new Vector2(left, floorY), new Vector2(right, floorY), new Color(0.8f, 0.85f, 0.9f), 2f);
        DrawLine(new Vector2(left, floorY), new Vector2(left, ceilY), new Color(0.65f, 0.7f, 0.8f), 2f);
        DrawLine(new Vector2(right, floorY), new Vector2(right, ceilY), new Color(0.65f, 0.7f, 0.8f), 2f);

        foreach (var plat in arena.Platforms)
        {
            float px = plat.Left.ToFloat() * PixelsPerUnit;
            float pw = plat.Width.ToFloat() * PixelsPerUnit;
            float py = -plat.Y.ToFloat() * PixelsPerUnit;
            DrawRect(new Rect2(px, py, pw, 6f), new Color(0.32f, 0.42f, 0.52f));
            DrawLine(new Vector2(px, py), new Vector2(px + pw, py), new Color(0.75f, 0.9f, 1f), 1.5f);
        }
    }

    private void DrawProjectiles(ProjectileDebugView[] projectiles)
    {
        foreach (var p in projectiles)
        {
            if (p.IsTelegraph)
            {
                DrawDashedRect(p.Rect, new Color(0.75f, 0.25f, 1f, 0.14f), new Color(0.85f, 0.4f, 1f, 0.95f));
            }
            else
            {
                DrawFixedRect(p.Rect, new Color(1f, 0.55f, 0.1f, 0.35f), new Color(1f, 0.65f, 0.15f, 1f));
            }
        }
    }

    private void DrawFighter(FighterDebugView f, Color labelColor)
    {
        var hurtColor = f.IsInvulnerable
            ? new Color(0.6f, 0.95f, 1f, 0.35f)
            : new Color(0.1f, 0.9f, 0.25f, 0.22f);
        DrawFixedRect(f.Hurtbox, hurtColor, new Color(0.1f, 1f, 0.3f, 0.9f));
        DrawFixedRect(f.Pushbox, new Color(1f, 0.9f, 0.1f, 0.2f), new Color(1f, 0.9f, 0.1f, 0.95f));

        foreach (var hb in f.ActiveHitboxes)
            DrawFixedRect(hb, new Color(1f, 0.15f, 0.15f, 0.35f), new Color(1f, 0.15f, 0.15f, 1f));

        // Facing arrow
        var center = ToGodot(f.Hurtbox.CenterX, f.Hurtbox.CenterY);
        var tip = center + new Vector2(f.Facing * 14f, 0f);
        DrawLine(center, tip, Colors.White, 1.5f);
        DrawLine(tip, tip + new Vector2(-f.Facing * 4f, -3f), Colors.White, 1.5f);
        DrawLine(tip, tip + new Vector2(-f.Facing * 4f, 3f), Colors.White, 1.5f);

        // Overhead Qi & Guard bars
        float barW = 36f;
        float barX = f.Position.X.ToFloat() * PixelsPerUnit - barW * 0.5f;
        float guardBarY = -f.Hurtbox.Top.ToFloat() * PixelsPerUnit - 6f;
        float qiBarY = guardBarY - 5f;
        float qiRatio = f.MaxQi > 0 ? Mathf.Clamp((float)f.Qi / f.MaxQi, 0f, 1f) : 0f;
        float guardRatio = f.MaxGuard > 0 ? Mathf.Clamp(f.GuardHp.ToFloat() / f.MaxGuard, 0f, 1f) : 0f;

        DrawBar(barX, qiBarY, barW, 3f, qiRatio, new Color(0.25f, 0.65f, 1f));
        DrawBar(barX, guardBarY, barW, 3f, guardRatio, new Color(1f, 0.85f, 0.2f));

        var font = ThemeDB.FallbackFont;
        if (font is null) return;
        string tag = f.PlayerIndex == 0 ? "P1" : "P2";
        string text = $"{tag} [{f.StateLabel}]\nHP:{f.Hp} C:{f.ComboCount} Q:{f.Qi}";
        DrawString(font, new Vector2(barX - 6f, qiBarY - 12f), text, HorizontalAlignment.Left, -1, 9, labelColor);
    }

    private void DrawBar(float x, float y, float w, float h, float ratio, Color fill)
    {
        DrawRect(new Rect2(x, y, w, h), new Color(0.08f, 0.08f, 0.1f, 0.85f), true);
        DrawRect(new Rect2(x, y, w * ratio, h), fill, true);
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
        Vector2 tl = rect.Position;
        Vector2 tr = new(rect.End.X, rect.Position.Y);
        Vector2 br = rect.End;
        Vector2 bl = new(rect.Position.X, rect.End.Y);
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

    private static Vector2 ToGodot(FixedInt x, FixedInt y)
        => new(x.ToFloat() * PixelsPerUnit, -y.ToFloat() * PixelsPerUnit);
}
