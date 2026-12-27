using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Events;
using CoreSimulation.Simulation;
using GameClient.Animation;
using GameClient.Audio;
using GameClient.Cutscene;
using GameClient.Rendering;
using GameClient.Stage;
using GameClient.Vfx;
using Godot;

namespace GameClient;

/// <summary>
/// Wires the 60Hz CoreSimulation loop to Presentation: CloudPavilionStage, CharacterSpriteView (P1/P2),
/// FXManager/ObjectPool, CutsceneManager, AudioManager, VfxQualityController, and F1 debug overlay.
/// </summary>
public partial class BattleGreyboxController : Node2D
{
    private const double FixedDt = 1.0 / 60.0;

    private enum QuickTestMode : byte
    {
        PvPLocal = 0,
        AiEasy = 1,
        AiNormal = 2,
        AiHard = 3,
        BossPvE = 4,
        TrainingGuard = 5
    }

    private BattleSimulation? _sim;
    private GameStateSnapshot _savedSnapshot;
    private bool _hasSavedSnapshot;
    private readonly StringIdRegistry _registry = new();
    private AnimManifest? _animManifest;
    private Texture2D? _charSheet;
    private AiProfileCatalogData _aiProfiles = AiProfileCatalogData.Empty;
    private BossConfigData? _bossConfig;
    private QuickTestMode _testMode = QuickTestMode.PvPLocal;

    private InputRouterNode _inputRouter = null!;
    private CloudPavilionStage _stage = null!;
    private CharacterSpriteView _p1Sprite = null!;
    private CharacterSpriteView _p2Sprite = null!;
    private FXManager _fxManager = null!;
    private CutsceneManager _cutscene = null!;
    private AudioManager _audio = null!;
    private VfxQualityController _vfxQuality = null!;
    private GreyboxDebugRenderer _debugRenderer = null!;
    private ArenaCameraController _camera = null!;
    private ProgressBar _p1Hp = null!, _p1Qi = null!, _p1Guard = null!;
    private ProgressBar _p2Hp = null!, _p2Qi = null!, _p2Guard = null!;
    private Label _timerLabel = null!, _statusLabel = null!;

    private double _accumulator;
    private string _assetsRoot = "";
    private string _lastReloadMsg = "Loaded OK";

    public override void _Ready()
    {
        _inputRouter = GetNode<InputRouterNode>("InputRouter");
        _stage = GetNode<CloudPavilionStage>("CloudPavilionStage");
        _p1Sprite = GetNode<CharacterSpriteView>("P1Sprite");
        _p2Sprite = GetNode<CharacterSpriteView>("P2Sprite");
        _fxManager = GetNode<FXManager>("FXManager");
        _cutscene = GetNode<CutsceneManager>("CutsceneManager");
        _audio = GetNode<AudioManager>("AudioManager");
        _vfxQuality = GetNode<VfxQualityController>("VfxQuality");
        _debugRenderer = GetNode<GreyboxDebugRenderer>("GreyboxDebugRenderer");
        _camera = GetNode<ArenaCameraController>("ArenaCamera");
        _p1Hp = GetNode<ProgressBar>("HudLayer/P1HpBar");
        _p1Qi = GetNode<ProgressBar>("HudLayer/P1QiBar");
        _p1Guard = GetNode<ProgressBar>("HudLayer/P1GuardBar");
        _p2Hp = GetNode<ProgressBar>("HudLayer/P2HpBar");
        _p2Qi = GetNode<ProgressBar>("HudLayer/P2QiBar");
        _p2Guard = GetNode<ProgressBar>("HudLayer/P2GuardBar");
        _timerLabel = GetNode<Label>("HudLayer/TimerLabel");
        _statusLabel = GetNode<Label>("HudLayer/StatusLabel");

        ApplyHudBarStyles();

        _assetsRoot = ResolveAssetsRoot();
        _audio.LoadSfxFromDirectory(Path.Combine(_assetsRoot, "Audio", "sfx"));
        LoadInitialSimulation();
        _cutscene.StartPreMatchIntro();
        UpdateHud();
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
            return;

        if (_cutscene.IsBlockingSimulation && key.Keycode is Key.Space or Key.Enter or Key.J)
        {
            _cutscene.TrySkipIntro();
            return;
        }

        switch (key.Keycode)
        {
            case Key.F1: _debugRenderer.ToggleOverlay(); break;
            case Key.F2: _inputRouter.P2IsDummy = !_inputRouter.P2IsDummy; break;
            case Key.F3: _vfxQuality.ToggleQuality(); break;
            case Key.F4: CycleTestMode(); break;
            case Key.F5: TryHotReload(); break;
            case Key.F6 when _sim is not null:
                _savedSnapshot = _sim.SaveSnapshot();
                _hasSavedSnapshot = true;
                _lastReloadMsg = $"Snapshot saved (tick {_savedSnapshot.SimulationTick})";
                break;
            case Key.F7 when _sim is not null && _hasSavedSnapshot:
                _sim.LoadSnapshot(in _savedSnapshot);
                ResetPresentationState();
                SyncBossPalette();
                _lastReloadMsg = $"Snapshot loaded (tick {_sim.Tick})";
                break;
            case Key.R when _sim is not null:
                _sim.Reset();
                ResetPresentationState();
                SyncBossPalette();
                _cutscene.StartPreMatchIntro();
                _lastReloadMsg = "Match reset";
                break;
        }
        UpdateHud();
    }

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        float dt = (float)delta;

        // Only Pre-Match Intro pauses simulation; Ultimate Intro strictly mirrors SuperFreezeFrames > 0.
        if (!_cutscene.IsBlockingSimulation)
        {
            _accumulator += System.Math.Min(delta, 0.1);
            while (_accumulator >= FixedDt)
            {
                int nextTick = _sim.Tick + 1;
                var p1 = _inputRouter.SampleP1(nextTick);
                var p2 = _inputRouter.SampleP2(nextTick);
                _sim.StepWithAi(in p1, in p2, emitEvents: true);

                for (int ei = 0; ei < _sim.Events.Count; ei++)
                {
                    if (_sim.Events.Items[ei].Type == SimulationEventType.BossPhaseChanged)
                    {
                        SyncBossPalette();
                        _lastReloadMsg = "BOSS PHASE 2!";
                    }
                }

                _fxManager.ConsumeEvents(in _sim.Events, _registry, _p1Sprite, _p2Sprite, _camera);
                _audio.ConsumeEvents(in _sim.Events, _registry);
                _fxManager.TickAfterimages(in _sim.P1, in _sim.P2, _p1Sprite, _p2Sprite, _registry, _vfxQuality);
                _accumulator -= FixedDt;
            }
        }

        _cutscene.Tick(dt, _sim.SuperFreezeFrames, _camera);
        _p1Sprite.ApplySnapshot(in _sim.P1, _animManifest, dt, _sim.SuperFreezeFrames);
        _p2Sprite.ApplySnapshot(in _sim.P2, _animManifest, dt, _sim.SuperFreezeFrames);
        _fxManager.SyncProjectiles(ref _sim.Projectiles, _sim.ProjectileCatalog, dt);
        CoreSimulation.Math.FixedVec2? freezeFocus = null;
        if (_sim.SuperFreezeFrames > 0)
        {
            if (_sim.P1.SuperFreezeTriggered && _sim.P1.State == CoreSimulation.Combat.FighterStateId.Move)
                freezeFocus = _sim.P1.Position;
            else if (_sim.P2.SuperFreezeTriggered && _sim.P2.State == CoreSimulation.Combat.FighterStateId.Move)
                freezeFocus = _sim.P2.Position;
        }
        _camera.UpdateCamera(_sim.P1.Position, _sim.P2.Position, _sim.Arena.Bounds, dt, freezeFocus);
        _debugRenderer.SetSimulation(_sim);
        UpdateHud();
    }

    private void ResetPresentationState()
    {
        _fxManager.ResetAllPools();
        _p1Sprite.ResetEffects();
        _p2Sprite.ResetEffects();
        _camera.ResetEffects();
        _cutscene.ResetState();
    }

    private void LoadInitialSimulation()
    {
        var arena = JsonDataLoader.LoadArenaFromFile(GetArenaPath(), _registry);
        var stats = JsonDataLoader.LoadStatsFromFile(GetStatsPath(), _registry);
        var moves = JsonDataLoader.LoadMovesetFromFile(GetMovesetPath(), _registry);
        var projs = JsonDataLoader.LoadProjectilesFromFile(GetProjectilesPath(), _registry);
        var aiRes = AiAndBossJsonLoader.LoadAiProfilesFromFile(GetAiProfilesPath(), _registry);
        var bossRes = AiAndBossJsonLoader.LoadBossConfigFromFile(GetBossConfigPath(), _registry);

        if (!arena.Success || !stats.Success || !moves.Success || !projs.Success)
        {
            _lastReloadMsg = $"LOAD FAIL: {arena.Error ?? stats.Error ?? moves.Error ?? projs.Error}";
            GD.PushError(_lastReloadMsg);
            return;
        }

        if (aiRes.Success && aiRes.Value is not null) _aiProfiles = aiRes.Value;
        if (bossRes.Success && bossRes.Value is not null) _bossConfig = bossRes.Value;

        _sim = new BattleSimulation(arena.Value!, stats.Value!, moves.Value!, _registry, CombatMode.Pvp, projs.Value!);
        ApplyTestMode(_testMode, showIntro: false);
        _stage.SetArena(arena.Value!);
        _debugRenderer.SetSimulation(_sim);
        ReloadAnimationAssets(moves.Value!);
    }

    private void TryHotReload()
    {
        var arena = JsonDataLoader.LoadArenaFromFile(GetArenaPath(), _registry);
        var stats = JsonDataLoader.LoadStatsFromFile(GetStatsPath(), _registry);
        var moves = JsonDataLoader.LoadMovesetFromFile(GetMovesetPath(), _registry);
        var projs = JsonDataLoader.LoadProjectilesFromFile(GetProjectilesPath(), _registry);
        var aiRes = AiAndBossJsonLoader.LoadAiProfilesFromFile(GetAiProfilesPath(), _registry);
        var bossRes = AiAndBossJsonLoader.LoadBossConfigFromFile(GetBossConfigPath(), _registry);

        if (!arena.Success || !stats.Success || !moves.Success || !projs.Success)
        {
            _lastReloadMsg = $"RELOAD ERR (kept old): {arena.Error ?? stats.Error ?? moves.Error ?? projs.Error}";
            GD.PushWarning(_lastReloadMsg);
            return;
        }

        if (aiRes.Success && aiRes.Value is not null) _aiProfiles = aiRes.Value;
        if (bossRes.Success && bossRes.Value is not null) _bossConfig = bossRes.Value;

        if (_sim is null) _sim = new BattleSimulation(arena.Value!, stats.Value!, moves.Value!, _registry, CombatMode.Pvp, projs.Value!);
        else _sim.HotReload(arena.Value!, stats.Value!, moves.Value!, projs.Value!, _aiProfiles, _bossConfig);

        _stage.SetArena(arena.Value!);
        string animErr = ReloadAnimationAssets(moves.Value!);
        SyncBossPalette();
        _lastReloadMsg = string.IsNullOrEmpty(animErr) ? $"Hot-Reload OK (tick {_sim.Tick})" : $"Data OK, Anim ERR: {animErr}";
    }

    private void CycleTestMode()
    {
        if (_sim is null) return;
        _testMode = (QuickTestMode)(((int)_testMode + 1) % 6);
        ApplyTestMode(_testMode, showIntro: false);
        ResetPresentationState();
        _lastReloadMsg = $"Mode: {_testMode}";
    }

    private void ApplyTestMode(QuickTestMode mode, bool showIntro)
    {
        if (_sim is null) return;
        ushort p2Ai = 0;
        if (mode == QuickTestMode.AiEasy) _registry.TryGetId("easy", out p2Ai);
        else if (mode == QuickTestMode.AiNormal) _registry.TryGetId("normal", out p2Ai);
        else if (mode == QuickTestMode.AiHard) _registry.TryGetId("hard", out p2Ai);
        var battleMode = mode == QuickTestMode.BossPvE ? BattleMode.PvEBoss
            : mode == QuickTestMode.TrainingGuard ? BattleMode.Training
            : BattleMode.PvPLocal;
        var dummyMode = mode == QuickTestMode.TrainingGuard ? DummyMode.GuardAll : DummyMode.Stand;
        _sim.ConfigureMatch(battleMode, _aiProfiles, _bossConfig, p1AiProfileId: 0, p2AiProfileId: p2Ai,
            trainingDummyMode: dummyMode, enableRoundIntro: showIntro);
        SyncBossPalette();
    }

    private void SyncBossPalette()
    {
        if (_sim is null) return;
        if (_sim.Match.BattleMode == BattleMode.PvEBoss && _bossConfig is not null)
            _p2Sprite.ApplyPaletteOverride(_sim.Match.BossPhase >= 2 ? _bossConfig.Phase2Palette : _bossConfig.Phase1Palette);
        else
            _p2Sprite.RestoreDefaultP2Palette();
    }

    private string ReloadAnimationAssets(MovesetData moveset)
    {
        string charDir = Path.Combine(_assetsRoot, "Characters", "sword_cultivator_01");
        string sheetPath = Path.Combine(charDir, "visual_pack", "sword_cultivator_01.png");
        if (!File.Exists(sheetPath)) return "sprite sheet missing";

        var img = new Image();
        if (img.Load(sheetPath) != Error.Ok) return "failed to load PNG";
        var tex = ImageTexture.CreateFromImage(img);

        var (ok, manifest, err) = AnimManifestLoader.LoadFromFile(
            Path.Combine(charDir, "anim_manifest.json"), img.GetWidth(), moveset, _registry);
        if (!ok || manifest is null) return err ?? "manifest error";

        _charSheet = tex;
        _animManifest = manifest;
        _p1Sprite.ConfigureVisuals(_charSheet, _animManifest, isP2: false);
        _p2Sprite.ConfigureVisuals(_charSheet, _animManifest, isP2: true);
        return "";
    }

    private void ApplyHudBarStyles()
    {
        StyleBar(_p1Hp, new Color(0.18f, 0.82f, 0.56f), reverse: false);
        StyleBar(_p1Qi, new Color(0.22f, 0.65f, 0.90f), reverse: false);
        StyleBar(_p1Guard, new Color(0.90f, 0.78f, 0.28f), reverse: false);

        StyleBar(_p2Hp, new Color(0.88f, 0.30f, 0.22f), reverse: true);
        StyleBar(_p2Qi, new Color(0.22f, 0.65f, 0.90f), reverse: true);
        StyleBar(_p2Guard, new Color(0.90f, 0.78f, 0.28f), reverse: true);
    }

    private static void StyleBar(ProgressBar bar, Color fillColor, bool reverse)
    {
        var bg = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.10f, 0.14f, 0.92f),
            BorderColor = new Color(0.35f, 0.42f, 0.52f, 0.85f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1
        };
        var fill = new StyleBoxFlat { BgColor = fillColor };

        bar.AddThemeStyleboxOverride("background", bg);
        bar.AddThemeStyleboxOverride("fill", fill);
        bar.FillMode = (int)(reverse ? ProgressBar.FillModeEnum.EndToBegin : ProgressBar.FillModeEnum.BeginToEnd);
    }

    private void UpdateHud()
    {
        if (_sim is not null)
        {
            _p1Hp.MaxValue = _sim.P1.MaxHp; _p1Hp.Value = _sim.P1.Hp;
            _p1Qi.MaxValue = _sim.P1.MaxQi; _p1Qi.Value = _sim.P1.Qi;
            _p1Guard.MaxValue = _sim.P1.MaxGuard; _p1Guard.Value = _sim.P1.GuardHp.ToFloat();
            _p2Hp.MaxValue = _sim.P2.MaxHp; _p2Hp.Value = _sim.P2.Hp;
            _p2Qi.MaxValue = _sim.P2.MaxQi; _p2Qi.Value = _sim.P2.Qi;
            _p2Guard.MaxValue = _sim.P2.MaxGuard; _p2Guard.Value = _sim.P2.GuardHp.ToFloat();
            _timerLabel.Text = ((_sim.RoundTimerFrames + 59) / 60).ToString();
        }
        string q = _vfxQuality.IsHighQuality ? "HIGH" : "LOW";
        string dbg = _debugRenderer.OverlayEnabled ? "ON" : "OFF";
        string matchInfo = _sim is not null
            ? $"R{_sim.Match.RoundNumber}[{_sim.Match.P1RoundsWon}-{_sim.Match.P2RoundsWon}] {_sim.Match.Phase}" +
              (_sim.Match.BattleMode == BattleMode.PvEBoss ? $" BossP{_sim.Match.BossPhase}" : "")
            : "";
        _statusLabel.Text = $"F1 Dbg:{dbg} | F3:{q} | F4:{_testMode} | {matchInfo} | F5/R — {_lastReloadMsg}";
    }

    private string ResolveAssetsRoot() => Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "Assets"));
    private string GetArenaPath() => Path.Combine(_assetsRoot, "Stages", "cloud_pavilion_01", "arena.json");
    private string GetStatsPath() => Path.Combine(_assetsRoot, "Characters", "sword_cultivator_01", "stats.json");
    private string GetMovesetPath() => Path.Combine(_assetsRoot, "Characters", "sword_cultivator_01", "moveset.json");
    private string GetProjectilesPath() => Path.Combine(_assetsRoot, "Characters", "sword_cultivator_01", "projectiles.json");
    private string GetAiProfilesPath() => Path.Combine(_assetsRoot, "Data", "ai_profiles.json");
    private string GetBossConfigPath() => Path.Combine(_assetsRoot, "Characters", "boss_sword_demon_01", "boss_config.json");
}
