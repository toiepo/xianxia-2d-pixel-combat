using Godot;

namespace GameClient.UI;

public enum SkillIconKind : byte
{
    Skill1Wave = 0,
    Skill2DashBlade = 1,
    DashWind = 2,
    UltimateSword = 3
}

/// <summary>
/// Compact 20x20 Xianxia skill icon slot showing minimalist glyph, cooldown sweep overlay,
/// Qi readiness fill (for Ultimate), key hint, and live tenths-of-a-second countdown text.
/// Keeps all colors <= 0.90 to avoid HDR Glow bloom and updates Label.Text only on change.
/// </summary>
public partial class SkillCooldownSlot : Control
{
    private const float SlotSize = 20f;

    private SkillIconKind _kind;
    private Texture2D? _iconTex;
    private Color _accent = new(0.28f, 0.80f, 0.88f);
    private Label _keyLabel = null!;
    private Label _cdLabel = null!;

    private float _cooldownRatio;
    private float _qiChargeRatio = 1f;
    private bool _hasEnoughQi = true;
    private bool _isReady = true;
    private int _lastTenths = -1;

    private static readonly Color BgColor = new(0.05f, 0.08f, 0.12f, 0.92f);
    private static readonly Color SweepColor = new(0.02f, 0.03f, 0.05f, 0.72f);
    private static readonly Color DimBorder = new(0.30f, 0.36f, 0.44f, 0.85f);
    private static readonly Color LowQiBorder = new(0.22f, 0.38f, 0.50f, 0.82f);

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(SlotSize, SlotSize);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;

        _keyLabel = new Label
        {
            Text = "",
            Position = new Vector2(1.5f, -1f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _keyLabel.AddThemeFontSizeOverride("font_size", 5);
        _keyLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.86f, 0.80f));
        _keyLabel.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.05f, 0.08f));
        _keyLabel.AddThemeConstantOverride("outline_size", 1);
        AddChild(_keyLabel);

        _cdLabel = new Label
        {
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _cdLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _cdLabel.OffsetTop = 2f;
        _cdLabel.AddThemeFontSizeOverride("font_size", 7);
        _cdLabel.AddThemeColorOverride("font_color", new Color(0.90f, 0.88f, 0.82f));
        _cdLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.03f, 0.05f));
        _cdLabel.AddThemeConstantOverride("outline_size", 2);
        AddChild(_cdLabel);
    }

    public void Configure(SkillIconKind kind, string keyHint, Color accent)
    {
        _kind = kind;
        _accent = accent;
        if (_keyLabel is not null) _keyLabel.Text = keyHint;
        QueueRedraw();
    }

    public void SetIconTexture(Texture2D? tex)
    {
        _iconTex = tex;
        QueueRedraw();
    }

    public void ApplyState(int remainingFrames, int maxCooldownFrames, bool hasEnoughQi, float qiChargeRatio = 1f)
    {
        float newCdRatio = (remainingFrames > 0 && maxCooldownFrames > 0)
            ? Mathf.Clamp((float)remainingFrames / maxCooldownFrames, 0f, 1f)
            : 0f;
        float clampedQi = Mathf.Clamp(qiChargeRatio, 0f, 1f);
        bool ready = remainingFrames <= 0 && hasEnoughQi;

        bool visualChanged = Mathf.Abs(newCdRatio - _cooldownRatio) > 0.005f
            || Mathf.Abs(clampedQi - _qiChargeRatio) > 0.01f
            || hasEnoughQi != _hasEnoughQi
            || ready != _isReady;

        _cooldownRatio = newCdRatio;
        _qiChargeRatio = clampedQi;
        _hasEnoughQi = hasEnoughQi;
        _isReady = ready;

        if (remainingFrames > 0)
        {
            // Round up tenths so 1..6 frames still display "0.1" until strictly 0.
            int tenths = (remainingFrames + 5) / 6;
            if (tenths != _lastTenths)
            {
                _lastTenths = tenths;
                _cdLabel.Text = $"{tenths / 10}.{tenths % 10}";
            }
            _cdLabel.Visible = true;
        }
        else
        {
            if (_lastTenths != 0)
            {
                _lastTenths = 0;
                _cdLabel.Text = "";
            }
            _cdLabel.Visible = false;
        }

        if (visualChanged) QueueRedraw();
    }

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, new Vector2(SlotSize, SlotSize));
        DrawRect(rect, BgColor, true);

        // Ultimate charges upward as Qi builds toward 100%.
        if (_kind == SkillIconKind.UltimateSword && !_hasEnoughQi && _qiChargeRatio > 0f)
        {
            float chargeH = (SlotSize - 2f) * _qiChargeRatio;
            DrawRect(new Rect2(1f, SlotSize - 1f - chargeH, SlotSize - 2f, chargeH),
                new Color(_accent.R * 0.45f, _accent.G * 0.42f, _accent.B * 0.35f, 0.50f), true);
        }

        if (_iconTex is not null)
        {
            Color tint = _isReady
                ? new Color(0.90f, 0.90f, 0.90f, 1.0f)
                : (_cooldownRatio > 0f
                    ? new Color(0.42f, 0.42f, 0.46f, 0.92f)
                    : new Color(0.55f, 0.55f, 0.60f, 0.88f));
            DrawTextureRect(_iconTex, new Rect2(1f, 1f, SlotSize - 2f, SlotSize - 2f), false, tint);
        }
        else
        {
            Color iconCol = _isReady
                ? _accent
                : (_cooldownRatio > 0f
                    ? new Color(_accent.R * 0.42f, _accent.G * 0.42f, _accent.B * 0.42f, 0.85f)
                    : new Color(_accent.R * 0.55f, _accent.G * 0.55f, _accent.B * 0.55f, 0.72f));
            DrawGlyph(iconCol);
        }

        // Vertical cooldown sweep darkening remaining fraction from top to bottom.
        if (_cooldownRatio > 0f)
        {
            float sweepH = SlotSize * _cooldownRatio;
            DrawRect(new Rect2(0f, 0f, SlotSize, sweepH), SweepColor, true);
            DrawLine(new Vector2(1f, sweepH), new Vector2(SlotSize - 1f, sweepH),
                new Color(0.84f, 0.86f, 0.78f, 0.70f), 1f);
        }

        Color borderCol = _isReady ? _accent : (_cooldownRatio > 0f ? DimBorder : LowQiBorder);
        DrawRect(rect, borderCol, false, 1f);
    }

    private void DrawGlyph(Color col)
    {
        switch (_kind)
        {
            case SkillIconKind.Skill1Wave:
                // Crescent sword-qi wave arc pointing right.
                DrawArc(new Vector2(8.5f, 10.5f), 5.5f, -1.15f, 1.15f, 8, col, 1.8f);
                DrawLine(new Vector2(5f, 10.5f), new Vector2(11.5f, 10.5f), col, 1.2f);
                break;

            case SkillIconKind.Skill2DashBlade:
                // Diagonal piercing blade + motion streak.
                DrawLine(new Vector2(4.5f, 14.5f), new Vector2(15.5f, 5.5f), col, 1.8f);
                DrawLine(new Vector2(5.5f, 10.5f), new Vector2(9.5f, 14.5f), col, 1.2f);
                DrawLine(new Vector2(3.5f, 11.5f), new Vector2(8f, 8f), new Color(col.R, col.G, col.B, 0.55f), 1f);
                break;

            case SkillIconKind.DashWind:
                // Twin horizontal wind chevrons.
                DrawLine(new Vector2(4.5f, 8f), new Vector2(14.5f, 8f), col, 1.4f);
                DrawLine(new Vector2(12f, 5.8f), new Vector2(15f, 8f), col, 1.2f);
                DrawLine(new Vector2(5.5f, 13f), new Vector2(13.5f, 13f), col, 1.4f);
                DrawLine(new Vector2(11f, 10.8f), new Vector2(14f, 13f), col, 1.2f);
                break;

            case SkillIconKind.UltimateSword:
                // Vertical descending spiritual sword + floor seal line.
                DrawLine(new Vector2(10f, 3.5f), new Vector2(10f, 14.5f), col, 1.8f);
                DrawLine(new Vector2(6.5f, 7.5f), new Vector2(13.5f, 7.5f), col, 1.5f);
                DrawLine(new Vector2(5f, 16f), new Vector2(15f, 16f), col, 1.2f);
                break;
        }
    }
}
