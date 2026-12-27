using Godot;

namespace GameClient.Vfx;

/// <summary>
/// Pooled afterimage ghost trailing behind Dash and skill_2.
/// </summary>
public partial class AfterimageNode : Node2D
{
    public bool IsActive { get; private set; }

    private Sprite2D? _sprite;
    private float _elapsed;
    private float _duration;
    private Color _tint;

    public override void _Ready()
    {
        _sprite = new Sprite2D
        {
            Centered = false,
            RegionEnabled = true,
            TextureFilter = TextureFilterEnum.Nearest
        };
        AddChild(_sprite);
    }

    public void Play(Sprite2D source, Vector2 worldPos, Color tint, float duration = 0.22f)
    {
        if (_sprite is null || source.Texture is null) return;
        _sprite.Texture = source.Texture;
        _sprite.RegionRect = source.RegionRect;
        _sprite.Scale = source.Scale;
        _sprite.Offset = source.Offset;
        _sprite.FlipH = source.FlipH;
        _tint = tint;
        _duration = duration;
        _elapsed = 0f;
        Position = worldPos;
        Modulate = tint;
        IsActive = true;
        Visible = true;
    }

    public bool Tick(float delta)
    {
        if (!IsActive) return false;
        _elapsed += delta;
        if (_elapsed >= _duration)
        {
            IsActive = false;
            Visible = false;
            return false;
        }
        float alpha = _tint.A * (1f - _elapsed / _duration);
        Modulate = new Color(_tint.R, _tint.G, _tint.B, alpha);
        return true;
    }

    public void ForceStop()
    {
        IsActive = false;
        Visible = false;
    }
}
