using Godot;

namespace GameClient.Vfx;

/// <summary>
/// Pooled floating damage number node.
/// </summary>
public partial class DamageNumberNode : Node2D
{
    public bool IsActive { get; private set; }

    private string _text = "";
    private Color _color;
    private float _elapsed;
    private float _duration;

    public void Play(Vector2 worldPos, int value, Color color, float duration = 0.55f)
    {
        _text = value.ToString();
        _color = color;
        _elapsed = 0f;
        _duration = duration;
        Position = worldPos;
        IsActive = true;
        Visible = true;
        QueueRedraw();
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
        Position += new Vector2(0f, -26f * delta);
        QueueRedraw();
        return true;
    }

    public void ForceStop()
    {
        IsActive = false;
        Visible = false;
    }

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        if (font is null) return;
        float alpha = 1f - (_elapsed / _duration);
        var col = new Color(_color.R, _color.G, _color.B, alpha);
        DrawString(font, new Vector2(-10f, 0f), _text, HorizontalAlignment.Left, -1, 10, col);
    }
}
