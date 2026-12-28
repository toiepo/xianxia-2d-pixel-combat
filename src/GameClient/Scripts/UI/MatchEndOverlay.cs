using CoreSimulation.Simulation;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Shown when MatchPhase == MatchEnd: winner headline, BO3 score, match stats,
/// and Rematch / Mode Select / Main Menu actions.
/// </summary>
public partial class MatchEndOverlay : Control
{
    public event Action? RematchRequested;
    public event Action? ModeSelectRequested;
    public event Action? MainMenuRequested;

    private Label _titleLabel = null!;
    private Label _scoreLabel = null!;
    private Label _statsLabel = null!;
    private Button _btnRematch = null!;
    private VBoxContainer _btnBox = null!;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        Visible = false;

        var dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.05f, 0.64f) };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var center = new CenterContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(215, 0) };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.08f, 0.12f, 0.94f),
            BorderColor = new Color(0.76f, 0.64f, 0.30f, 0.90f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 9,
            ContentMarginBottom = 9
        });
        center.AddChild(card);

        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 5);
        card.AddChild(v);

        _titleLabel = new Label { Text = "CHIẾN THẮNG!", HorizontalAlignment = HorizontalAlignment.Center };
        _titleLabel.AddThemeFontSizeOverride("font_size", 15);
        _titleLabel.AddThemeColorOverride("font_color", new Color(0.90f, 0.80f, 0.36f));
        v.AddChild(_titleLabel);

        _scoreLabel = new Label { Text = "2 — 0", HorizontalAlignment = HorizontalAlignment.Center };
        _scoreLabel.AddThemeFontSizeOverride("font_size", 12);
        _scoreLabel.AddThemeColorOverride("font_color", new Color(0.86f, 0.90f, 0.90f));
        v.AddChild(_scoreLabel);

        _statsLabel = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
        _statsLabel.AddThemeFontSizeOverride("font_size", 8);
        _statsLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.84f, 0.86f));
        v.AddChild(_statsLabel);

        _btnBox = new VBoxContainer();
        _btnBox.AddThemeConstantOverride("separation", 3);
        v.AddChild(_btnBox);

        _btnRematch = AddBtn(_btnBox, "Đấu lại (Rematch)", () => RematchRequested?.Invoke());
        AddBtn(_btnBox, "Chọn lại chế độ", () => ModeSelectRequested?.Invoke());
        AddBtn(_btnBox, "Về Menu chính", () => MainMenuRequested?.Invoke());
    }

    public void ShowResult(BattleSimulation sim, int p1TotalDmg, int p2TotalDmg, int p1MaxCombo, int p2MaxCombo)
    {
        bool p1Won = sim.Match.MatchWinner == 0;
        bool isLocalPvp = sim.Match.BattleMode == BattleMode.PvPLocal && !sim.P2AiEnabled;
        _titleLabel.Text = isLocalPvp
            ? (p1Won ? "NGƯỜI CHƠI 1 THẮNG!" : "NGƯỜI CHƠI 2 THẮNG!")
            : (p1Won ? "CHIẾN THẮNG!" : "THẤT BẠI!");
        _titleLabel.AddThemeColorOverride("font_color", p1Won ? new Color(0.90f, 0.80f, 0.36f) : new Color(0.88f, 0.36f, 0.30f));

        _scoreLabel.Text = $"{sim.Match.P1RoundsWon} — {sim.Match.P2RoundsWon}";
        _statsLabel.Text =
            $"Sát thương P1: {p1TotalDmg}  |  Max Combo: {p1MaxCombo}\n" +
            $"Sát thương P2: {p2TotalDmg}  |  Max Combo: {p2MaxCombo}";

        Visible = true;
        _btnRematch.GrabFocus();
    }

    public void HideResult() => Visible = false;

    public void HandleNavKey(Key keycode)
    {
        if (!Visible) return;
        if (keycode is Key.W or Key.Up or Key.S or Key.Down)
        {
            var btns = new List<Button>();
            foreach (var c in _btnBox.GetChildren())
                if (c is Button b) btns.Add(b);
            if (btns.Count == 0) return;
            var focused = GetViewport().GuiGetFocusOwner() as Button;
            int idx = focused is not null ? btns.IndexOf(focused) : -1;
            int dir = keycode is Key.W or Key.Up ? -1 : 1;
            int next = (idx + dir + btns.Count) % btns.Count;
            if (next != idx) GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiMove();
            btns[next].GrabFocus();
        }
        else if (keycode is Key.Enter or Key.Space or Key.J)
        {
            if (GetViewport().GuiGetFocusOwner() is Button b)
                b.EmitSignal(Button.SignalName.Pressed);
        }
    }

    private static Button AddBtn(VBoxContainer parent, string text, Action onPressed)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(0, 20), ClipText = false };
        b.AddThemeFontSizeOverride("font_size", 9);
        b.Pressed += () =>
        {
            GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiConfirm();
            onPressed();
        };
        parent.AddChild(b);
        return b;
    }
}
