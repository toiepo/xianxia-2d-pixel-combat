using Godot;

namespace GameClient.UI;

/// <summary>
/// Esc Pause Menu overlay with Resume, Controls/Move List (7 moves), embedded SettingsPanelView,
/// Rematch, and Return to Main Menu. Supports both Mouse and Keyboard.
/// </summary>
public partial class PauseMenuOverlay : Control
{
    public event Action? ResumeRequested;
    public event Action? RematchRequested;
    public event Action? MainMenuRequested;
    public event Action<bool>? VfxQualityChanged;
    public event Action<bool>? SafeAreaToggled;

    private ColorRect _dim = null!;
    private PanelContainer _mainCard = null!;
    private PanelContainer _controlsCard = null!;
    private SettingsPanelView _settingsCard = null!;
    private Button _btnResume = null!;
    private Button _btnControlsBack = null!;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        Visible = false;

        _dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.05f, 0.62f) };
        _dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_dim);

        var center = new CenterContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        _mainCard = new PanelContainer { CustomMinimumSize = new Vector2(180, 0) };
        _mainCard.AddThemeStyleboxOverride("panel", MakeBox());
        center.AddChild(_mainCard);

        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 3);
        _mainCard.AddChild(v);

        var title = new Label { Text = "PAUSED", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 12);
        title.AddThemeColorOverride("font_color", new Color(0.88f, 0.78f, 0.42f));
        v.AddChild(title);

        _btnResume = AddBtn(v, "Resume", () => ResumeRequested?.Invoke());
        AddBtn(v, "Controls & Moves", ShowControls);
        AddBtn(v, "Settings", ShowSettings);
        AddBtn(v, "Restart Match", () => RematchRequested?.Invoke());
        AddBtn(v, "Main Menu", () => MainMenuRequested?.Invoke());

        // Controls / Move List subpanel
        _controlsCard = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(290, 0) };
        _controlsCard.AddThemeStyleboxOverride("panel", MakeBox());
        center.AddChild(_controlsCard);

        var cv = new VBoxContainer();
        cv.AddThemeConstantOverride("separation", 4);
        _controlsCard.AddChild(cv);

        var cTitle = new Label { Text = "CONTROLS & MOVES", HorizontalAlignment = HorizontalAlignment.Center };
        cTitle.AddThemeFontSizeOverride("font_size", 10);
        cTitle.AddThemeColorOverride("font_color", new Color(0.88f, 0.78f, 0.42f));
        cv.AddChild(cTitle);

        var info = new Label
        {
            Text =
                "P1: A/D Move | W/Space Jump (x2) | U Dash | I Guard/Parry\n" +
                "P2 (Local PvP): ←/→ Move | ↑ Jump | KP1..KP6 Attack/Skill/Guard/Ult\n" +
                "1. atk_1 (J)      — Quick horizontal strike\n" +
                "2. atk_2 (J→J)    — Follow-up combo strike\n" +
                "3. atk_3 (J→J→J)  — Combo finisher (launcher / slam)\n" +
                "4. air_atk_1      — Jump + J aerial diagonal strike\n" +
                "5. skill_1 (K)    — Ranged Qi Projectile (parry-reflectable)\n" +
                "6. skill_2 (L)    — Piercing Dash Strike (iFrame, launcher)\n" +
                "7. ult_cast (O)   — Ultimate Technique (requires 100 Qi)"
        };
        info.AddThemeFontSizeOverride("font_size", 7);
        info.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.90f));
        cv.AddChild(info);

        _btnControlsBack = AddBtn(cv, "Back", () => { GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiCancel(); ShowMain(); });

        // Shared Settings subpanel
        _settingsCard = new SettingsPanelView { Visible = false };
        _settingsCard.VfxQualityChanged += h => VfxQualityChanged?.Invoke(h);
        _settingsCard.SafeAreaToggled += s => SafeAreaToggled?.Invoke(s);
        _settingsCard.BackRequested += () => { GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiCancel(); ShowMain(); };
        center.AddChild(_settingsCard);
    }

    public void OpenPause()
    {
        Visible = true;
        ShowMain();
    }

    public void ClosePause() => Visible = false;

    public bool HandleEscape()
    {
        GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiCancel();
        if (_controlsCard.Visible || _settingsCard.Visible)
        {
            ShowMain();
            return true;
        }
        ResumeRequested?.Invoke();
        return true;
    }

    public void HandleNavKey(Key keycode)
    {
        if (!Visible) return;
        if (keycode is Key.W or Key.Up or Key.S or Key.Down)
        {
            if (!_mainCard.Visible) return;
            var btns = new List<Button>();
            foreach (var c in _mainCard.GetChild(0).GetChildren())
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

    private void ShowMain()
    {
        _mainCard.Visible = true;
        _controlsCard.Visible = false;
        _settingsCard.Visible = false;
        _btnResume.GrabFocus();
    }

    private void ShowControls()
    {
        _mainCard.Visible = false;
        _controlsCard.Visible = true;
        _settingsCard.Visible = false;
        _btnControlsBack.GrabFocus();
    }

    private void ShowSettings()
    {
        _mainCard.Visible = false;
        _controlsCard.Visible = false;
        _settingsCard.RefreshFromConfig();
        _settingsCard.Visible = true;
        _settingsCard.FocusFirst();
    }

    private static Button AddBtn(VBoxContainer parent, string text, Action onPressed)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(0, 19), ClipText = false };
        b.AddThemeFontSizeOverride("font_size", 8);
        b.Pressed += () =>
        {
            if (text != "Back") GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiConfirm();
            onPressed();
        };
        parent.AddChild(b);
        return b;
    }

    private static StyleBoxFlat MakeBox() => new()
    {
        BgColor = new Color(0.05f, 0.08f, 0.12f, 0.94f),
        BorderColor = new Color(0.72f, 0.60f, 0.30f, 0.88f),
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        ContentMarginLeft = 10,
        ContentMarginRight = 10,
        ContentMarginTop = 8,
        ContentMarginBottom = 8
    };
}
