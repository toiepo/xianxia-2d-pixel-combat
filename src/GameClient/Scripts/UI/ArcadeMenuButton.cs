using Godot;

namespace GameClient.UI;

/// <summary>
/// Left-aligned Xianxia ribbon button for MainMenu with gradient focus sweep,
/// crisp gold accent bar + diamond seal, Tween content slide, and Mouse/Keyboard focus sync.
/// Keeps all colors &lt;= 0.90 to avoid HDR 2D Bloom washout.
/// </summary>
public partial class ArcadeMenuButton : Button
{
    public const float ButtonWidth = 186f;
    public const float ButtonHeight = 18f;
    private const float SlideDistance = 6f;
    private const float SlideDuration = 0.12f;

    public string Description { get; set; } = "";
    public bool IsPrimary { get; set; }

    public event Action<ArcadeMenuButton>? FocusedChanged;

    private HBoxContainer _contentRow = null!;
    private Label _diamond = null!;
    private Label _titleLabel = null!;
    private Texture2D _focusGradient = null!;
    private Tween? _slideTween;
    private bool _highlighted;

    private static readonly Color NormalBg = new(0.02f, 0.04f, 0.09f, 0.18f);
    private static readonly Color AccentGold = new(0.88f, 0.71f, 0.32f, 1.0f);   // #E0B652
    private static readonly Color NormalText = new(0.85f, 0.88f, 0.90f, 1.0f);
    private static readonly Color FocusText = new(0.90f, 0.85f, 0.66f, 1.0f);
    private static readonly Color PrimaryText = new(0.89f, 0.82f, 0.60f, 1.0f);
    private static readonly Color OutlineDark = new(0.02f, 0.04f, 0.07f, 0.95f);

    public ArcadeMenuButton() { }

    public ArcadeMenuButton(string text, string description, bool isPrimary = false)
    {
        Text = "";
        Description = description;
        IsPrimary = isPrimary;
        SetMeta("display_label", text);
    }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(ButtonWidth, ButtonHeight);
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;

        var empty = new StyleBoxEmpty();
        AddThemeStyleboxOverride("normal", empty);
        AddThemeStyleboxOverride("hover", empty);
        AddThemeStyleboxOverride("pressed", empty);
        AddThemeStyleboxOverride("focus", empty);
        AddThemeStyleboxOverride("disabled", empty);

        var grad = new Gradient();
        grad.Offsets = new[] { 0.0f, 0.48f, 1.0f };
        grad.Colors = new[]
        {
            new Color(0.14f, 0.22f, 0.30f, 0.86f),
            new Color(0.24f, 0.22f, 0.14f, 0.50f),
            new Color(0.10f, 0.14f, 0.20f, 0.0f)
        };
        _focusGradient = new GradientTexture2D
        {
            Gradient = grad,
            Width = 128,
            Height = 4,
            FillFrom = new Vector2(0f, 0.5f),
            FillTo = new Vector2(1f, 0.5f)
        };

        _contentRow = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Begin
        };
        _contentRow.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _contentRow.OffsetLeft = 8f;
        _contentRow.AddThemeConstantOverride("separation", 5);
        AddChild(_contentRow);

        _diamond = new Label
        {
            Text = "◆",
            Visible = false,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _diamond.AddThemeFontSizeOverride("font_size", 7);
        _diamond.AddThemeColorOverride("font_color", AccentGold);
        _diamond.AddThemeColorOverride("font_outline_color", OutlineDark);
        _diamond.AddThemeConstantOverride("outline_size", 1);
        _contentRow.AddChild(_diamond);

        string display = HasMeta("display_label") ? (string)GetMeta("display_label") : "";
        _titleLabel = new Label
        {
            Text = display,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", 9);
        _titleLabel.AddThemeColorOverride("font_color", IsPrimary ? PrimaryText : NormalText);
        _titleLabel.AddThemeColorOverride("font_outline_color", OutlineDark);
        _titleLabel.AddThemeConstantOverride("outline_size", 1);
        _contentRow.AddChild(_titleLabel);

        MouseEntered += () => { if (!HasFocus() && Visible) GrabFocus(); };
        FocusEntered += () => { SetHighlighted(true); FocusedChanged?.Invoke(this); };
        FocusExited += () => SetHighlighted(false);
    }

    public void SetDisplayText(string text)
    {
        SetMeta("display_label", text);
        if (_titleLabel is not null) _titleLabel.Text = text;
    }

    private void SetHighlighted(bool on)
    {
        _highlighted = on;
        _diamond.Visible = on;
        _titleLabel.AddThemeColorOverride("font_color", on ? FocusText : (IsPrimary ? PrimaryText : NormalText));

        _slideTween?.Kill();
        _slideTween = CreateTween();
        _slideTween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        float targetLeft = on ? (8f + SlideDistance) : 8f;
        _slideTween.TweenProperty(_contentRow, "offset_left", targetLeft, SlideDuration);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, Size);
        if (_highlighted)
        {
            DrawTextureRect(_focusGradient, rect, false);
            DrawRect(new Rect2(0f, 1f, 2f, Size.Y - 2f), AccentGold, true);
        }
        else
        {
            DrawRect(rect, NormalBg, true);
            DrawRect(new Rect2(0f, 3f, 1f, Size.Y - 6f),
                new Color(AccentGold.R, AccentGold.G, AccentGold.B, IsPrimary ? 0.45f : 0.16f), true);
        }
    }
}
