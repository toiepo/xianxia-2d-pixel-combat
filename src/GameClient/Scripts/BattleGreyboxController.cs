using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Events;
using CoreSimulation.Input;
using CoreSimulation.Simulation;
using GameClient.Animation;
using GameClient.Audio;
using GameClient.Cutscene;
using GameClient.Rendering;
using GameClient.Session;
using GameClient.Stage;
using GameClient.UI;
using GameClient.Vfx;
using Godot;

namespace GameClient;

/// <summary>
/// Orchestrates 60Hz CoreSimulation, Presentation managers, BO3 BattleHudController,
/// TrainingOverlayController, PauseMenuOverlay, MatchEndOverlay, and SafeAreaContainer.
/// </summary>
public partial class BattleGreyboxController : Node2D
{
    private const double FixedDt = 1.0 / 60.0;
    private const int DebounceTicksOnEnter = 6;
    private const string MainMenuScenePath = "res://Scenes/MainMenu.tscn";

    private enum QuickTestMode : byte { PvPLocal = 0, AiEasy = 1, AiNormal = 2, AiHard = 3, BossPvE = 4, TrainingGuard = 5 }

    private BattleSimulation? _sim;
    private GameStateSnapshot _savedSnapshot;
    private bool _hasSavedSnapshot;
    private readonly StringIdRegistry _registry = new();
    private AnimManifest? _p1Manifest;
    private AnimManifest? _p2Manifest;
    private Texture2D? _p1Sheet;
    private Texture2D? _p2Sheet;
    private bool _p1UsesFallbackAtlas;
    private bool _p2UsesFallbackAtlas;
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

    private SafeAreaContainer _safeArea = null!;
    private BattleHudController _hud = null!;
    private TrainingOverlayController _trainingOverlay = null!;
    private PauseMenuOverlay _pauseOverlay = null!;
    private MatchEndOverlay _matchEndOverlay = null!;

    private double _accumulator;
    private string _assetsRoot = "";
    private string _lastReloadMsg = "Loaded OK";
    private int _inputConsumeTicks = DebounceTicksOnEnter;
    private int _p1TotalDmg, _p2TotalDmg, _p1MaxCombo, _p2MaxCombo;
    private bool _matchEndShown;
    private float _hudAlpha = 1f;
    private float _koSlowMoTimer;
    private ColorRect _koFlash = null!;

    public override void _Ready()
    {
        _inputRouter = GetNode<InputRouterNode>("InputRouter");
        _stage = GetNode<CloudPavilionStage>("CloudPavilionStage");
        _p1Sprite = GetNode<CharacterSpriteView>("P1Sprite");
        _p2Sprite = GetNode<CharacterSpriteView>("P2Sprite");
        _fxManager = GetNode<FXManager>("FXManager");
        _cutscene = GetNode<CutsceneManager>("CutsceneManager");
        _audio = AudioManager.GetOrCreateFallback();
        _vfxQuality = GetNode<VfxQualityController>("VfxQuality");
        _debugRenderer = GetNode<GreyboxDebugRenderer>("GreyboxDebugRenderer");
        _camera = GetNode<ArenaCameraController>("ArenaCamera");

        var cfg = GameSessionConfig.GetOrCreateFallback();
        _vfxQuality.SetQuality(cfg.VfxHighQuality);
        cfg.ApplyAudioSettings();

        BuildHudAndOverlays();

        _assetsRoot = ResolveAssetsRoot();
        _audio.ResetAllDucking();
        _audio.ReloadAssets(_assetsRoot);
        _fxManager.SetQuality(cfg.VfxHighQuality);
        _stage.SetVfxHighQuality(cfg.VfxHighQuality);
        _fxManager.LoadVfxAssets(_assetsRoot);
        LoadInitialSimulation(cfg);
        SyncBgmForCurrentMatch();
        if (_sim is not null)
        {
            _trainingOverlay.Visible = _sim.Match.BattleMode == BattleMode.Training;
            _hud.SyncImmediate(_sim);
            if (_sim.Match.BattleMode == BattleMode.PvEBoss)
            {
                _cutscene.StartPreMatchIntro(_sim.Arena.DisplayName);
                _hudAlpha = 0f;
                _hud.Visible = false;
                _hud.Modulate = new Color(1f, 1f, 1f, 0f);
            }
        }
    }

    private void BuildHudAndOverlays()
    {
        var hudLayer = GetNode<CanvasLayer>("HudLayer");
        _safeArea = new SafeAreaContainer();
        hudLayer.AddChild(_safeArea);

        _hud = new BattleHudController();
        _safeArea.AddChild(_hud);

        _trainingOverlay = new TrainingOverlayController { Visible = false };
        _trainingOverlay.DummyModeSelected += OnTrainingDummySelected;
        _trainingOverlay.AutoRegenToggled += on => { if (_sim is not null) _sim.TrainingAutoRegen = on; };
        _trainingOverlay.AlwaysMaxQiToggled += on => { if (_sim is not null) _sim.TrainingAlwaysMaxQi = on; };
        _trainingOverlay.HitboxToggleRequested += () => _debugRenderer.ToggleOverlay();
        _trainingOverlay.PositionResetRequested += OnTrainingPositionReset;
        _safeArea.AddChild(_trainingOverlay);

        _pauseOverlay = new PauseMenuOverlay();
        _pauseOverlay.ResumeRequested += ResumeFromPause;
        _pauseOverlay.RematchRequested += PerformRematch;
        _pauseOverlay.MainMenuRequested += () => ReturnToMenu(openModeSelect: false);
        _pauseOverlay.VfxQualityChanged += h => { _vfxQuality.SetQuality(h); _fxManager.SetQuality(h); _stage.SetVfxHighQuality(h); };
        _pauseOverlay.SafeAreaToggled += s => _safeArea.SetSimulate20x9(s);
        _safeArea.AddChild(_pauseOverlay);

        _matchEndOverlay = new MatchEndOverlay();
        _matchEndOverlay.RematchRequested += PerformRematch;
        _matchEndOverlay.ModeSelectRequested += () => ReturnToMenu(openModeSelect: true);
        _matchEndOverlay.MainMenuRequested += () => ReturnToMenu(openModeSelect: false);
        _safeArea.AddChild(_matchEndOverlay);

        _koFlash = new ColorRect
        {
            Color = new Color(1.0f, 0.96f, 0.88f, 0.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _koFlash.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hudLayer.AddChild(_koFlash);
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        bool devMode = AssetPathResolver.IsDevMode();
        bool isTraining = _sim?.Match.BattleMode == BattleMode.Training;
        if (key.Keycode == Key.F8 && devMode) { _safeArea.ToggleSimulate20x9(); return; }

        if (key.Keycode == Key.Escape)
        {
            if (_trainingOverlay.IsMenuOpen) { _audio.PlayUiCancel(); _trainingOverlay.CloseMenu(); return; }
            if (_pauseOverlay.Visible) { _pauseOverlay.HandleEscape(); return; }
            if (_matchEndOverlay.Visible || _sim?.Match.Phase == MatchPhase.MatchEnd) return;
            _pauseOverlay.OpenPause();
            return;
        }

        if (_pauseOverlay.Visible) { _pauseOverlay.HandleNavKey(key.Keycode); return; }
        if (_matchEndOverlay.Visible) { _matchEndOverlay.HandleNavKey(key.Keycode); return; }

        if (key.Keycode == Key.Tab && _sim?.Match.BattleMode == BattleMode.Training)
        {
            _trainingOverlay.ToggleMenu();
            return;
        }

        if (_cutscene.IsBlockingSimulation && _inputConsumeTicks <= 0 && key.Keycode is Key.Space or Key.Enter or Key.J)
        {
            _cutscene.TrySkipIntro();
            return;
        }

        switch (key.Keycode)
        {
            case Key.F1 when isTraining || devMode:
                _debugRenderer.ToggleOverlay();
                break;
            case Key.F3:
                _vfxQuality.ToggleQuality();
                _fxManager.SetQuality(_vfxQuality.IsHighQuality);
                _stage.SetVfxHighQuality(_vfxQuality.IsHighQuality);
                var vfxCfg = GameSessionConfig.GetOrCreateFallback();
                vfxCfg.VfxHighQuality = _vfxQuality.IsHighQuality;
                vfxCfg.SaveSettings();
                break;
            case Key.F4 when devMode:
                CycleTestMode();
                break;
            case Key.F5 when devMode:
                TryHotReload();
                break;
            case Key.F6 when _sim is not null && (isTraining || devMode):
                _savedSnapshot = _sim.SaveSnapshot();
                _hasSavedSnapshot = true;
                _lastReloadMsg = $"Snapshot saved (tick {_savedSnapshot.SimulationTick})";
                break;
            case Key.F7 when _sim is not null && _hasSavedSnapshot && (isTraining || devMode):
                _sim.LoadSnapshot(in _savedSnapshot);
                ResetPresentationState();
                SyncBossPalette();
                _hud.SyncImmediate(_sim);
                _matchEndOverlay.HideResult();
                _matchEndShown = _sim.Match.Phase == MatchPhase.MatchEnd;
                _trainingOverlay.SyncFlagsFromSim(_sim);
                _lastReloadMsg = $"Snapshot loaded (tick {_sim.Tick})";
                break;
            case Key.R when _sim is not null:
                if (_sim.Match.BattleMode == BattleMode.Training)
                    OnTrainingPositionReset(TrainingResetPreset.Center);
                else
                    PerformRematch();
                break;
        }
    }

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        float dt = (float)delta;

        bool simFrozen = _pauseOverlay.Visible || _trainingOverlay.IsMenuOpen || _cutscene.IsBlockingSimulation;
        if (!simFrozen)
        {
            float simPace = 1.0f;
            if (_koSlowMoTimer > 0f)
            {
                _koSlowMoTimer = System.Math.Max(0f, _koSlowMoTimer - dt);
                simPace = 0.28f;
            }
            _accumulator += System.Math.Min(delta, 0.1) * simPace;
            while (_accumulator >= FixedDt)
            {
                int nextTick = _sim.Tick + 1;
                var idle = new InputFrame(nextTick, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
                InputFrame p1, p2;
                if (_inputConsumeTicks > 0)
                {
                    _inputConsumeTicks--;
                    p1 = idle;
                    p2 = idle;
                }
                else
                {
                    p1 = _inputRouter.SampleP1(nextTick);
                    p2 = _inputRouter.SampleP2(nextTick);
                }

                if (_sim.Match.BattleMode == BattleMode.Training)
                    _trainingOverlay.RecordInput(in p1);

                _sim.StepWithAi(in p1, in p2, emitEvents: true);
                TrackMatchStats(in _sim.Events);

                for (int ei = 0; ei < _sim.Events.Count; ei++)
                {
                    var evType = _sim.Events.Items[ei].Type;
                    if (evType == SimulationEventType.BossPhaseChanged)
                    {
                        SyncBossPalette();
                        _audio.PlayBgm("bgm_boss_p2");
                        _camera.AddDirectionalShake(6.0f, 0.28f, Vector2.Zero);
                    }
                    else if (evType == SimulationEventType.Ko)
                    {
                        _koSlowMoTimer = 0.40f;
                        _koFlash.Color = new Color(1.0f, 0.96f, 0.88f, 0.65f);
                        _camera.AddDirectionalShake(8.0f, 0.28f, Vector2.Zero);
                        _audio.SetMatchEndDuck(true);
                    }
                }

                _hud.ConsumeEvents(in _sim.Events, _sim);
                if (_sim.Match.BattleMode == BattleMode.Training)
                    _trainingOverlay.ConsumeEvents(in _sim.Events);

                _fxManager.SetMatchVisualContext(_sim.Match.BattleMode == BattleMode.PvEBoss, _sim.Match.BossPhase, GetP1CharId(), GetP2CharId());
                _fxManager.ConsumeEvents(in _sim.Events, _registry, _p1Sprite, _p2Sprite, _camera);
                _audio.ConsumeEvents(in _sim.Events, _registry);
                _fxManager.TickAfterimages(in _sim.P1, in _sim.P2, _p1Sprite, _p2Sprite, _registry, _vfxQuality);
                _accumulator -= FixedDt;
            }
        }

        string? ultCasterCharId = null;
        if (_sim.SuperFreezeFrames > 0)
        {
            if (_sim.P1.SuperFreezeTriggered && _sim.P1.State == CoreSimulation.Combat.FighterStateId.Move)
                ultCasterCharId = GetP1CharId();
            else if (_sim.P2.SuperFreezeTriggered && _sim.P2.State == CoreSimulation.Combat.FighterStateId.Move)
                ultCasterCharId = _sim.Match.BattleMode == BattleMode.PvEBoss ? "boss_sword_demon_01" : GetP2CharId();
        }
        _cutscene.Tick(dt, _sim.SuperFreezeFrames, _camera, ultCasterCharId);
        _p1Sprite.ApplySnapshot(in _sim.P1, _p1Manifest, dt, _sim.SuperFreezeFrames);
        _p2Sprite.ApplySnapshot(in _sim.P2, _p2Manifest, dt, _sim.SuperFreezeFrames);
        bool isSuperFreeze = _sim.SuperFreezeFrames > 0;
        bool isHitstop = _sim.P1.HitstopFrames > 0 || _sim.P2.HitstopFrames > 0;
        bool isMatchEndOrKo = _sim.Match.Phase == MatchPhase.KoSlowMo ||
                              _sim.Match.Phase == MatchPhase.MatchEnd ||
                              _matchEndOverlay.Visible;
        _audio.SetSuperFreezeDuck(isSuperFreeze);
        _audio.SetMatchEndDuck(isMatchEndOrKo);
        _audio.SetPauseDuck(_pauseOverlay.Visible);
        _fxManager.SetMatchVisualContext(_sim.Match.BattleMode == BattleMode.PvEBoss, _sim.Match.BossPhase, GetP1CharId(), GetP2CharId());
        _fxManager.SyncProjectiles(ref _sim.Projectiles, _sim.ProjectileCatalog, dt,
            frozen: simFrozen || isSuperFreeze || isHitstop,
            allowShatter: !simFrozen && _sim.Match.Phase == MatchPhase.Fighting);
        _fxManager.TickEffects(dt, pausedOrSuperFreeze: simFrozen || isSuperFreeze, isHitstop: isHitstop);

        CoreSimulation.Math.FixedVec2? freezeFocus = null;
        if (_sim.SuperFreezeFrames > 0)
        {
            if (_sim.P1.SuperFreezeTriggered && _sim.P1.State == CoreSimulation.Combat.FighterStateId.Move) freezeFocus = _sim.P1.Position;
            else if (_sim.P2.SuperFreezeTriggered && _sim.P2.State == CoreSimulation.Combat.FighterStateId.Move) freezeFocus = _sim.P2.Position;
        }
        _camera.UpdateCamera(_sim.P1.Position, _sim.P2.Position, _sim.Arena.Bounds, dt, freezeFocus);
        _stage.SyncCameraX(_camera.Position.X);
        _debugRenderer.SetSimulation(_sim);

        if (_sim.Match.Phase == MatchPhase.MatchEnd && !_matchEndShown)
        {
            _matchEndShown = true;
            _pauseOverlay.ClosePause();
            _matchEndOverlay.ShowResult(_sim, _p1TotalDmg, _p2TotalDmg, _p1MaxCombo, _p2MaxCombo);
        }

        bool introActive = _cutscene.IsBlockingSimulation;
        if (introActive)
        {
            _hudAlpha = 0f;
            _hud.Visible = false;
            _hud.Modulate = new Color(1f, 1f, 1f, 0f);
        }
        else
        {
            _hud.Visible = true;
            if (_hudAlpha < 1f)
            {
                _hudAlpha = Mathf.Min(1f, _hudAlpha + dt * 4f);
                _hud.Modulate = new Color(1f, 1f, 1f, _hudAlpha);
            }
        }

        if (_koFlash.Color.A > 0.005f)
        {
            var fc = _koFlash.Color;
            fc.A = Mathf.Max(0f, fc.A - dt * 2.4f);
            _koFlash.Color = fc;
        }

        bool isTraining = _sim.Match.BattleMode == BattleMode.Training;
        string dbgText = AssetPathResolver.IsDevMode()
            ? $"F1 Dbg:{(_debugRenderer.OverlayEnabled ? "ON" : "OFF")} | F3:{(_vfxQuality.IsHighQuality ? "HIGH" : "LOW")} | F4:{_testMode} | F8 Safe:{(_safeArea.Simulate20x9 ? "ON" : "OFF")} | F5/F6/F7 — {_lastReloadMsg}"
            : $"F1 Hitbox:{(_debugRenderer.OverlayEnabled ? "ON" : "OFF")} | F3 VFX:{(_vfxQuality.IsHighQuality ? "HIGH" : "LOW")} | F6/F7 State | Alt+Enter Fullscreen";
        _hud.SyncFromSimulation(_sim, dt, !introActive && (_debugRenderer.OverlayEnabled || isTraining), dbgText);
        if (isTraining)
            _trainingOverlay.SyncStats(_sim, _debugRenderer.OverlayEnabled);
    }

    private void TrackMatchStats(in SimulationEventBuffer events)
    {
        if (_sim is null) return;
        for (int i = 0; i < events.Count; i++)
        {
            ref readonly var ev = ref events.Items[i];
            if (ev.Type == SimulationEventType.Hit)
            {
                if (ev.ActorIndex == 0) _p1TotalDmg += ev.Value;
                else if (ev.ActorIndex == 1) _p2TotalDmg += ev.Value;
            }
        }
        if (_sim.P2.ComboCount > _p1MaxCombo) _p1MaxCombo = _sim.P2.ComboCount;
        if (_sim.P1.ComboCount > _p2MaxCombo) _p2MaxCombo = _sim.P1.ComboCount;
    }

    private void ResumeFromPause()
    {
        _pauseOverlay.ClosePause();
        _inputConsumeTicks = DebounceTicksOnEnter;
    }

    private void PerformRematch()
    {
        if (_sim is null) return;
        _pauseOverlay.ClosePause();
        _matchEndOverlay.HideResult();
        _trainingOverlay.ResetStats();

        var cfg = GameSessionConfig.GetOrCreateFallback();
        bool needReload = false;
        if (cfg.RandomizeP2 && cfg.SelectedBattleMode != BattleMode.PvEBoss && (cfg.VsAiEnabled || cfg.SelectedBattleMode == BattleMode.Training))
        {
            string prevP2 = cfg.P2CharacterId;
            string nextP2 = CharacterRoster.Playable[System.Random.Shared.Next(CharacterRoster.Playable.Length)].Id;
            cfg.P2CharacterId = nextP2;
            if (!string.Equals(prevP2, nextP2, StringComparison.OrdinalIgnoreCase)) needReload = true;
        }
        if (cfg.RandomizeStage)
        {
            string prevStage = cfg.StageId;
            string nextStage = StageRoster.All[System.Random.Shared.Next(StageRoster.All.Length)].Id;
            cfg.StageId = nextStage;
            if (!string.Equals(prevStage, nextStage, StringComparison.OrdinalIgnoreCase)) needReload = true;
        }

        if (needReload)
            LoadInitialSimulation(cfg);
        else
            _sim.Reset();

        ResetPresentationState();
        SyncBossPalette();
        _hud.SyncImmediate(_sim);
        _p1TotalDmg = _p2TotalDmg = _p1MaxCombo = _p2MaxCombo = 0;
        _matchEndShown = false;
        _hudAlpha = 1f;
        _hud.Visible = true;
        _hud.Modulate = Colors.White;
        _inputConsumeTicks = DebounceTicksOnEnter;
        _lastReloadMsg = "Rematch started";
    }

    private void SyncBgmForCurrentMatch()
    {
        if (_sim is null) return;
        string track = AudioManager.ResolveBattleBgm(
            GameSessionConfig.GetOrCreateFallback().StageId,
            _sim.Match.BattleMode == BattleMode.PvEBoss,
            _sim.Match.BossPhase);
        _audio.PlayBgm(track);
    }

    private void ReturnToMenu(bool openModeSelect)
    {
        _audio.ResetAllDucking();
        _audio.PlayBgm("bgm_menu");
        GameSessionConfig.GetOrCreateFallback().OpenModeSelectOnMenu = openModeSelect;
        GetTree().ChangeSceneToFile(MainMenuScenePath);
    }

    public override void _ExitTree()
    {
        _audio?.ResetAllDucking();
    }

    private void OnTrainingDummySelected(DummyMode dm, string aiProfile)
    {
        if (_sim is null) return;
        _sim.TrainingDummyMode = dm;
        if (dm == DummyMode.AiControlled && !string.IsNullOrEmpty(aiProfile))
        {
            _registry.TryGetId(aiProfile, out ushort aiId);
            _sim.P2AiProfileId = aiId;
        }
        else _sim.P2AiProfileId = 0;
    }

    private void OnTrainingPositionReset(TrainingResetPreset preset)
    {
        if (_sim is null) return;
        _sim.ResetTrainingPositions(preset);
        ResetPresentationState();
        _trainingOverlay.ResetStats();
        _hud.SyncImmediate(_sim);
        _inputConsumeTicks = DebounceTicksOnEnter;
    }

    private void ResetPresentationState()
    {
        _koSlowMoTimer = 0f;
        if (_koFlash is not null) _koFlash.Color = new Color(1f, 0.96f, 0.88f, 0f);
        _fxManager.ResetAllPools();
        _p1Sprite.ResetEffects();
        _p2Sprite.ResetEffects();
        _camera.ResetEffects();
        _cutscene.ResetState();
        _audio.ResetAllDucking();
        SyncBgmForCurrentMatch();
    }

    private void LoadInitialSimulation(GameSessionConfig cfg)
    {
        string p1Id = cfg.P1CharacterId;
        string p2Id = cfg.SelectedBattleMode == BattleMode.PvEBoss ? "sword_cultivator_01" : cfg.P2CharacterId;
        var arena = JsonDataLoader.LoadArenaFromFile(GetArenaPath(), _registry);
        var stats1 = JsonDataLoader.LoadStatsFromFile(GetStatsPathFor(p1Id), _registry);
        var moves1 = JsonDataLoader.LoadMovesetFromFile(GetMovesetPathFor(p1Id), _registry);
        var projs1 = JsonDataLoader.LoadProjectilesFromFile(GetProjectilesPathFor(p1Id), _registry);
        var stats2 = JsonDataLoader.LoadStatsFromFile(GetStatsPathFor(p2Id), _registry);
        var moves2 = JsonDataLoader.LoadMovesetFromFile(GetMovesetPathFor(p2Id), _registry);
        var projs2 = JsonDataLoader.LoadProjectilesFromFile(GetProjectilesPathFor(p2Id), _registry);
        var aiRes = AiAndBossJsonLoader.LoadAiProfilesFromFile(GetAiProfilesPath(), _registry);
        var bossRes = AiAndBossJsonLoader.LoadBossConfigFromFile(Path.Combine(_assetsRoot, cfg.BossConfigRelPath), _registry);

        if (!arena.Success || !stats1.Success || !moves1.Success || !projs1.Success)
        {
            _lastReloadMsg = $"LOAD FAIL: {arena.Error ?? stats1.Error ?? moves1.Error ?? projs1.Error}";
            GD.PushError(_lastReloadMsg);
            return;
        }
        if (aiRes.Success && aiRes.Value is not null) _aiProfiles = aiRes.Value;
        if (bossRes.Success && bossRes.Value is not null) _bossConfig = bossRes.Value;

        var mergedProjs = projs2.Success && projs2.Value is not null
            ? ProjectileCatalogData.Merge(projs1.Value!, projs2.Value)
            : projs1.Value!;
        var p2StatsVal = stats2.Success ? stats2.Value : stats1.Value;
        var p2MovesVal = moves2.Success ? moves2.Value : moves1.Value;

        _sim = new BattleSimulation(arena.Value!, stats1.Value!, moves1.Value!, _registry, CombatMode.Pvp, mergedProjs,
            p2Stats: p2StatsVal, p2Moveset: p2MovesVal);
        _testMode = cfg.SelectedBattleMode == BattleMode.PvEBoss ? QuickTestMode.BossPvE
            : cfg.SelectedBattleMode == BattleMode.Training ? QuickTestMode.TrainingGuard
            : cfg.VsAiEnabled ? (cfg.AiDifficulty == "easy" ? QuickTestMode.AiEasy : cfg.AiDifficulty == "hard" ? QuickTestMode.AiHard : QuickTestMode.AiNormal)
            : QuickTestMode.PvPLocal;

        ApplySessionMode(cfg);
        _stage.SetArena(arena.Value!);
        _stage.LoadStageAssets(GetStageDir(cfg.StageId));
        _stage.SetVfxHighQuality(cfg.VfxHighQuality);
        RenderingServer.SetDefaultClearColor(_stage.CurrentClearColor);
        _debugRenderer.SetSimulation(_sim);
        _hud.LoadSkillIcons(_assetsRoot, p1Id, cfg.SelectedBattleMode == BattleMode.PvEBoss ? "boss_sword_demon_01" : p2Id);
        ReloadAnimationAssets(moves1.Value!, p2MovesVal!);
    }

    private void ApplySessionMode(GameSessionConfig cfg)
    {
        if (_sim is null) return;
        ushort p2Ai = 0;
        if (cfg.SelectedBattleMode == BattleMode.PvPLocal && cfg.VsAiEnabled)
            _registry.TryGetId(cfg.AiDifficulty, out p2Ai);

        _inputRouter.P2IsDummy = cfg.SelectedBattleMode == BattleMode.PvPLocal && !cfg.VsAiEnabled ? false : true;
        bool enableIntro = cfg.SelectedBattleMode != BattleMode.Training;
        _sim.ConfigureMatch(cfg.SelectedBattleMode, _aiProfiles, _bossConfig, p1AiProfileId: 0, p2AiProfileId: p2Ai,
            trainingDummyMode: DummyMode.Stand, enableRoundIntro: enableIntro);
        _trainingOverlay.Visible = cfg.SelectedBattleMode == BattleMode.Training;
        _trainingOverlay.SyncFlagsFromSim(_sim);
        SyncBossPalette();
    }

    private void CycleTestMode()
    {
        if (_sim is null) return;
        _testMode = (QuickTestMode)(((int)_testMode + 1) % 6);
        var cfg = GameSessionConfig.GetOrCreateFallback();
        cfg.SelectedBattleMode = _testMode == QuickTestMode.BossPvE ? BattleMode.PvEBoss
            : _testMode == QuickTestMode.TrainingGuard ? BattleMode.Training
            : BattleMode.PvPLocal;
        cfg.VsAiEnabled = _testMode is QuickTestMode.AiEasy or QuickTestMode.AiNormal or QuickTestMode.AiHard;
        if (_testMode == QuickTestMode.AiEasy) cfg.AiDifficulty = "easy";
        else if (_testMode == QuickTestMode.AiNormal) cfg.AiDifficulty = "normal";
        else if (_testMode == QuickTestMode.AiHard) cfg.AiDifficulty = "hard";

        ApplySessionMode(cfg);
        ResetPresentationState();
        _matchEndOverlay.HideResult();
        _matchEndShown = false;
        _p1TotalDmg = _p2TotalDmg = _p1MaxCombo = _p2MaxCombo = 0;
        _hud.LoadSkillIcons(_assetsRoot, cfg.P1CharacterId, cfg.SelectedBattleMode == BattleMode.PvEBoss ? "boss_sword_demon_01" : cfg.P2CharacterId);
        _hud.SyncImmediate(_sim);
        _lastReloadMsg = $"Mode: {_testMode}";
    }

    private void TryHotReload()
    {
        var cfg = GameSessionConfig.GetOrCreateFallback();
        string p1Id = cfg.P1CharacterId;
        string p2Id = cfg.SelectedBattleMode == BattleMode.PvEBoss ? "sword_cultivator_01" : cfg.P2CharacterId;
        var arena = JsonDataLoader.LoadArenaFromFile(GetArenaPath(), _registry);
        var stats = JsonDataLoader.LoadStatsFromFile(GetStatsPathFor(p1Id), _registry);
        var moves = JsonDataLoader.LoadMovesetFromFile(GetMovesetPathFor(p1Id), _registry);
        var projs = JsonDataLoader.LoadProjectilesFromFile(GetProjectilesPathFor(p1Id), _registry);
        var stats2 = JsonDataLoader.LoadStatsFromFile(GetStatsPathFor(p2Id), _registry);
        var moves2 = JsonDataLoader.LoadMovesetFromFile(GetMovesetPathFor(p2Id), _registry);
        var projs2 = JsonDataLoader.LoadProjectilesFromFile(GetProjectilesPathFor(p2Id), _registry);
        var aiRes = AiAndBossJsonLoader.LoadAiProfilesFromFile(GetAiProfilesPath(), _registry);
        var bossRes = AiAndBossJsonLoader.LoadBossConfigFromFile(Path.Combine(_assetsRoot, cfg.BossConfigRelPath), _registry);

        if (!arena.Success || !stats.Success || !moves.Success || !projs.Success)
        {
            _lastReloadMsg = $"RELOAD ERR (kept old): {arena.Error ?? stats.Error ?? moves.Error ?? projs.Error}";
            GD.PushWarning(_lastReloadMsg);
            return;
        }
        if (aiRes.Success && aiRes.Value is not null) _aiProfiles = aiRes.Value;
        if (bossRes.Success && bossRes.Value is not null) _bossConfig = bossRes.Value;

        var mergedProjs = projs2.Success && projs2.Value is not null
            ? ProjectileCatalogData.Merge(projs.Value!, projs2.Value)
            : projs.Value!;
        var p2StatsVal = stats2.Success ? stats2.Value : stats.Value;
        var p2MovesVal = moves2.Success ? moves2.Value : moves.Value;

        if (_sim is null) _sim = new BattleSimulation(arena.Value!, stats.Value!, moves.Value!, _registry, CombatMode.Pvp, mergedProjs, p2Stats: p2StatsVal, p2Moveset: p2MovesVal);
        else _sim.HotReload(arena.Value!, stats.Value!, moves.Value!, mergedProjs, _aiProfiles, _bossConfig, p2StatsVal, p2MovesVal);

        _stage.SetArena(arena.Value!);
        _stage.LoadStageAssets(GetStageDir(cfg.StageId));
        _stage.SetVfxHighQuality(cfg.VfxHighQuality);
        RenderingServer.SetDefaultClearColor(_stage.CurrentClearColor);
        _fxManager.LoadVfxAssets(_assetsRoot);
        _audio.ReloadAssets(_assetsRoot);
        _hud.LoadSkillIcons(_assetsRoot, p1Id, cfg.SelectedBattleMode == BattleMode.PvEBoss ? "boss_sword_demon_01" : p2Id);
        string animErr = ReloadAnimationAssets(moves.Value!, p2MovesVal!);
        SyncBossPalette();
        _lastReloadMsg = string.IsNullOrEmpty(animErr) ? $"Hot-Reload OK (tick {_sim.Tick})" : $"Data OK, Anim ERR: {animErr}";
    }

    private void SyncBossPalette()
    {
        if (_sim is null) return;
        string p1Id = GetP1CharId();
        string p2Id = GetP2CharId();
        bool isMirror = string.Equals(p1Id, p2Id, StringComparison.OrdinalIgnoreCase);

        var p1Entry = CharacterRoster.FindById(p1Id);
        bool p1RealThunder = string.Equals(p1Id, "thunder_spear_01", StringComparison.OrdinalIgnoreCase) && !_p1UsesFallbackAtlas;
        if (_p1Sheet is not null && _p1Manifest is not null)
            _p1Sprite.ConfigureVisuals(_p1Sheet, _p1Manifest, isP2: false);
        _p1Sprite.SetPaletteSwapMode(p1RealThunder ? 1 : 0);
        if (p1RealThunder)
            _p1Sprite.SetRimColor(new Color(0.76f, 0.66f, 1.0f));
        if (p1Entry.PaletteOverride.HasValue)
            _p1Sprite.ApplyPaletteOverride(p1Entry.PaletteOverride.Value);
        else if (_p1UsesFallbackAtlas && p1Entry.FallbackAtlasTint.HasValue)
            _p1Sprite.ApplyPaletteOverride(p1Entry.FallbackAtlasTint.Value);

        if (_sim.Match.BattleMode == BattleMode.PvEBoss && _bossConfig is not null)
        {
            bool isP2 = _sim.Match.BossPhase >= 2;
            _p2Sprite.SetPaletteSwapMode(0);
            _p2Sprite.ApplyPaletteOverride(isP2 ? _bossConfig.Phase2Palette : _bossConfig.Phase1Palette);
            _stage.SetBloodMoon(isP2, immediate: _sim.Tick <= 1);
            return;
        }

        _stage.SetBloodMoon(false, immediate: true);
        var p2Entry = CharacterRoster.FindById(p2Id);
        bool p2RealThunder = string.Equals(p2Id, "thunder_spear_01", StringComparison.OrdinalIgnoreCase) && !_p2UsesFallbackAtlas;
        if (_p2Sheet is not null && _p2Manifest is not null)
            _p2Sprite.ConfigureVisuals(_p2Sheet, _p2Manifest, isP2: isMirror);
        _p2Sprite.SetPaletteSwapMode(p2RealThunder ? 1 : 0);

        if (isMirror && _p2Sprite.ApplyVisualConfigMirror(GetCharDir(p2Id)))
            return;
        if (isMirror && p2Entry.MirrorP2Palette.HasValue)
            _p2Sprite.ApplyPaletteOverride(p2Entry.MirrorP2Palette.Value);
        else if (isMirror)
            _p2Sprite.RestoreDefaultP2Palette();
        else if (p2Entry.PaletteOverride.HasValue)
            _p2Sprite.ApplyPaletteOverride(p2Entry.PaletteOverride.Value);
        else if (_p2UsesFallbackAtlas && p2Entry.FallbackAtlasTint.HasValue)
            _p2Sprite.ApplyPaletteOverride(p2Entry.FallbackAtlasTint.Value);
        else if (p2RealThunder)
            _p2Sprite.SetRimColor(new Color(0.76f, 0.66f, 1.0f));
    }

    private string ReloadAnimationAssets(MovesetData p1Moveset, MovesetData p2Moveset)
    {
        string p1Err = LoadFighterAtlas(GetP1CharId(), p1Moveset, out _p1Sheet, out _p1Manifest, out _p1UsesFallbackAtlas);
        string p2Err = LoadFighterAtlas(GetP2CharId(), p2Moveset, out _p2Sheet, out _p2Manifest, out _p2UsesFallbackAtlas);
        if (_p1Sheet is not null && _p1Manifest is not null)
            _p1Sprite.ConfigureVisuals(_p1Sheet, _p1Manifest, isP2: false);
        if (_p2Sheet is not null && _p2Manifest is not null)
            _p2Sprite.ConfigureVisuals(_p2Sheet, _p2Manifest, isP2: true);
        SyncBossPalette();
        return !string.IsNullOrEmpty(p1Err) ? p1Err : p2Err;
    }

    private string LoadFighterAtlas(string charId, MovesetData moveset, out Texture2D? tex, out AnimManifest? manifest, out bool usedFallback)
    {
        tex = null;
        manifest = null;
        usedFallback = false;

        string charDir = Path.Combine(_assetsRoot, "Characters", charId);
        string sheetPath = FindAtlasSheet(charDir, charId);
        string manifestPath = Path.Combine(charDir, "anim_manifest.json");

        if (string.IsNullOrEmpty(sheetPath) || !File.Exists(manifestPath))
        {
            usedFallback = true;
            charDir = Path.Combine(_assetsRoot, "Characters", "sword_cultivator_01");
            sheetPath = FindAtlasSheet(charDir, "sword_cultivator_01");
            manifestPath = Path.Combine(charDir, "anim_manifest.json");
        }
        if (string.IsNullOrEmpty(sheetPath)) return $"sprite sheet missing ({charId})";

        var img = new Image();
        if (img.Load(sheetPath) != Error.Ok) return $"failed to load PNG ({charId})";
        var loadedTex = ImageTexture.CreateFromImage(img);
        var (ok, loadedManifest, err) = AnimManifestLoader.LoadFromFile(manifestPath, img.GetWidth(), moveset, _registry);
        if (!ok || loadedManifest is null) return err ?? $"manifest error ({charId})";

        tex = loadedTex;
        manifest = loadedManifest;
        return "";
    }

    private static string FindAtlasSheet(string charDir, string charId)
    {
        string p1 = Path.Combine(charDir, "visual_pack", $"{charId}.png");
        if (File.Exists(p1)) return p1;
        string p2 = Path.Combine(charDir, $"{charId}.png");
        return File.Exists(p2) ? p2 : "";
    }

    private string GetP1CharId() => GameSessionConfig.GetOrCreateFallback().P1CharacterId;
    private string GetP2CharId()
    {
        var cfg = GameSessionConfig.GetOrCreateFallback();
        return cfg.SelectedBattleMode == BattleMode.PvEBoss ? "sword_cultivator_01" : cfg.P2CharacterId;
    }

    private string ResolveAssetsRoot() => AssetPathResolver.ResolveAssetsRoot();
    private string GetCharDir(string charId) => Path.Combine(_assetsRoot, "Characters", charId);
    private string GetStageDir(string stageId)
    {
        string dir = Path.Combine(_assetsRoot, "Stages", stageId);
        return File.Exists(Path.Combine(dir, "arena.json")) ? dir : Path.Combine(_assetsRoot, "Stages", "cloud_pavilion_01");
    }
    private string GetArenaPath() => Path.Combine(GetStageDir(GameSessionConfig.GetOrCreateFallback().StageId), "arena.json");
    private string GetStatsPathFor(string charId) => Path.Combine(GetCharDir(charId), "stats.json");
    private string GetMovesetPathFor(string charId) => Path.Combine(GetCharDir(charId), "moveset.json");
    private string GetProjectilesPathFor(string charId) => Path.Combine(GetCharDir(charId), "projectiles.json");
    private string GetAiProfilesPath() => Path.Combine(_assetsRoot, "Data", "ai_profiles.json");
}
