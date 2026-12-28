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

        var cfg = GameSessionConfig.GetOrCreateFallback();
        _vfxQuality.SetQuality(cfg.VfxHighQuality);
        cfg.ApplyAudioSettings();

        BuildHudAndOverlays();

        _assetsRoot = ResolveAssetsRoot();
        _audio.LoadSfxFromDirectory(Path.Combine(_assetsRoot, "Audio", "sfx"));
        _fxManager.SetQuality(cfg.VfxHighQuality);
        _fxManager.LoadVfxAssets(_assetsRoot);
        LoadInitialSimulation(cfg);
        if (_sim is not null)
        {
            _trainingOverlay.Visible = _sim.Match.BattleMode == BattleMode.Training;
            _hud.SyncImmediate(_sim);
            if (_sim.Match.BattleMode == BattleMode.PvEBoss)
            {
                _cutscene.StartPreMatchIntro();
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
        _pauseOverlay.VfxQualityChanged += h => { _vfxQuality.SetQuality(h); _fxManager.SetQuality(h); };
        _pauseOverlay.SafeAreaToggled += s => _safeArea.SetSimulate20x9(s);
        _safeArea.AddChild(_pauseOverlay);

        _matchEndOverlay = new MatchEndOverlay();
        _matchEndOverlay.RematchRequested += PerformRematch;
        _matchEndOverlay.ModeSelectRequested += () => ReturnToMenu(openModeSelect: true);
        _matchEndOverlay.MainMenuRequested += () => ReturnToMenu(openModeSelect: false);
        _safeArea.AddChild(_matchEndOverlay);
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        if (key.Keycode == Key.F8) { _safeArea.ToggleSimulate20x9(); return; }

        if (key.Keycode == Key.Escape)
        {
            if (_trainingOverlay.IsMenuOpen) { _trainingOverlay.CloseMenu(); return; }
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
            case Key.F1: _debugRenderer.ToggleOverlay(); break;
            case Key.F3:
                _vfxQuality.ToggleQuality();
                _fxManager.SetQuality(_vfxQuality.IsHighQuality);
                GameSessionConfig.GetOrCreateFallback().VfxHighQuality = _vfxQuality.IsHighQuality;
                break;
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
            _accumulator += System.Math.Min(delta, 0.1);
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
                    if (_sim.Events.Items[ei].Type == SimulationEventType.BossPhaseChanged)
                    {
                        SyncBossPalette();
                        _camera.AddShake(5.5f, 0.25f);
                    }
                }

                _hud.ConsumeEvents(in _sim.Events, _sim);
                if (_sim.Match.BattleMode == BattleMode.Training)
                    _trainingOverlay.ConsumeEvents(in _sim.Events);

                _fxManager.SetMatchVisualContext(_sim.Match.BattleMode == BattleMode.PvEBoss, _sim.Match.BossPhase);
                _fxManager.ConsumeEvents(in _sim.Events, _registry, _p1Sprite, _p2Sprite, _camera);
                _audio.ConsumeEvents(in _sim.Events, _registry);
                _fxManager.TickAfterimages(in _sim.P1, in _sim.P2, _p1Sprite, _p2Sprite, _registry, _vfxQuality);
                _accumulator -= FixedDt;
            }
        }

        _cutscene.Tick(dt, _sim.SuperFreezeFrames, _camera);
        _p1Sprite.ApplySnapshot(in _sim.P1, _animManifest, dt, _sim.SuperFreezeFrames);
        _p2Sprite.ApplySnapshot(in _sim.P2, _animManifest, dt, _sim.SuperFreezeFrames);
        bool isSuperFreeze = _sim.SuperFreezeFrames > 0;
        bool isHitstop = _sim.P1.HitstopFrames > 0 || _sim.P2.HitstopFrames > 0;
        _fxManager.SetMatchVisualContext(_sim.Match.BattleMode == BattleMode.PvEBoss, _sim.Match.BossPhase);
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

        bool isTraining = _sim.Match.BattleMode == BattleMode.Training;
        string dbgText = $"F1 Dbg:{(_debugRenderer.OverlayEnabled ? "ON" : "OFF")} | F3:{(_vfxQuality.IsHighQuality ? "HIGH" : "LOW")} | F4:{_testMode} | F8 Safe:{(_safeArea.Simulate20x9 ? "ON" : "OFF")} | F5/F6/F7 — {_lastReloadMsg}";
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

    private void ReturnToMenu(bool openModeSelect)
    {
        GameSessionConfig.GetOrCreateFallback().OpenModeSelectOnMenu = openModeSelect;
        GetTree().ChangeSceneToFile(MainMenuScenePath);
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
        _fxManager.ResetAllPools();
        _p1Sprite.ResetEffects();
        _p2Sprite.ResetEffects();
        _camera.ResetEffects();
        _cutscene.ResetState();
    }

    private void LoadInitialSimulation(GameSessionConfig cfg)
    {
        var arena = JsonDataLoader.LoadArenaFromFile(GetArenaPath(), _registry);
        var stats = JsonDataLoader.LoadStatsFromFile(GetStatsPath(), _registry);
        var moves = JsonDataLoader.LoadMovesetFromFile(GetMovesetPath(), _registry);
        var projs = JsonDataLoader.LoadProjectilesFromFile(GetProjectilesPath(), _registry);
        var aiRes = AiAndBossJsonLoader.LoadAiProfilesFromFile(GetAiProfilesPath(), _registry);
        var bossRes = AiAndBossJsonLoader.LoadBossConfigFromFile(Path.Combine(_assetsRoot, cfg.BossConfigRelPath), _registry);

        if (!arena.Success || !stats.Success || !moves.Success || !projs.Success)
        {
            _lastReloadMsg = $"LOAD FAIL: {arena.Error ?? stats.Error ?? moves.Error ?? projs.Error}";
            GD.PushError(_lastReloadMsg);
            return;
        }
        if (aiRes.Success && aiRes.Value is not null) _aiProfiles = aiRes.Value;
        if (bossRes.Success && bossRes.Value is not null) _bossConfig = bossRes.Value;

        _sim = new BattleSimulation(arena.Value!, stats.Value!, moves.Value!, _registry, CombatMode.Pvp, projs.Value!);
        _testMode = cfg.SelectedBattleMode == BattleMode.PvEBoss ? QuickTestMode.BossPvE
            : cfg.SelectedBattleMode == BattleMode.Training ? QuickTestMode.TrainingGuard
            : cfg.VsAiEnabled ? (cfg.AiDifficulty == "easy" ? QuickTestMode.AiEasy : cfg.AiDifficulty == "hard" ? QuickTestMode.AiHard : QuickTestMode.AiNormal)
            : QuickTestMode.PvPLocal;

        ApplySessionMode(cfg);
        _stage.SetArena(arena.Value!);
        _stage.LoadStageAssets(Path.Combine(_assetsRoot, "Stages", "cloud_pavilion_01"));
        _debugRenderer.SetSimulation(_sim);
        ReloadAnimationAssets(moves.Value!);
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
        _hud.SyncImmediate(_sim);
        _lastReloadMsg = $"Mode: {_testMode}";
    }

    private void TryHotReload()
    {
        var arena = JsonDataLoader.LoadArenaFromFile(GetArenaPath(), _registry);
        var stats = JsonDataLoader.LoadStatsFromFile(GetStatsPath(), _registry);
        var moves = JsonDataLoader.LoadMovesetFromFile(GetMovesetPath(), _registry);
        var projs = JsonDataLoader.LoadProjectilesFromFile(GetProjectilesPath(), _registry);
        var aiRes = AiAndBossJsonLoader.LoadAiProfilesFromFile(GetAiProfilesPath(), _registry);
        var bossRes = AiAndBossJsonLoader.LoadBossConfigFromFile(Path.Combine(_assetsRoot, GameSessionConfig.GetOrCreateFallback().BossConfigRelPath), _registry);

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
        _stage.LoadStageAssets(Path.Combine(_assetsRoot, "Stages", "cloud_pavilion_01"));
        _fxManager.LoadVfxAssets(_assetsRoot);
        string animErr = ReloadAnimationAssets(moves.Value!);
        SyncBossPalette();
        _lastReloadMsg = string.IsNullOrEmpty(animErr) ? $"Hot-Reload OK (tick {_sim.Tick})" : $"Data OK, Anim ERR: {animErr}";
    }

    private void SyncBossPalette()
    {
        if (_sim is null) return;
        var cfg = GameSessionConfig.GetOrCreateFallback();
        if (cfg.SelectedCharacterId == "dark_sword_01")
        {
            _p1Sprite.ApplyPaletteOverride(new PaletteTintData(110, 62, 168, 720, 175, 130, 255));
        }
        else
        {
            if (_charSheet is not null && _animManifest is not null)
                _p1Sprite.ConfigureVisuals(_charSheet, _animManifest, isP2: false);
        }

        if (_sim.Match.BattleMode == BattleMode.PvEBoss && _bossConfig is not null)
        {
            bool isP2 = _sim.Match.BossPhase >= 2;
            _p2Sprite.ApplyPaletteOverride(isP2 ? _bossConfig.Phase2Palette : _bossConfig.Phase1Palette);
            _stage.SetBloodMoon(isP2, immediate: _sim.Tick <= 1);
        }
        else
        {
            _p2Sprite.RestoreDefaultP2Palette();
            _stage.SetBloodMoon(false, immediate: true);
        }
    }

    private string ReloadAnimationAssets(MovesetData moveset)
    {
        string charId = GameSessionConfig.GetOrCreateFallback().SelectedCharacterId;
        string charDir = Path.Combine(_assetsRoot, "Characters", charId);
        string sheetPath = Path.Combine(charDir, "visual_pack", $"{charId}.png");
        if (!File.Exists(sheetPath))
        {
            charDir = Path.Combine(_assetsRoot, "Characters", "sword_cultivator_01");
            sheetPath = Path.Combine(charDir, "visual_pack", "sword_cultivator_01.png");
        }
        if (!File.Exists(sheetPath)) return "sprite sheet missing";

        var img = new Image();
        if (img.Load(sheetPath) != Error.Ok) return "failed to load PNG";
        var tex = ImageTexture.CreateFromImage(img);
        var (ok, manifest, err) = AnimManifestLoader.LoadFromFile(Path.Combine(charDir, "anim_manifest.json"), img.GetWidth(), moveset, _registry);
        if (!ok || manifest is null) return err ?? "manifest error";

        _charSheet = tex;
        _animManifest = manifest;
        _p1Sprite.ConfigureVisuals(_charSheet, _animManifest, isP2: false);
        _p2Sprite.ConfigureVisuals(_charSheet, _animManifest, isP2: true);
        SyncBossPalette();
        return "";
    }

    private string ResolveAssetsRoot() => Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "Assets"));
    private string GetCharDir() => Path.Combine(_assetsRoot, "Characters", GameSessionConfig.GetOrCreateFallback().SelectedCharacterId);
    private string GetArenaPath() => Path.Combine(_assetsRoot, "Stages", "cloud_pavilion_01", "arena.json");
    private string GetStatsPath() => Path.Combine(GetCharDir(), "stats.json");
    private string GetMovesetPath() => Path.Combine(GetCharDir(), "moveset.json");
    private string GetProjectilesPath() => Path.Combine(GetCharDir(), "projectiles.json");
    private string GetAiProfilesPath() => Path.Combine(_assetsRoot, "Data", "ai_profiles.json");
}
