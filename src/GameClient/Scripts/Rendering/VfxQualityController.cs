using Godot;
using GodotEnv = Godot.Environment;

namespace GameClient.Rendering;

/// <summary>
/// Configures WorldEnvironment for 2D HDR Glow/Bloom (BackgroundMode = Canvas)
/// and toggles between High and Low VFX quality levels (F3).
/// </summary>
public partial class VfxQualityController : Node
{
    public bool IsHighQuality { get; private set; } = true;

    private WorldEnvironment _worldEnv = null!;
    private GodotEnv _env = null!;

    public override void _Ready()
    {
        _env = new GodotEnv
        {
            BackgroundMode = GodotEnv.BGMode.Canvas,
            GlowEnabled = true,
            GlowIntensity = 0.65f,
            GlowStrength = 0.9f,
            GlowBloom = 0.12f,
            GlowHdrThreshold = 1.0f,
            GlowBlendMode = GodotEnv.GlowBlendModeEnum.Additive
        };

        _worldEnv = new WorldEnvironment { Environment = _env };
        AddChild(_worldEnv);
        ApplyQuality();
    }

    public void ToggleQuality() => SetQuality(!IsHighQuality);

    public void SetQuality(bool isHigh)
    {
        IsHighQuality = isHigh;
        ApplyQuality();
    }

    private void ApplyQuality()
    {
        _env.GlowEnabled = IsHighQuality;
        _env.GlowIntensity = IsHighQuality ? 0.65f : 0f;
    }
}
