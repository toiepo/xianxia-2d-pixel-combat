using CoreSimulation.Combat;
using Godot;

namespace GameClient.Animation;

/// <summary>
/// Renders a fighter directly from GameStateSnapshot using anim_manifest.json (zero-string lookup),
/// Nearest texture filtering, and the Master Character Shader (Hit Flash, Palette Swap, Rim Light).
/// </summary>
public partial class CharacterSpriteView : Node2D
{
    public const float PixelsPerUnit = 16f;

    private Sprite2D _sprite = null!;
    private ShaderMaterial _material = null!;
    private float _flashTimer;
    private const float FlashDuration = 0.09f;

    public Sprite2D Sprite => _sprite;

    public override void _Ready()
    {
        ZIndex = 0;
        TextureFilter = TextureFilterEnum.Nearest;

        _sprite = new Sprite2D
        {
            Centered = false,
            RegionEnabled = true,
            TextureFilter = TextureFilterEnum.Nearest
        };

        var shader = GD.Load<Shader>("res://Shaders/character_master.gdshader");
        _material = new ShaderMaterial { Shader = shader };
        _sprite.Material = _material;
        AddChild(_sprite);
    }

    public void ConfigureVisuals(Texture2D sheet, AnimManifest manifest, bool isP2)
    {
        _sprite.Texture = sheet;
        _sprite.Offset = new Vector2(-manifest.Pivot.X, -manifest.Pivot.Y);
        _sprite.Scale = new Vector2(manifest.RenderScale, manifest.RenderScale);

        _material.SetShaderParameter("swap_mode", 0);
        _material.SetShaderParameter("rim_strength", 0.50f);
        if (isP2)
            RestoreDefaultP2Palette();
        else
        {
            _material.SetShaderParameter("enable_palette_swap", false);
            _material.SetShaderParameter("rim_color", new Color(0.55f, 0.88f, 1.0f));
        }
    }

    public void SetPaletteSwapMode(int mode)
        => _material.SetShaderParameter("swap_mode", mode);

    public void SetRimColor(Color color)
        => _material.SetShaderParameter("rim_color", color);

    /// <summary>Reads optional visual_config.json mirror_match_swap block for data-driven P2 recoloring.</summary>
    public bool ApplyVisualConfigMirror(string charDir)
    {
        string path = Path.Combine(charDir, "visual_config.json");
        if (!File.Exists(path)) return false;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("mirror_match_swap", out var swap))
                return false;

            int mode = swap.TryGetProperty("swap_mode", out var m) ? m.GetInt32() : 0;
            float hue = swap.TryGetProperty("target_hue", out var h) ? h.GetSingle() : 0.80f;
            float satMult = swap.TryGetProperty("target_sat_mult", out var s) ? s.GetSingle() : 1.08f;
            float valMult = swap.TryGetProperty("target_val_mult", out var v) ? v.GetSingle() : 0.80f;
            float strength = swap.TryGetProperty("robe_swap_strength", out var r) ? r.GetSingle() : 0.92f;
            float rimStr = swap.TryGetProperty("rim_strength", out var rs) ? rs.GetSingle() : 0.50f;
            Color rimCol = new(0.8f, 0.5f, 0.95f);
            if (swap.TryGetProperty("rim_color", out var rc) && rc.ValueKind == System.Text.Json.JsonValueKind.Array && rc.GetArrayLength() >= 3)
                rimCol = new Color(rc[0].GetSingle(), rc[1].GetSingle(), rc[2].GetSingle());

            _material.SetShaderParameter("enable_palette_swap", true);
            _material.SetShaderParameter("swap_mode", mode);
            _material.SetShaderParameter("target_hue", hue);
            _material.SetShaderParameter("target_sat_mult", satMult);
            _material.SetShaderParameter("target_val_mult", valMult);
            _material.SetShaderParameter("robe_swap_strength", strength);
            _material.SetShaderParameter("rim_color", rimCol);
            _material.SetShaderParameter("rim_strength", rimStr);
            return true;
        }
        catch { return false; }
    }

    public void ApplyPaletteOverride(CoreSimulation.Data.Models.PaletteTintData palette)
    {
        var c = new Color(palette.R / 255f, palette.G / 255f, palette.B / 255f);
        float satMult = Mathf.Clamp(0.95f + palette.StrengthPermille / 1800f, 1.0f, 1.45f);
        float valMult = Mathf.Clamp(c.V * 1.15f, 0.55f, 1.05f);
        float swapStrength = Mathf.Clamp(palette.StrengthPermille / 600f, 0.75f, 1.0f);

        _material.SetShaderParameter("enable_palette_swap", true);
        _material.SetShaderParameter("target_hue", c.H);
        _material.SetShaderParameter("target_sat_mult", satMult);
        _material.SetShaderParameter("target_val_mult", valMult);
        _material.SetShaderParameter("robe_swap_strength", swapStrength);
        _material.SetShaderParameter("rim_color", new Color(palette.RimR / 255f, palette.RimG / 255f, palette.RimB / 255f));
    }

    public void RestoreDefaultP2Palette()
    {
        _material.SetShaderParameter("enable_palette_swap", true);
        _material.SetShaderParameter("target_hue", 0.98f);
        _material.SetShaderParameter("target_sat_mult", 1.08f);
        _material.SetShaderParameter("target_val_mult", 0.88f);
        _material.SetShaderParameter("robe_swap_strength", 0.92f);
        _material.SetShaderParameter("rim_color", new Color(1.0f, 0.5f, 0.45f));
    }

    public void TriggerHitFlash() => _flashTimer = FlashDuration;

    public void ResetEffects()
    {
        _flashTimer = 0f;
        _material.SetShaderParameter("flash_amount", 0f);
    }

    public void ApplySnapshot(in FighterState fighter, AnimManifest? manifest, float delta, int superFreezeFrames = 0, int superFreezeTotal = 24)
    {
        Position = new Vector2(fighter.Position.X.ToFloat() * PixelsPerUnit, -fighter.Position.Y.ToFloat() * PixelsPerUnit);
        _sprite.FlipH = fighter.Facing < 0;

        if (manifest is not null)
        {
            // Mirror asymmetric pivot_x around cell center so feet stay locked to Pushbox/Hurtbox when FlipH toggles.
            float offsetX = fighter.Facing < 0 ? -(manifest.FrameWidth - manifest.Pivot.X) : -manifest.Pivot.X;
            _sprite.Offset = new Vector2(offsetX, -manifest.Pivot.Y);

            // During SuperFreeze, play ult_freeze_pose on the caster using remaining freeze counter.
            if (superFreezeFrames > 0 && fighter.SuperFreezeTriggered &&
                fighter.State == FighterStateId.Move && manifest.UltFreezePoseClip is AnimClip freezeClip)
            {
                int freezeFrame = System.Math.Max(0, superFreezeTotal - superFreezeFrames);
                _sprite.RegionRect = manifest.GetFrameRect(freezeClip.SampleFrameIndex(freezeFrame));
            }
            else
            {
                var clip = manifest.ResolveClip(fighter.State, fighter.CurrentMoveId);
                if (clip is not null)
                {
                    int frameIndex = clip.SampleFrameIndex(fighter.StateFrame);
                    _sprite.RegionRect = manifest.GetFrameRect(frameIndex);
                }
            }
        }

        if (_flashTimer > 0f)
        {
            _flashTimer = System.Math.Max(0f, _flashTimer - delta);
            _material.SetShaderParameter("flash_amount", _flashTimer / FlashDuration);
        }
        else
        {
            _material.SetShaderParameter("flash_amount", 0f);
        }
    }
}
