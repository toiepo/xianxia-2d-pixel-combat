using CoreSimulation.Events;
using CoreSimulation.Simulation;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Full BO3 Battle HUD inside SafeAreaContainer: names, trailing HP bars, Qi/Guard bars,
/// Round Pips (hidden in Training), 90s timer, Combo Counter, centered Banner, and Boss Phase 2 styling.
/// All UI colors stay <= 0.90 to avoid HDR Glow bloom.
/// </summary>
public partial class BattleHudController : Control
{
    private Label _p1Name = null!, _p2Name = null!;
    private ProgressBar _p1HpTrail = null!, _p1Hp = null!, _p1Qi = null!, _p1Guard = null!;
    private ProgressBar _p2HpTrail = null!, _p2Hp = null!, _p2Qi = null!, _p2Guard = null!;
    private Label _p1UltBadge = null!, _p2UltBadge = null!;
    private SkillCooldownBarView _p1SkillBar = null!, _p2SkillBar = null!;
    private HBoxContainer _p1PipsRow = null!, _p2PipsRow = null!;
    private readonly Panel[] _p1Pips = new Panel[2];
    private readonly Panel[] _p2Pips = new Panel[2];
    private Label _timerLabel = null!;
    private Label _bannerLabel = null!;
    private Label _p1ComboLabel = null!, _p2ComboLabel = null!;
    private Label _debugLine = null!;

    private float _p1TrailVal = 1000f, _p2TrailVal = 1000f;
    private float _p1TrailHold, _p2TrailHold;
    private int _lastP1Hp = 1000, _lastP2Hp = 1000;
    private int _p1ComboDamage, _p2ComboDamage;
    private int _p1LastCombo, _p2LastCombo;
    private float _bannerTimer;
    private float _bannerDuration = 1f;
    private bool _bossPhase2Styled;

    private static readonly StyleBoxFlat PipEmpty = MakeBox(new Color(0.10f, 0.14f, 0.18f, 0.90f), new Color(0.45f, 0.52f, 0.60f, 0.85f));
    private static readonly StyleBoxFlat PipFilled = MakeBox(new Color(0.88f, 0.72f, 0.25f, 0.95f), new Color(0.90f, 0.86f, 0.55f, 0.95f));
    private static readonly StyleBoxFlat FillP1Hp = new() { BgColor = new Color(0.18f, 0.80f, 0.54f) };
    private static readonly StyleBoxFlat FillP2HpNormal = new() { BgColor = new Color(0.86f, 0.30f, 0.22f) };
    private static readonly StyleBoxFlat FillP2HpBossP2 = new() { BgColor = new Color(0.88f, 0.18f, 0.40f) };
    private static readonly StyleBoxFlat FillQiNormal = new() { BgColor = new Color(0.22f, 0.62f, 0.86f) };
    private static readonly StyleBoxFlat FillQiFull = new() { BgColor = new Color(0.55f, 0.85f, 0.90f) };
    private StyleBoxFlat _p1QiStyle = FillQiNormal;
    private StyleBoxFlat _p2QiStyle = FillQiNormal;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;

        var topMargin = new VBoxContainer();
        topMargin.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        topMargin.AddThemeConstantOverride("separation", 2);
        topMargin.OffsetLeft = 6;
        topMargin.OffsetRight = -6;
        topMargin.OffsetTop = 3;
        topMargin.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(topMargin);

        var barRow = new HBoxContainer();
        barRow.AddThemeConstantOverride("separation", 6);
        barRow.MouseFilter = MouseFilterEnum.Ignore;
        topMargin.AddChild(barRow);

        // P1 Side
        var p1Col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        p1Col.AddThemeConstantOverride("separation", 1);
        barRow.AddChild(p1Col);
        var p1Top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        p1Col.AddChild(p1Top);
        _p1Name = MakeSmallLabel("AZURE SWORDSMAN", new Color(0.65f, 0.88f, 0.82f), HorizontalAlignment.Left);
        _p1Name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        p1Top.AddChild(_p1Name);
        _p1PipsRow = BuildPips(_p1Pips);
        p1Top.AddChild(_p1PipsRow);
        (_p1HpTrail, _p1Hp) = BuildTrailingHpBar(FillP1Hp, reverse: false);
        p1Col.AddChild(_p1HpTrail.GetParent());
        var p1Sub = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        p1Sub.AddThemeConstantOverride("separation", 4);
        p1Col.AddChild(p1Sub);
        _p1Qi = BuildMiniBar(FillQiNormal, 5, reverse: false);
        _p1Qi.CustomMinimumSize = new Vector2(96, 5);
        p1Sub.AddChild(_p1Qi);
        _p1UltBadge = MakeSmallLabel("MAX QI", new Color(0.88f, 0.82f, 0.40f), HorizontalAlignment.Left);
        _p1UltBadge.Visible = false;
        p1Sub.AddChild(_p1UltBadge);
        _p1Guard = BuildMiniBar(new StyleBoxFlat { BgColor = new Color(0.86f, 0.74f, 0.26f) }, 3, reverse: false);
        _p1Guard.CustomMinimumSize = new Vector2(82, 3);
        _p1Guard.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        p1Col.AddChild(_p1Guard);
        _p1SkillBar = new SkillCooldownBarView(isP2: false);
        p1Col.AddChild(_p1SkillBar);

        // Center Timer
        var timerBox = new PanelContainer { CustomMinimumSize = new Vector2(36, 26), SizeFlagsVertical = SizeFlags.ShrinkBegin };
        timerBox.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.06f, 0.09f, 0.13f, 0.90f), new Color(0.70f, 0.58f, 0.28f, 0.88f)));
        barRow.AddChild(timerBox);
        _timerLabel = new Label { Text = "90", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _timerLabel.AddThemeFontSizeOverride("font_size", 13);
        _timerLabel.AddThemeColorOverride("font_color", new Color(0.90f, 0.86f, 0.72f));
        timerBox.AddChild(_timerLabel);

        // P2 Side
        var p2Col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        p2Col.AddThemeConstantOverride("separation", 1);
        barRow.AddChild(p2Col);
        var p2Top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        p2Col.AddChild(p2Top);
        _p2PipsRow = BuildPips(_p2Pips);
        p2Top.AddChild(_p2PipsRow);
        _p2Name = MakeSmallLabel("OPPONENT", new Color(0.88f, 0.65f, 0.60f), HorizontalAlignment.Right);
        _p2Name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        p2Top.AddChild(_p2Name);
        (_p2HpTrail, _p2Hp) = BuildTrailingHpBar(FillP2HpNormal, reverse: true);
        p2Col.AddChild(_p2HpTrail.GetParent());
        var p2Sub = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = MouseFilterEnum.Ignore };
        p2Sub.AddThemeConstantOverride("separation", 4);
        p2Col.AddChild(p2Sub);
        _p2UltBadge = MakeSmallLabel("MAX QI", new Color(0.88f, 0.82f, 0.40f), HorizontalAlignment.Right);
        _p2UltBadge.Visible = false;
        p2Sub.AddChild(_p2UltBadge);
        _p2Qi = BuildMiniBar(FillQiNormal, 5, reverse: true);
        _p2Qi.CustomMinimumSize = new Vector2(96, 5);
        p2Sub.AddChild(_p2Qi);
        _p2Guard = BuildMiniBar(new StyleBoxFlat { BgColor = new Color(0.86f, 0.74f, 0.26f) }, 3, reverse: true);
        _p2Guard.CustomMinimumSize = new Vector2(82, 3);
        _p2Guard.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        p2Col.AddChild(_p2Guard);
        _p2SkillBar = new SkillCooldownBarView(isP2: true);
        p2Col.AddChild(_p2SkillBar);

        _debugLine = MakeSmallLabel("", new Color(0.76f, 0.82f, 0.86f), HorizontalAlignment.Left);
        _debugLine.AddThemeFontSizeOverride("font_size", 7);
        _debugLine.Visible = false;
        topMargin.AddChild(_debugLine);

        // Combo Counters
        _p1ComboLabel = MakeComboLabel(HorizontalAlignment.Left);
        _p1ComboLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterLeft);
        _p1ComboLabel.OffsetLeft = 10;
        _p1ComboLabel.OffsetRight = 130;
        _p1ComboLabel.OffsetTop = -28;
        _p1ComboLabel.OffsetBottom = 4;
        AddChild(_p1ComboLabel);

        _p2ComboLabel = MakeComboLabel(HorizontalAlignment.Right);
        _p2ComboLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterRight);
        _p2ComboLabel.OffsetLeft = -130;
        _p2ComboLabel.OffsetRight = -10;
        _p2ComboLabel.OffsetTop = -28;
        _p2ComboLabel.OffsetBottom = 4;
        AddChild(_p2ComboLabel);

        // Center Banner
        _bannerLabel = new Label
        {
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _bannerLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        _bannerLabel.OffsetLeft = -180;
        _bannerLabel.OffsetRight = 180;
        _bannerLabel.OffsetTop = -28;
        _bannerLabel.OffsetBottom = 18;
        _bannerLabel.AddThemeFontSizeOverride("font_size", 18);
        _bannerLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.06f, 0.09f));
        _bannerLabel.AddThemeConstantOverride("outline_size", 3);
        AddChild(_bannerLabel);
    }

    public void LoadSkillIcons(string assetsRoot, string p1CharId, string p2CharId)
    {
        _p1SkillBar?.LoadIcons(assetsRoot, p1CharId);
        _p2SkillBar?.LoadIcons(assetsRoot, p2CharId);
        ApplyCharacterColors(p1CharId, p2CharId);
    }

    private void ApplyCharacterColors(string p1CharId, string p2CharId)
    {
        var p1 = GameClient.Session.CharacterRoster.FindById(p1CharId);
        _p1Name?.AddThemeColorOverride("font_color", p1.AccentColor);
        _p1QiStyle = new StyleBoxFlat { BgColor = p1.QiBarColor };

        if (string.Equals(p2CharId, "boss_sword_demon_01", StringComparison.OrdinalIgnoreCase))
        {
            _p2QiStyle = new StyleBoxFlat { BgColor = GameClient.Session.CharacterRoster.Boss.QiBarColor };
        }
        else
        {
            var p2 = GameClient.Session.CharacterRoster.FindById(p2CharId);
            _p2Name?.AddThemeColorOverride("font_color", p2.AccentColor);
            _p2QiStyle = new StyleBoxFlat { BgColor = p2.QiBarColor };
        }
    }

    public void SyncImmediate(BattleSimulation sim)
    {
        _p1TrailVal = sim.P1.Hp;
        _p2TrailVal = sim.P2.Hp;
        _lastP1Hp = sim.P1.Hp;
        _lastP2Hp = sim.P2.Hp;
        _p1TrailHold = 0f;
        _p2TrailHold = 0f;
        _p1ComboDamage = 0;
        _p2ComboDamage = 0;
        _p1LastCombo = sim.P2.ComboCount;
        _p2LastCombo = sim.P1.ComboCount;
        _bannerTimer = 0f;
        _bannerLabel.Visible = false;
        ApplyBossPhaseStyle(sim.Match.BattleMode == BattleMode.PvEBoss && sim.Match.BossPhase >= 2);
        UpdateBars(sim);
    }

    public void ConsumeEvents(in SimulationEventBuffer events, BattleSimulation sim)
    {
        for (int i = 0; i < events.Count; i++)
        {
            ref readonly var ev = ref events.Items[i];
            switch (ev.Type)
            {
                case SimulationEventType.Hit:
                    if (ev.ActorIndex == 0) _p1ComboDamage += ev.Value;
                    else if (ev.ActorIndex == 1) _p2ComboDamage += ev.Value;
                    break;
                case SimulationEventType.RoundStart:
                    string rText = ev.Value >= 3 ? "FINAL ROUND — FIGHT!" : $"ROUND {ev.Value} — FIGHT!";
                    ShowBanner(rText, new Color(0.90f, 0.80f, 0.36f), 1.1f);
                    break;
                case SimulationEventType.Ko:
                    string koText = (sim.P1.Hp <= 0 && sim.P2.Hp <= 0) ? "DOUBLE K.O.!" : "K.O.!";
                    ShowBanner(koText, new Color(0.90f, 0.36f, 0.28f), 1.3f);
                    break;
                case SimulationEventType.RoundEnd:
                    if (sim.RoundTimerFrames <= 0)
                        ShowBanner("TIME OVER", new Color(0.88f, 0.72f, 0.32f), 1.2f);
                    break;
                case SimulationEventType.BossPhaseChanged:
                    ApplyBossPhaseStyle(true);
                    ShowBanner("PHASE II — BLOOD MOON", new Color(0.90f, 0.28f, 0.32f), 1.4f);
                    break;
            }
        }
    }

    public void SyncFromSimulation(BattleSimulation sim, float dt, bool showDebugLine, string debugText)
    {
        if (sim.P1.Hp < _lastP1Hp) _p1TrailHold = 0.35f;
        if (sim.P2.Hp < _lastP2Hp) _p2TrailHold = 0.35f;
        _lastP1Hp = sim.P1.Hp;
        _lastP2Hp = sim.P2.Hp;

        if (_p1TrailHold > 0f) _p1TrailHold -= dt;
        else _p1TrailVal = Mathf.MoveToward(_p1TrailVal, sim.P1.Hp, sim.P1.MaxHp * 0.55f * dt);

        if (_p2TrailHold > 0f) _p2TrailHold -= dt;
        else _p2TrailVal = Mathf.MoveToward(_p2TrailVal, sim.P2.Hp, sim.P2.MaxHp * 0.55f * dt);

        if (sim.P2.ComboCount == 0 && _p1LastCombo > 0) _p1ComboDamage = 0;
        if (sim.P1.ComboCount == 0 && _p2LastCombo > 0) _p2ComboDamage = 0;
        _p1LastCombo = sim.P2.ComboCount;
        _p2LastCombo = sim.P1.ComboCount;

        bool isBossP2 = sim.Match.BattleMode == BattleMode.PvEBoss && sim.Match.BossPhase >= 2;
        if (isBossP2 != _bossPhase2Styled)
            ApplyBossPhaseStyle(isBossP2);

        UpdateBars(sim);

        _p1ComboLabel.Visible = sim.P2.ComboCount >= 2;
        if (_p1ComboLabel.Visible) _p1ComboLabel.Text = $"{sim.P2.ComboCount} {(sim.P2.ComboCount == 1 ? "HIT" : "HITS")}\n{_p1ComboDamage} DMG";
        _p2ComboLabel.Visible = sim.P1.ComboCount >= 2;
        if (_p2ComboLabel.Visible) _p2ComboLabel.Text = $"{sim.P1.ComboCount} {(sim.P1.ComboCount == 1 ? "HIT" : "HITS")}\n{_p2ComboDamage} DMG";

        if (_bannerTimer > 0f)
        {
            _bannerTimer -= dt;
            float fade = Mathf.Clamp(_bannerTimer / System.Math.Max(0.2f, _bannerDuration * 0.35f), 0f, 1f);
            var mod = _bannerLabel.Modulate;
            mod.A = fade;
            _bannerLabel.Modulate = mod;
            if (_bannerTimer <= 0f) _bannerLabel.Visible = false;
        }

        _debugLine.Visible = showDebugLine;
        if (showDebugLine) _debugLine.Text = debugText;
    }

    public void ShowBanner(string text, Color color, float duration)
    {
        _bannerLabel.Text = text;
        _bannerLabel.AddThemeColorOverride("font_color", color);
        _bannerLabel.Modulate = new Color(1f, 1f, 1f, 1f);
        _bannerLabel.Visible = true;
        _bannerDuration = duration;
        _bannerTimer = duration;
    }

    private void UpdateBars(BattleSimulation sim)
    {
        bool isTraining = sim.Match.BattleMode == BattleMode.Training;
        _p1PipsRow.Visible = !isTraining;
        _p2PipsRow.Visible = !isTraining;

        _p1Name.Text = sim.Stats.DisplayName.ToUpperInvariant();
        string p2CharName = sim.P2Stats.DisplayName.ToUpperInvariant();
        _p2Name.Text = sim.Match.BattleMode == BattleMode.PvEBoss
            ? (sim.Match.BossPhase >= 2 ? "BLOODBLADE LORD [P2]" : "BLOODBLADE LORD")
            : (isTraining ? $"{p2CharName} (DUMMY)" : (sim.P2AiEnabled ? $"{p2CharName} (AI)" : $"{p2CharName} (P2)"));

        _p1Hp.MaxValue = sim.P1.MaxHp; _p1Hp.Value = sim.P1.Hp;
        _p1HpTrail.MaxValue = sim.P1.MaxHp; _p1HpTrail.Value = _p1TrailVal;
        _p1Qi.MaxValue = sim.P1.MaxQi; _p1Qi.Value = sim.P1.Qi;
        _p1Qi.AddThemeStyleboxOverride("fill", sim.P1.Qi >= sim.P1.MaxQi ? FillQiFull : _p1QiStyle);
        _p1UltBadge.Visible = sim.P1.Qi >= sim.P1.MaxQi;
        _p1Guard.MaxValue = sim.P1.MaxGuard; _p1Guard.Value = sim.P1.GuardHp.ToFloat();
        _p1SkillBar.Sync(sim, 0);

        _p2Hp.MaxValue = sim.P2.MaxHp; _p2Hp.Value = sim.P2.Hp;
        _p2HpTrail.MaxValue = sim.P2.MaxHp; _p2HpTrail.Value = _p2TrailVal;
        _p2Qi.MaxValue = sim.P2.MaxQi; _p2Qi.Value = sim.P2.Qi;
        _p2Qi.AddThemeStyleboxOverride("fill", sim.P2.Qi >= sim.P2.MaxQi ? FillQiFull : _p2QiStyle);
        _p2UltBadge.Visible = sim.P2.Qi >= sim.P2.MaxQi;
        _p2Guard.MaxValue = sim.P2.MaxGuard; _p2Guard.Value = sim.P2.GuardHp.ToFloat();
        _p2SkillBar.Sync(sim, 1);

        for (int i = 0; i < 2; i++)
        {
            _p1Pips[i].AddThemeStyleboxOverride("panel", i < sim.Match.P1RoundsWon ? PipFilled : PipEmpty);
            _p2Pips[i].AddThemeStyleboxOverride("panel", i < sim.Match.P2RoundsWon ? PipFilled : PipEmpty);
        }

        _timerLabel.Text = isTraining ? "∞" : ((sim.RoundTimerFrames + 59) / 60).ToString();
    }

    private void ApplyBossPhaseStyle(bool isPhase2)
    {
        _bossPhase2Styled = isPhase2;
        _p2Hp.AddThemeStyleboxOverride("fill", isPhase2 ? FillP2HpBossP2 : FillP2HpNormal);
        _p2Name.AddThemeColorOverride("font_color", isPhase2 ? new Color(0.90f, 0.42f, 0.45f) : new Color(0.88f, 0.65f, 0.60f));
    }

    private static (ProgressBar Trail, ProgressBar Main) BuildTrailingHpBar(StyleBoxFlat fillStyle, bool reverse)
    {
        var host = new Control { CustomMinimumSize = new Vector2(0, 10), MouseFilter = MouseFilterEnum.Ignore };
        var fillMode = (int)(reverse ? ProgressBar.FillModeEnum.EndToBegin : ProgressBar.FillModeEnum.BeginToEnd);

        var trail = new ProgressBar { ShowPercentage = false, FillMode = fillMode, MouseFilter = MouseFilterEnum.Ignore };
        trail.SetAnchorsPreset(LayoutPreset.FullRect);
        trail.AddThemeStyleboxOverride("background", MakeBox(new Color(0.05f, 0.08f, 0.13f, 0.96f), new Color(0.58f, 0.66f, 0.76f, 0.94f)));
        trail.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.75f, 0.18f, 0.16f) });
        host.AddChild(trail);

        var main = new ProgressBar { ShowPercentage = false, FillMode = fillMode, MouseFilter = MouseFilterEnum.Ignore };
        main.SetAnchorsPreset(LayoutPreset.FullRect);
        main.AddThemeStyleboxOverride("background", new StyleBoxEmpty());
        main.AddThemeStyleboxOverride("fill", fillStyle);
        host.AddChild(main);

        return (trail, main);
    }

    private static ProgressBar BuildMiniBar(StyleBoxFlat fillStyle, int height, bool reverse)
    {
        var bar = new ProgressBar
        {
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, height),
            FillMode = (int)(reverse ? ProgressBar.FillModeEnum.EndToBegin : ProgressBar.FillModeEnum.BeginToEnd),
            MouseFilter = MouseFilterEnum.Ignore
        };
        bar.AddThemeStyleboxOverride("background", MakeBox(new Color(0.05f, 0.08f, 0.13f, 0.96f), new Color(0.46f, 0.58f, 0.68f, 0.90f)));
        bar.AddThemeStyleboxOverride("fill", fillStyle);
        return bar;
    }

    private static HBoxContainer BuildPips(Panel[] arr)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 3);
        for (int i = 0; i < arr.Length; i++)
        {
            var p = new Panel { CustomMinimumSize = new Vector2(8, 8), MouseFilter = MouseFilterEnum.Ignore };
            p.AddThemeStyleboxOverride("panel", PipEmpty);
            arr[i] = p;
            row.AddChild(p);
        }
        return row;
    }

    private static Label MakeSmallLabel(string text, Color color, HorizontalAlignment align)
    {
        var l = new Label { Text = text, HorizontalAlignment = align, CustomMinimumSize = new Vector2(0, 11), MouseFilter = MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", 8);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private static Label MakeComboLabel(HorizontalAlignment align)
    {
        var l = new Label { Text = "", HorizontalAlignment = align, Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", 11);
        l.AddThemeColorOverride("font_color", new Color(0.90f, 0.78f, 0.34f));
        l.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.06f, 0.09f));
        l.AddThemeConstantOverride("outline_size", 2);
        return l;
    }

    private static StyleBoxFlat MakeBox(Color bg, Color border) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1
    };
}
