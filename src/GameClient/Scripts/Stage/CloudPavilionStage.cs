using CoreSimulation.Data.Models;
using Godot;

namespace GameClient.Stage;

/// <summary>
/// Xianxia Parallax2D stage (cloud_pavilion_01) at virtual 480x270 resolution.
/// Extends far beyond arena bounds so 20:9 displays show extra parallax scenery
/// while combat walls stay locked to arena.json.
/// </summary>
public partial class CloudPavilionStage : Node2D
{
    public const float PixelsPerUnit = 16f;

    private ArenaData? _arena;
    private StageSkyLayer _skyLayer = null!;
    private StageMidLayer _midLayer = null!;
    private StageDeckLayer _deckLayer = null!;

    public override void _Ready()
    {
        ZIndex = -20;
        TextureFilter = TextureFilterEnum.Nearest;

        var farParallax = new Parallax2D { ScrollScale = new Vector2(0.15f, 0.05f), ZIndex = -30 };
        _skyLayer = new StageSkyLayer();
        farParallax.AddChild(_skyLayer);
        AddChild(farParallax);

        var midParallax = new Parallax2D { ScrollScale = new Vector2(0.45f, 0.1f), ZIndex = -25 };
        _midLayer = new StageMidLayer();
        midParallax.AddChild(_midLayer);
        AddChild(midParallax);

        _deckLayer = new StageDeckLayer { ZIndex = -18 };
        AddChild(_deckLayer);
    }

    public void SetArena(ArenaData arena)
    {
        _arena = arena;
        _deckLayer.SetArena(arena);
    }

    private partial class StageSkyLayer : Node2D
    {
        public override void _Draw()
        {
            // Wide night sky for 16:9 and 20:9 aspect expansion
            DrawRect(new Rect2(-900f, -420f, 1800f, 620f), new Color(0.03f, 0.045f, 0.09f));

            // Stars
            var rng = new RandomNumberGenerator { Seed = 20261227 };
            for (int i = 0; i < 85; i++)
            {
                float sx = rng.RandfRange(-680f, 680f);
                float sy = rng.RandfRange(-260f, -20f);
                float b = rng.RandfRange(0.45f, 1.0f);
                DrawRect(new Rect2(sx, sy, i % 9 == 0 ? 2f : 1f, i % 9 == 0 ? 2f : 1f), new Color(0.75f * b, 0.88f * b, 1.0f * b));
            }

            // Shattered moon (HDR faint glow)
            var moonPos = new Vector2(85f, -172f);
            DrawCircle(moonPos, 36f, new Color(0.35f, 0.5f, 0.72f, 0.16f));
            DrawCircle(moonPos, 24f, new Color(1.05f, 1.1f, 1.25f, 0.92f));
            // Fracture cracks across moon
            DrawLine(moonPos + new Vector2(-12f, -18f), moonPos + new Vector2(2f, -2f), new Color(0.04f, 0.06f, 0.12f), 2f);
            DrawLine(moonPos + new Vector2(2f, -2f), moonPos + new Vector2(14f, 14f), new Color(0.04f, 0.06f, 0.12f), 1.5f);
            DrawLine(moonPos + new Vector2(2f, -2f), moonPos + new Vector2(-8f, 10f), new Color(0.04f, 0.06f, 0.12f), 1.5f);
        }
    }

    private partial class StageMidLayer : Node2D
    {
        public override void _Draw()
        {
            // Distant mountain peaks
            Color m1 = new(0.06f, 0.09f, 0.16f);
            DrawPolygon(new[] { new Vector2(-720, 40), new Vector2(-460, -135), new Vector2(-240, 40) }, new[] { m1 });
            DrawPolygon(new[] { new Vector2(-340, 40), new Vector2(-120, -155), new Vector2(110, 40) }, new[] { m1 });
            DrawPolygon(new[] { new Vector2(20, 40), new Vector2(240, -140), new Vector2(460, 40) }, new[] { m1 });
            DrawPolygon(new[] { new Vector2(360, 40), new Vector2(580, -120), new Vector2(780, 40) }, new[] { m1 });

            // Drifting cloud mist bands
            DrawRect(new Rect2(-820f, -58f, 1640f, 18f), new Color(0.28f, 0.42f, 0.62f, 0.16f));
            DrawRect(new Rect2(-820f, -24f, 1640f, 24f), new Color(0.2f, 0.32f, 0.48f, 0.22f));

            // Distant pavilion silhouettes / broken pillars
            Color pillar = new(0.1f, 0.13f, 0.2f);
            for (int x = -480; x <= 480; x += 160)
            {
                DrawRect(new Rect2(x - 7, -112, 14, 152), pillar);
                DrawRect(new Rect2(x - 11, -118, 22, 6), new Color(0.14f, 0.18f, 0.28f));
            }
        }
    }

    private partial class StageDeckLayer : Node2D
    {
        private ArenaData? _arena;

        public void SetArena(ArenaData arena)
        {
            _arena = arena;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_arena is null) return;
            var b = _arena.Bounds;
            float left = b.LeftX.ToFloat() * PixelsPerUnit;
            float right = b.RightX.ToFloat() * PixelsPerUnit;
            float floorY = -b.FloorY.ToFloat() * PixelsPerUnit;
            float ceilY = -b.CeilingY.ToFloat() * PixelsPerUnit;

            // Extra cloud bank outside combat walls (for 20:9 displays)
            DrawRect(new Rect2(left - 320f, floorY, 320f, 90f), new Color(0.08f, 0.11f, 0.18f, 0.9f));
            DrawRect(new Rect2(right, floorY, 320f, 90f), new Color(0.08f, 0.11f, 0.18f, 0.9f));

            // Carved stone deck (exact combat floor at Y = 0)
            DrawRect(new Rect2(left, floorY, right - left, 80f), new Color(0.13f, 0.16f, 0.22f));
            DrawRect(new Rect2(left, floorY, right - left, 6f), new Color(0.28f, 0.34f, 0.44f));
            DrawLine(new Vector2(left, floorY), new Vector2(right, floorY), new Color(0.58f, 0.72f, 0.88f), 1.5f);

            // Stone tile seams & jade accent runes
            for (float x = left + 24f; x < right; x += 32f)
            {
                DrawLine(new Vector2(x, floorY + 6f), new Vector2(x, floorY + 34f), new Color(0.08f, 0.1f, 0.15f), 1f);
                DrawRect(new Rect2(x - 10f, floorY + 12f, 6f, 2f), new Color(0.32f, 0.75f, 0.82f, 0.55f));
            }

            // Boundary stone pillars marking exact fixed arena walls
            DrawRect(new Rect2(left - 10f, ceilY, 10f, floorY - ceilY + 20f), new Color(0.16f, 0.2f, 0.28f));
            DrawRect(new Rect2(right, ceilY, 10f, floorY - ceilY + 20f), new Color(0.16f, 0.2f, 0.28f));
            DrawLine(new Vector2(left, floorY), new Vector2(left, floorY - 38f), new Color(0.5f, 0.9f, 1.0f, 0.7f), 2f);
            DrawLine(new Vector2(right, floorY), new Vector2(right, floorY - 38f), new Color(0.5f, 0.9f, 1.0f, 0.7f), 2f);

            // Floating stone one-way platforms (exact center_x, top y, width from arena.json)
            foreach (var plat in _arena.Platforms)
            {
                float px = plat.Left.ToFloat() * PixelsPerUnit;
                float pw = plat.Width.ToFloat() * PixelsPerUnit;
                float py = -plat.Y.ToFloat() * PixelsPerUnit;
                DrawRect(new Rect2(px, py, pw, 9f), new Color(0.18f, 0.24f, 0.34f));
                DrawRect(new Rect2(px + 2f, py + 9f, pw - 4f, 3f), new Color(0.32f, 0.8f, 1.0f, 0.55f));
                DrawLine(new Vector2(px, py), new Vector2(px + pw, py), new Color(0.75f, 0.92f, 1.0f), 1.5f);
            }
        }
    }
}
