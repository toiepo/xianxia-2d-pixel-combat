using CoreSimulation.Data;
using CoreSimulation.Simulation;
using GameClient.Audio;
using GameClient.Rendering;
using GameClient.Session;
using GameClient.Stage;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Arcade Live-Stage Xianxia Main Menu (480x270, left-aligned ribbon layout)
/// with live sword_cultivator_01 vs thunder_spear_01 diorama, horizontal gradient scrim,
/// Serif Vietnamese title, animated focus bar, dynamic description footer, and SafeArea support.
/// </summary>
public partial class MainMenuController : Node2D
{
    private const string BattleScenePath = "res://Scenes/BattleGreybox.tscn";

    private static readonly Color TitleGold = new(0.89f, 0.77f, 0.43f, 1.0f);    // #E3C46D (<= 0.90)
    private static readonly Color AccentGold = new(0.88f, 0.71f, 0.32f, 1.0f);   // #E0B652 (<= 0.90)
    private static readonly Color SubBlue = new(0.68f, 0.78f, 0.86f, 1.0f);      // #ADC8DC (<= 0.90)
    private static readonly Color DescColor = new(0.76f, 0.84f, 0.88f, 1.0f);
    private static readonly Color HintColor = new(0.60f, 0.69f, 0.76f, 1.0f);

    private CloudPavilionStage _stage = null!;
    private MenuDioramaView _diorama = null!;
    private Camera2D _camera = null!;
    private VfxQualityController _vfxQuality = null!;
    private SafeAreaContainer _safeArea = null!;
    private VBoxContainer _leftColumn = null!;
    private VBoxContainer _mainPanel = null!;
    private VBoxContainer _aiSubPanel = null!;
    private CharacterSelectPanel _charSelectPanel = null!;
    private SettingsPanelView _settingsPanel = null!;
    private Label _descLabel = null!;
    private Label _hintLabel = null!;
    private Tween? _descTween;
    private float _camTime;

    private BattleMode _pendingMode = BattleMode.PvPLocal;
    private bool _pendingVsAi;
    private string _pendingAiDifficulty = "normal";
    private string _assetsRoot = "";

    private ArcadeMenuButton _btnBoss = null!;
    private ArcadeMenuButton _btnAiEasy = null!;
    private ArcadeMenuButton? _lastMainFocus;
    private bool _suppressMoveSfx;

    public override void _Ready()
    {
        _stage = GetNode<CloudPavilionStage>("CloudPavilionStage");
        _camera = GetNode<Camera2D>("MenuCamera");
        _vfxQuality = GetNode<VfxQualityController>("VfxQuality");

        var cfg = GameSessionConfig.GetOrCreateFallback();
        _vfxQuality.SetQuality(cfg.VfxHighQuality);
        cfg.ApplyAudioSettings();
        RenderingServer.SetDefaultClearColor(new Color(0.020f, 0.035f, 0.078f, 1.0f)); // #050914
        var audio = AudioManager.GetOrCreateFallback();
        audio.ClearCombatDucking();
        audio.SetPauseDuck(false);
        audio.PlayBgm("bgm_menu");

        var reg = new StringIdRegistry();
        _assetsRoot = AssetPathResolver.ResolveAssetsRoot();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(_assetsRoot, "Stages", "cloud_pavilion_01", "arena.json"), reg);
        if (arena.Success && arena.Value is not null)
            _stage.SetArena(arena.Value);
        _stage.SetCombatPlatformsVisible(false);
        _stage.SetSkyPresentation(mirrorHorizontal: true, offsetX: -42f);
        _stage.LoadStageAssets(Path.Combine(_assetsRoot, "Stages", "cloud_pavilion_01"));
        _stage.SyncCameraX(_camera.Position.X);

        _diorama = new MenuDioramaView();
        AddChild(_diorama);
        _diorama.Initialize(_assetsRoot, cfg.VfxHighQuality);

        BuildUi();
        _charSelectPanel.InitializeAssets(_assetsRoot);

        cfg.OpenModeSelectOnMenu = false;
        ShowMainPanel(_btnBoss);
        PlayEntranceAnimation();
    }

    public override void _Process(double delta)
    {
        _camTime += (float)delta;
        _camera.Position = new Vector2(Mathf.Round(Mathf.Sin(_camTime * 0.20f) * 16f), -110f);
        _stage.SyncCameraX(_camera.Position.X);
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
            return;

        if (key.Keycode == Key.F8 && AssetPathResolver.IsDevMode()) { _safeArea.ToggleSimulate20x9(); return; }
        if (key.Keycode == Key.F3)
        {
            _vfxQuality.ToggleQuality();
            _diorama.SetVfxHighQuality(_vfxQuality.IsHighQuality);
            var cfg = GameSessionConfig.GetOrCreateFallback();
            cfg.VfxHighQuality = _vfxQuality.IsHighQuality;
            cfg.SaveSettings();
            return;
        }
        if (_charSelectPanel.Visible)
        {
            _charSelectPanel.HandleKey(key.Keycode);
            return;
        }
        if (key.Keycode == Key.Escape)
        {
            if (_settingsPanel.Visible || _aiSubPanel.Visible)
            {
                AudioManager.GetOrCreateFallback().PlayUiCancel();
                ShowMainPanel(_lastMainFocus ?? _btnBoss);
            }
            return;
        }
        if (key.Keycode is Key.W or Key.Up) MoveFocus(-1);
        else if (key.Keycode is Key.S or Key.Down) MoveFocus(1);
        else if (key.Keycode is Key.J or Key.Space or Key.Enter)
        {
            if (GetViewport().GuiGetFocusOwner() is Button btn)
                btn.EmitSignal(Button.SignalName.Pressed);
        }
    }

    private void BuildUi()
    {
        var layer = new CanvasLayer();
        AddChild(layer);

        // Full-screen horizontal dark gradient scrim OUTSIDE SafeArea so aspect="expand" has zero hard edges.
        var scrimGrad = new Gradient();
        scrimGrad.Offsets = new[] { 0.0f, 0.34f, 0.58f, 1.0f };
        scrimGrad.Colors = new[]
        {
            new Color(0.024f, 0.043f, 0.086f, 0.82f), // #060B16
            new Color(0.024f, 0.043f, 0.086f, 0.62f),
            new Color(0.024f, 0.043f, 0.086f, 0.0f),
            new Color(0.024f, 0.043f, 0.086f, 0.0f)
        };
        var scrim = new TextureRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Texture = new GradientTexture2D
            {
                Gradient = scrimGrad,
                Width = 256,
                Height = 4,
                FillFrom = new Vector2(0f, 0.5f),
                FillTo = new Vector2(1f, 0.5f)
            }
        };
        scrim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(scrim);

        _safeArea = new SafeAreaContainer();
        layer.AddChild(_safeArea);

        var uiRoot = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        uiRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _safeArea.AddChild(uiRoot);

        // Left-aligned Title + Ribbon Menu Column
        _leftColumn = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _leftColumn.Position = new Vector2(16f, 14f);
        _leftColumn.CustomMinimumSize = new Vector2(204f, 0f);
        _leftColumn.AddThemeConstantOverride("separation", 6);
        uiRoot.AddChild(_leftColumn);

        BuildTitleBlock(_leftColumn);

        _mainPanel = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _mainPanel.AddThemeConstantOverride("separation", 2);
        _leftColumn.AddChild(_mainPanel);

        _btnBoss = AddArcadeButton(_mainPanel, "Boss Challenge",
            "Confront the Bloodblade Demon Lord across two Blood Moon phases.",
            () => OpenCharacterSelect(BattleMode.PvEBoss, false, "boss_phase_1"), isPrimary: true);
        AddArcadeButton(_mainPanel, "Versus CPU",
            "Fight a 1v1 duel against an AI opponent of your choice.",
            ShowAiPanel);
        AddArcadeButton(_mainPanel, "Local Versus",
            "Battle head-to-head with a second player on the same device.",
            () => OpenCharacterSelect(BattleMode.PvPLocal, false, "normal"));
        AddArcadeButton(_mainPanel, "Training",
            "Practice combos, inspect hitboxes (F1), and master Parry timing.",
            () => OpenCharacterSelect(BattleMode.Training, false, "normal"));

        var sep = new ColorRect
        {
            CustomMinimumSize = new Vector2(130f, 1f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            Color = new Color(AccentGold.R, AccentGold.G, AccentGold.B, 0.25f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var sepPad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        sepPad.AddThemeConstantOverride("margin_top", 3);
        sepPad.AddThemeConstantOverride("margin_bottom", 3);
        sepPad.AddThemeConstantOverride("margin_left", 4);
        sepPad.AddChild(sep);
        _mainPanel.AddChild(sepPad);

        AddArcadeButton(_mainPanel, "Settings",
            "Adjust BGM/SFX volume, visual quality, and controls.",
            ShowSettingsPanel);
        AddArcadeButton(_mainPanel, "Quit",
            "Exit the game.",
            () => GetTree().Quit(), confirmSound: false);

        // AI Difficulty Sub-panel (matching left-aligned ribbon style)
        _aiSubPanel = new VBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _aiSubPanel.AddThemeConstantOverride("separation", 3);
        _leftColumn.AddChild(_aiSubPanel);

        var aiTitle = new Label { Text = "SELECT AI DIFFICULTY" };
        aiTitle.AddThemeFontSizeOverride("font_size", 9);
        aiTitle.AddThemeColorOverride("font_color", TitleGold);
        aiTitle.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.04f, 0.08f));
        aiTitle.AddThemeConstantOverride("outline_size", 1);
        _aiSubPanel.AddChild(aiTitle);

        _btnAiEasy = AddArcadeButton(_aiSubPanel, "Easy",
            "Relaxed AI timing for learning moves and combos.",
            () => OpenCharacterSelect(BattleMode.PvPLocal, true, "easy"));
        AddArcadeButton(_aiSubPanel, "Normal",
            "Balanced offense and defense with standard combos.",
            () => OpenCharacterSelect(BattleMode.PvPLocal, true, "normal"));
        AddArcadeButton(_aiSubPanel, "Hard",
            "Aggressive AI with projectile parries and optimal Qi usage.",
            () => OpenCharacterSelect(BattleMode.PvPLocal, true, "hard"));
        AddArcadeButton(_aiSubPanel, "Back",
            "Return to the main menu.",
            () => { AudioManager.GetOrCreateFallback().PlayUiCancel(); ShowMainPanel(_lastMainFocus ?? _btnBoss); },
            confirmSound: false);

        // Centered Overlays (CharacterSelectPanel & SettingsPanelView)
        var overlayCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        overlayCenter.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        uiRoot.AddChild(overlayCenter);

        _charSelectPanel = new CharacterSelectPanel { Visible = false };
        _charSelectPanel.MatchConfirmed += LaunchBattleWithCharacters;
        _charSelectPanel.BackRequested += () => ShowMainPanel(_lastMainFocus ?? _btnBoss);
        overlayCenter.AddChild(_charSelectPanel);

        _settingsPanel = new SettingsPanelView { Visible = false };
        _settingsPanel.VfxQualityChanged += isHigh => { _vfxQuality.SetQuality(isHigh); _diorama.SetVfxHighQuality(isHigh); };
        _settingsPanel.SafeAreaToggled += on => _safeArea.SetSimulate20x9(on);
        _settingsPanel.BackRequested += () => { AudioManager.GetOrCreateFallback().PlayUiCancel(); ShowMainPanel(_lastMainFocus ?? _btnBoss); };
        overlayCenter.AddChild(_settingsPanel);

        BuildFooterBar(uiRoot);
    }

    private void BuildTitleBlock(VBoxContainer parent)
    {
        var box = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        box.AddThemeConstantOverride("separation", 2);
        parent.AddChild(box);

        Font titleFont = LoadTitleSerifFont();
        var title = new Label
        {
            Text = "IMMORTAL BLADE DUEL",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        title.AddThemeFontOverride("font", titleFont);
        title.AddThemeFontSizeOverride("font_size", 15);
        title.AddThemeColorOverride("font_color", TitleGold);
        title.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.03f, 0.06f));
        title.AddThemeConstantOverride("outline_size", 2);
        title.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, 0.85f));
        title.AddThemeConstantOverride("shadow_offset_x", 1);
        title.AddThemeConstantOverride("shadow_offset_y", 2);
        box.AddChild(title);

        var divider = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        divider.AddThemeConstantOverride("separation", 4);
        var lineL = new ColorRect
        {
            CustomMinimumSize = new Vector2(24f, 1f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            Color = new Color(AccentGold.R, AccentGold.G, AccentGold.B, 0.65f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var gem = new Label { Text = "◆", MouseFilter = Control.MouseFilterEnum.Ignore };
        gem.AddThemeFontSizeOverride("font_size", 6);
        gem.AddThemeColorOverride("font_color", AccentGold);
        var lineR = new ColorRect
        {
            CustomMinimumSize = new Vector2(24f, 1f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            Color = new Color(AccentGold.R, AccentGold.G, AccentGold.B, 0.45f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        divider.AddChild(lineL);
        divider.AddChild(gem);
        divider.AddChild(lineR);
        box.AddChild(divider);

        var sub = new Label { Text = "— Pinnacle of Sword Intent —", MouseFilter = Control.MouseFilterEnum.Ignore };
        sub.AddThemeFontSizeOverride("font_size", 8);
        sub.AddThemeColorOverride("font_color", SubBlue);
        sub.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.04f, 0.07f));
        sub.AddThemeConstantOverride("outline_size", 1);
        box.AddChild(sub);
    }

    private void BuildFooterBar(Control parent)
    {
        var bar = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        bar.OffsetTop = -19f;
        bar.OffsetBottom = 0f;
        bar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.016f, 0.031f, 0.071f, 0.76f), // #040812
            BorderColor = new Color(AccentGold.R, AccentGold.G, AccentGold.B, 0.30f),
            BorderWidthTop = 1,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 2,
            ContentMarginBottom = 2
        });
        parent.AddChild(bar);

        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        bar.AddChild(row);

        _descLabel = new Label
        {
            Text = "",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _descLabel.AddThemeFontSizeOverride("font_size", 7);
        _descLabel.AddThemeColorOverride("font_color", DescColor);
        row.AddChild(_descLabel);

        _hintLabel = new Label
        {
            Text = "[↑↓] Navigate  [Enter/J] Select  [Esc] Quit  v0.7",
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _hintLabel.AddThemeFontSizeOverride("font_size", 7);
        _hintLabel.AddThemeColorOverride("font_color", HintColor);
        row.AddChild(_hintLabel);
    }

    private ArcadeMenuButton AddArcadeButton(VBoxContainer parent, string label, string description, Action onPressed, bool isPrimary = false, bool confirmSound = true)
    {
        var btn = new ArcadeMenuButton(label, description, isPrimary);
        btn.FocusedChanged += OnButtonFocused;
        btn.Pressed += () =>
        {
            if (parent == _mainPanel) _lastMainFocus = btn;
            if (confirmSound) AudioManager.GetOrCreateFallback().PlayUiConfirm();
            onPressed();
        };
        parent.AddChild(btn);
        return btn;
    }

    private void OnButtonFocused(ArcadeMenuButton btn)
    {
        if (!_suppressMoveSfx)
            AudioManager.GetOrCreateFallback().PlayUiMove();

        _descTween?.Kill();
        _descLabel.Text = btn.Description;
        _descLabel.Modulate = new Color(1f, 1f, 1f, 0.35f);
        _descTween = CreateTween();
        _descTween.TweenProperty(_descLabel, "modulate:a", 1.0f, 0.12f);
    }

    private void PlayEntranceAnimation()
    {
        _leftColumn.Modulate = new Color(1f, 1f, 1f, 0f);
        _leftColumn.Position = new Vector2(4f, 14f);
        var tw = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(_leftColumn, "modulate:a", 1.0f, 0.35f);
        tw.TweenProperty(_leftColumn, "position:x", 16f, 0.35f);
    }

    private void OpenCharacterSelect(BattleMode mode, bool vsAi, string aiDifficulty)
    {
        _pendingMode = mode;
        _pendingVsAi = vsAi;
        _pendingAiDifficulty = aiDifficulty;
        _leftColumn.Visible = false;
        _settingsPanel.Visible = false;
        if (_hintLabel is not null) _hintLabel.Text = "[↑↓] Navigate  [Enter/J] Select  [Esc] Back  v0.7";
        _charSelectPanel.Open(mode, vsAi, aiDifficulty);
    }

    private void ShowMainPanel(ArcadeMenuButton focusTarget)
    {
        _leftColumn.Visible = true;
        _mainPanel.Visible = true;
        _aiSubPanel.Visible = false;
        _charSelectPanel.Visible = false;
        _settingsPanel.Visible = false;
        if (_hintLabel is not null) _hintLabel.Text = "[↑↓] Navigate  [Enter/J] Select  [Esc] Quit  v0.7";
        FocusSilent(focusTarget);
    }

    private void ShowAiPanel()
    {
        _leftColumn.Visible = true;
        _mainPanel.Visible = false;
        _aiSubPanel.Visible = true;
        _charSelectPanel.Visible = false;
        _settingsPanel.Visible = false;
        if (_hintLabel is not null) _hintLabel.Text = "[↑↓] Navigate  [Enter/J] Select  [Esc] Back  v0.7";
        FocusSilent(_btnAiEasy);
    }

    private void ShowSettingsPanel()
    {
        _leftColumn.Visible = false;
        _mainPanel.Visible = false;
        _aiSubPanel.Visible = false;
        _charSelectPanel.Visible = false;
        _settingsPanel.RefreshFromConfig();
        _settingsPanel.Visible = true;
        if (_hintLabel is not null) _hintLabel.Text = "[↑↓] Navigate  [Enter/J] Select  [Esc] Back  v0.7";
        _settingsPanel.FocusFirst();
    }

    private void FocusSilent(Control target)
    {
        _suppressMoveSfx = true;
        target.GrabFocus();
        _suppressMoveSfx = false;
    }

    private void LaunchBattleWithCharacters(string p1Id, string p2Id, string stageId)
    {
        var cfg = GameSessionConfig.GetOrCreateFallback();
        cfg.SelectedBattleMode = _pendingMode;
        cfg.VsAiEnabled = _pendingVsAi;
        cfg.AiDifficulty = _pendingAiDifficulty;
        cfg.P1CharacterId = p1Id;
        cfg.P2CharacterId = p2Id;
        cfg.StageId = stageId;
        GetTree().ChangeSceneToFile(BattleScenePath);
    }

    private void MoveFocus(int dir)
    {
        var container = _aiSubPanel.Visible ? _aiSubPanel : (_mainPanel.Visible ? _mainPanel : null);
        if (container is null) return;
        var buttons = new List<Button>();
        foreach (var child in container.GetChildren())
            if (child is Button b && b.Visible) buttons.Add(b);
        if (buttons.Count == 0) return;

        var focused = GetViewport().GuiGetFocusOwner() as Button;
        int idx = focused is not null ? buttons.IndexOf(focused) : -1;
        int next = idx < 0 ? 0 : (idx + dir + buttons.Count) % buttons.Count;
        buttons[next].GrabFocus(); // OnButtonFocused plays ui_move cleanly once
    }

    private Font LoadTitleSerifFont()
    {
        string customPath = Path.Combine(_assetsRoot, "Fonts", "title_serif.ttf");
        if (File.Exists(customPath))
        {
            var ff = new FontFile();
            if (ff.LoadDynamicFont(customPath) == Error.Ok) return ff;
        }
        return new SystemFont
        {
            FontNames = new[] { "Times New Roman", "Cambria", "Noto Serif", "Segoe UI", "serif" },
            SubpixelPositioning = TextServer.SubpixelPositioning.Disabled,
            FontWeight = 700
        };
    }
}
