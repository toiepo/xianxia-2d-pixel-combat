using GameClient.Session;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Full-rect container that applies DisplayServer safe-area margins mapped relatively
/// to the current window size onto the 480x270 viewport, plus an F8 20:9 simulation preview.
/// </summary>
public partial class SafeAreaContainer : MarginContainer
{
    private const float SimulatedSideMarginPx = 28f;
    private static readonly Color GuideFill = new(0.85f, 0.25f, 0.25f, 0.14f);
    private static readonly Color GuideLine = new(0.88f, 0.45f, 0.35f, 0.45f);

    private bool _simulate20x9;
    private int _simMarginLeft;
    private int _simMarginRight;

    public bool Simulate20x9 => _simulate20x9;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Size = GetViewportRect().Size;
        MouseFilter = MouseFilterEnum.Ignore;
        _simulate20x9 = GameSessionConfig.GetOrCreateFallback().SimulateSafeArea20x9;
        GetViewport().SizeChanged += UpdateSafeMargins;
        UpdateSafeMargins();
    }

    public override void _ExitTree()
    {
        if (GetViewport() is not null)
            GetViewport().SizeChanged -= UpdateSafeMargins;
    }

    public void SetSimulate20x9(bool enabled)
    {
        _simulate20x9 = enabled;
        GameSessionConfig.GetOrCreateFallback().SimulateSafeArea20x9 = enabled;
        UpdateSafeMargins();
        QueueRedraw();
    }

    public void ToggleSimulate20x9() => SetSimulate20x9(!_simulate20x9);

    public void UpdateSafeMargins()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var vpSize = GetViewportRect().Size;
        if (vpSize.X > 0 && vpSize.Y > 0)
            Size = vpSize;

        int left = 0, top = 0, right = 0, bottom = 0;

        if (!OS.HasFeature("web"))
        {
            var winPos = DisplayServer.WindowGetPosition();
            var winSize = DisplayServer.WindowGetSize();
            var safe = DisplayServer.GetDisplaySafeArea();

            if (winSize.X > 0 && winSize.Y > 0 && safe.Size.X > 0 && safe.Size.Y > 0)
            {
                float sx = vpSize.X / winSize.X;
                float sy = vpSize.Y / winSize.Y;

                int relLeft = System.Math.Max(0, safe.Position.X - winPos.X);
                int relTop = System.Math.Max(0, safe.Position.Y - winPos.Y);
                int relRight = System.Math.Max(0, (winPos.X + winSize.X) - (safe.Position.X + safe.Size.X));
                int relBottom = System.Math.Max(0, (winPos.Y + winSize.Y) - (safe.Position.Y + safe.Size.Y));

                left = System.Math.Clamp((int)Mathf.Round(relLeft * sx), 0, 80);
                top = System.Math.Clamp((int)Mathf.Round(relTop * sy), 0, 48);
                right = System.Math.Clamp((int)Mathf.Round(relRight * sx), 0, 80);
                bottom = System.Math.Clamp((int)Mathf.Round(relBottom * sy), 0, 48);
            }
        }

        if (_simulate20x9)
        {
            int simPad = (int)SimulatedSideMarginPx;
            left = System.Math.Max(left, simPad);
            right = System.Math.Max(right, simPad);
        }

        _simMarginLeft = _simulate20x9 ? left : 0;
        _simMarginRight = _simulate20x9 ? right : 0;

        AddThemeConstantOverride("margin_left", left);
        AddThemeConstantOverride("margin_top", top);
        AddThemeConstantOverride("margin_right", right);
        AddThemeConstantOverride("margin_bottom", bottom);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_simulate20x9) return;
        var sz = Size;
        if (_simMarginLeft > 0)
        {
            DrawRect(new Rect2(0, 0, _simMarginLeft, sz.Y), GuideFill);
            DrawLine(new Vector2(_simMarginLeft, 0), new Vector2(_simMarginLeft, sz.Y), GuideLine, 1f);
        }
        if (_simMarginRight > 0)
        {
            DrawRect(new Rect2(sz.X - _simMarginRight, 0, _simMarginRight, sz.Y), GuideFill);
            DrawLine(new Vector2(sz.X - _simMarginRight, 0), new Vector2(sz.X - _simMarginRight, sz.Y), GuideLine, 1f);
        }
    }
}
