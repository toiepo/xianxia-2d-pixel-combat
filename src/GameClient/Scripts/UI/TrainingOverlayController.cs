using CoreSimulation.Events;
using CoreSimulation.Input;
using CoreSimulation.Simulation;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Training Room overlay (active only when BattleMode == Training):
/// InputHistoryView (left), compact stats readout (top-left), and Tab-toggled quick control panel.
/// </summary>
public partial class TrainingOverlayController : Control
{
    public event Action<DummyMode, string>? DummyModeSelected;
    public event Action<bool>? AutoRegenToggled;
    public event Action<bool>? AlwaysMaxQiToggled;
    public event Action? HitboxToggleRequested;
    public event Action<TrainingResetPreset>? PositionResetRequested;

    public bool IsMenuOpen => _menuPanel.Visible;

    private InputHistoryView _history = null!;
    private Label _statsLabel = null!;
    private PanelContainer _menuPanel = null!;
    private Button _regenBtn = null!;
    private Button _maxQiBtn = null!;
    private Button _hitboxBtn = null!;
    private Button _firstMenuBtn = null!;

    private int _lastHitDamage;
    private int _comboDamage;
    private int _maxCombo;
    private int _lastP2Combo;
    private bool _autoRegen = true;
    private bool _alwaysMaxQi;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;

        var leftCol = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        leftCol.AddThemeConstantOverride("separation", 3);
        leftCol.Position = new Vector2(6, 62);
        AddChild(leftCol);

        var statsPanel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        statsPanel.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.04f, 0.07f, 0.10f, 0.78f), new Color(0.42f, 0.56f, 0.62f, 0.75f)));
        leftCol.AddChild(statsPanel);

        _statsLabel = new Label { Text = "Training [Tab: Menu]", MouseFilter = MouseFilterEnum.Ignore };
        _statsLabel.AddThemeFontSizeOverride("font_size", 7);
        _statsLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.90f));
        statsPanel.AddChild(_statsLabel);

        _history = new InputHistoryView();
        leftCol.AddChild(_history);

        var center = new CenterContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        _menuPanel = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(236, 0) };
        _menuPanel.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.05f, 0.08f, 0.12f, 0.94f), new Color(0.72f, 0.60f, 0.30f, 0.88f)));
        center.AddChild(_menuPanel);

        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 3);
        _menuPanel.AddChild(v);

        var title = new Label { Text = "TRAINING MODE (Tab / Esc to close)", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 9);
        title.AddThemeColorOverride("font_color", new Color(0.88f, 0.78f, 0.42f));
        v.AddChild(title);

        var dummyRow1 = MakeRow(v);
        _firstMenuBtn = AddSmallBtn(dummyRow1, "Stand", () => DummyModeSelected?.Invoke(DummyMode.Stand, ""));
        AddSmallBtn(dummyRow1, "Guard All", () => DummyModeSelected?.Invoke(DummyMode.GuardAll, ""));
        AddSmallBtn(dummyRow1, "Auto-Guard", () => DummyModeSelected?.Invoke(DummyMode.GuardAfterFirstHit, ""));

        var dummyRow2 = MakeRow(v);
        AddSmallBtn(dummyRow2, "Counter", () => DummyModeSelected?.Invoke(DummyMode.CounterAttack, ""));
        AddSmallBtn(dummyRow2, "CPU Easy", () => DummyModeSelected?.Invoke(DummyMode.AiControlled, "easy"));
        AddSmallBtn(dummyRow2, "CPU Normal", () => DummyModeSelected?.Invoke(DummyMode.AiControlled, "normal"));
        AddSmallBtn(dummyRow2, "CPU Hard", () => DummyModeSelected?.Invoke(DummyMode.AiControlled, "hard"));

        var toggleRow = MakeRow(v);
        _regenBtn = AddSmallBtn(toggleRow, "Auto-Regen: ON", () =>
        {
            _autoRegen = !_autoRegen;
            RefreshToggleLabels(hitboxOn: false, updateHitbox: false);
            AutoRegenToggled?.Invoke(_autoRegen);
        });
        _maxQiBtn = AddSmallBtn(toggleRow, "Infinite Qi: OFF", () =>
        {
            _alwaysMaxQi = !_alwaysMaxQi;
            RefreshToggleLabels(hitboxOn: false, updateHitbox: false);
            AlwaysMaxQiToggled?.Invoke(_alwaysMaxQi);
        });
        _hitboxBtn = AddSmallBtn(toggleRow, "Hitboxes (F1)", () => HitboxToggleRequested?.Invoke());

        var resetRow = MakeRow(v);
        AddSmallBtn(resetRow, "Center", () => PositionResetRequested?.Invoke(TrainingResetPreset.Center));
        AddSmallBtn(resetRow, "Left Corner", () => PositionResetRequested?.Invoke(TrainingResetPreset.LeftCorner));
        AddSmallBtn(resetRow, "Right Corner", () => PositionResetRequested?.Invoke(TrainingResetPreset.RightCorner));

        AddSmallBtn(v, "Close", () => { GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiCancel(); CloseMenu(); });
    }

    public void ToggleMenu()
    {
        if (_menuPanel.Visible)
        {
            GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiCancel();
            CloseMenu();
        }
        else
        {
            GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiConfirm();
            _menuPanel.Visible = true;
            _firstMenuBtn?.GrabFocus();
        }
    }

    public void CloseMenu() => _menuPanel.Visible = false;

    public void ResetStats()
    {
        _lastHitDamage = 0;
        _comboDamage = 0;
        _maxCombo = 0;
        _lastP2Combo = 0;
        _history?.Clear();
    }

    public void RecordInput(in InputFrame p1Input) => _history?.Record(in p1Input);

    public void ConsumeEvents(in SimulationEventBuffer events)
    {
        for (int i = 0; i < events.Count; i++)
        {
            ref readonly var ev = ref events.Items[i];
            if (ev.Type == SimulationEventType.Hit && ev.ActorIndex == 0)
            {
                _lastHitDamage = ev.Value;
                _comboDamage += ev.Value;
            }
        }
    }

    public void SyncStats(BattleSimulation sim, bool hitboxOn)
    {
        if (sim.P2.ComboCount > _maxCombo) _maxCombo = sim.P2.ComboCount;
        if (sim.P2.ComboCount == 0 && _lastP2Combo > 0) _comboDamage = 0;
        _lastP2Combo = sim.P2.ComboCount;

        int adv = sim.GetFrameAdvantage();
        string advStr = adv >= 0 ? $"+{adv}f" : $"{adv}f";
        _statsLabel.Text =
            $"Last:{_lastHitDamage} | Combo:{_comboDamage} | Max:{_maxCombo}\n" +
            $"P1:{sim.P1.State} f:{sim.P1.StateFrame} | Adv:{advStr}\n" +
            $"[Tab] Options  [R] Reset";
        RefreshToggleLabels(hitboxOn, updateHitbox: true);
    }

    public void SyncFlagsFromSim(BattleSimulation sim)
    {
        _autoRegen = sim.TrainingAutoRegen;
        _alwaysMaxQi = sim.TrainingAlwaysMaxQi;
        RefreshToggleLabels(hitboxOn: false, updateHitbox: false);
    }

    private void RefreshToggleLabels(bool hitboxOn, bool updateHitbox)
    {
        _regenBtn.Text = $"Auto-Regen: {(_autoRegen ? "ON" : "OFF")}";
        _maxQiBtn.Text = $"Infinite Qi: {(_alwaysMaxQi ? "ON" : "OFF")}";
        if (updateHitbox)
            _hitboxBtn.Text = $"Hitboxes: {(hitboxOn ? "ON" : "OFF")}";
    }

    private static HBoxContainer MakeRow(VBoxContainer parent)
    {
        var r = new HBoxContainer();
        r.AddThemeConstantOverride("separation", 3);
        parent.AddChild(r);
        return r;
    }

    private static Button AddSmallBtn(Container parent, string text, Action onPressed)
    {
        var b = new Button { Text = text, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 18), ClipText = false };
        b.AddThemeFontSizeOverride("font_size", 7);
        b.Pressed += () =>
        {
            if (text != "Close") GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiConfirm();
            onPressed();
        };
        parent.AddChild(b);
        return b;
    }

    private static StyleBoxFlat MakeBox(Color bg, Color border) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        ContentMarginLeft = 6,
        ContentMarginRight = 6,
        ContentMarginTop = 5,
        ContentMarginBottom = 5
    };
}
