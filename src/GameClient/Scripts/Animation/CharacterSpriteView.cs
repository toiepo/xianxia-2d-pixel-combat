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

        _material.SetShaderParameter("enable_palette_swap", isP2);
        _material.SetShaderParameter("swap_tolerance", 0.14f);
        _material.SetShaderParameter("rim_color", isP2 ? new Color(1.0f, 0.5f, 0.45f) : new Color(0.55f, 0.88f, 1.0f));
        _material.SetShaderParameter("rim_strength", 0.55f);
        _material.SetShaderParameter("fallback_tint", new Color(1.0f, 0.72f, 0.72f));
        _material.SetShaderParameter("fallback_tint_strength", isP2 ? 0.38f : 0.0f);
    }

    public void ApplyPaletteOverride(CoreSimulation.Data.Models.PaletteTintData palette)
    {
        _material.SetShaderParameter("enable_palette_swap", false);
        _material.SetShaderParameter("fallback_tint", new Color(palette.R / 255f, palette.G / 255f, palette.B / 255f));
        _material.SetShaderParameter("fallback_tint_strength", palette.StrengthPermille / 1000f);
        _material.SetShaderParameter("rim_color", new Color(palette.RimR / 255f, palette.RimG / 255f, palette.RimB / 255f));
    }

    public void RestoreDefaultP2Palette()
    {
        _material.SetShaderParameter("enable_palette_swap", true);
        _material.SetShaderParameter("rim_color", new Color(1.0f, 0.5f, 0.45f));
        _material.SetShaderParameter("fallback_tint", new Color(1.0f, 0.72f, 0.72f));
        _material.SetShaderParameter("fallback_tint_strength", 0.38f);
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
