using CoreSimulation.Data;
using CoreSimulation.Events;
using Godot;

namespace GameClient.Audio;

/// <summary>
/// Autoload AudioManager persisting across scenes and running during Pause.
/// - 2-Deck equal-power crossfade BGM (bgm_menu / bgm_battle / bgm_boss_p2) on "BGM" bus.
/// - Independent Ducking applied directly to Deck A/B VolumeDb (never overrides Settings bus volume).
/// - Fixed 12-slot polyphonic SFX pool on "SFX" bus with 35ms per-SFX cooldown &amp; oldest-slot steal.
/// </summary>
public partial class AudioManager : Node
{
    public const int SfxPoolSize = 12;
    public static readonly string[] KnownBgmTracks =
    {
        "bgm_menu",
        "bgm_duel_calm",
        "bgm_duel_fierce",
        "bgm_boss_p1",
        "bgm_boss_p2"
    };
    private const ulong SfxCooldownMs = 35;
    private const float SilentDb = -80f;

    public static AudioManager? Instance { get; private set; }

    private readonly Dictionary<string, AudioStream> _sfxClips = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AudioStream> _bgmClips = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AudioLoadSource> _bgmSources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _sfxLastPlayedMs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _loggedBgmTracks = new(StringComparer.Ordinal);
    private readonly List<AudioStreamPlayer> _sfxPool = new(SfxPoolSize);
    private readonly long[] _slotStamp = new long[SfxPoolSize];
    private readonly RandomNumberGenerator _rng = new();

    private AudioStreamPlayer _deckA = null!;
    private AudioStreamPlayer _deckB = null!;
    private AudioStreamPlayer _activeDeck = null!;
    private AudioStreamPlayer _outgoingDeck = null!;

    private string _assetsRoot = "";
    private string _targetTrack = "";
    private float _crossfadeT = 1f;
    private float _crossfadeDuration = 0.7f;

    private bool _duckSuperFreeze;
    private bool _duckKoSlowMo;
    private bool _duckMatchEnd;
    private bool _duckPause;
    private float _duckBossTimer;
    private float _currentDuckDb;
    private long _playCounter;

    public static AudioManager GetOrCreateFallback()
    {
        if (Instance is not null && IsInstanceValid(Instance))
            return Instance;

        var node = new AudioManager { Name = "AudioManager" };
        Instance = node;
        if (Engine.GetMainLoop() is SceneTree tree && tree.Root is not null)
            tree.Root.AddChild(node);
        return node;
    }

    public override void _EnterTree()
    {
        if (Instance is not null && Instance != this)
        {
            QueueFree();
            return;
        }
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Ready()
    {
        if (Instance != this) return;

        ProcessMode = ProcessModeEnum.Always;
        _rng.Randomize();

        string bgmBus = AudioServer.GetBusIndex("BGM") >= 0 ? "BGM" : "Master";
        string sfxBus = AudioServer.GetBusIndex("SFX") >= 0 ? "SFX" : "Master";

        _deckA = new AudioStreamPlayer { Bus = bgmBus, VolumeDb = SilentDb };
        _deckB = new AudioStreamPlayer { Bus = bgmBus, VolumeDb = SilentDb };
        AddChild(_deckA);
        AddChild(_deckB);
        _activeDeck = _deckA;
        _outgoingDeck = _deckB;

        for (int i = 0; i < SfxPoolSize; i++)
        {
            var player = new AudioStreamPlayer { Bus = sfxBus };
            AddChild(player);
            _sfxPool.Add(player);
        }

        _assetsRoot = GameClient.Session.AssetPathResolver.ResolveAssetsRoot();
        ReloadAssets(_assetsRoot);
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            ResetAllDucking();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_duckBossTimer > 0f)
            _duckBossTimer = System.Math.Max(0f, _duckBossTimer - dt);

        float targetDuck = ComputeTargetDuckDb();
        float duckRate = targetDuck < _currentDuckDb ? 85f : 28f; // ~0.12s down, ~0.35s recovery
        _currentDuckDb = Mathf.MoveToward(_currentDuckDb, targetDuck, duckRate * dt);

        if (_crossfadeT < 1f)
        {
            _crossfadeT = Mathf.Min(1f, _crossfadeT + dt / System.Math.Max(0.05f, _crossfadeDuration));
            float inGain = Mathf.Sin(_crossfadeT * Mathf.Pi * 0.5f);
            float outGain = Mathf.Cos(_crossfadeT * Mathf.Pi * 0.5f);

            if (_activeDeck.Playing)
                _activeDeck.VolumeDb = GainToDb(inGain) + _currentDuckDb;
            if (_outgoingDeck.Playing)
                _outgoingDeck.VolumeDb = GainToDb(outGain) + _currentDuckDb;

            if (_crossfadeT >= 1f && _outgoingDeck.Playing)
                _outgoingDeck.Stop();
        }
        else if (_activeDeck.Playing)
        {
            _activeDeck.VolumeDb = _currentDuckDb;
        }
    }

    public void ReloadAssets(string assetsRoot)
    {
        _assetsRoot = assetsRoot;
        _sfxClips.Clear();
        _bgmClips.Clear();
        _bgmSources.Clear();
        _loggedBgmTracks.Clear();

        string? sfxDir = AudioStreamLoader.ResolveAudioSubdir(assetsRoot, "SFX", "sfx");
        if (!string.IsNullOrEmpty(sfxDir) && Directory.Exists(sfxDir))
        {
            foreach (var file in Directory.GetFiles(sfxDir))
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext is not (".wav" or ".ogg")) continue;
                string name = Path.GetFileNameWithoutExtension(file);
                if (_sfxClips.ContainsKey(name)) continue;

                var stream = AudioStreamLoader.LoadAudio(sfxDir, name, loop: false, resFallbackDir: "res://Assets/Audio/sfx");
                if (stream is not null)
                    _sfxClips[name] = stream;
            }
        }

        // Pre-scan all 5 known BGM tracks and print a concise startup status table.
        var summaryLines = new List<string>(KnownBgmTracks.Length + 1)
        {
            "[AudioManager] BGM Library Status:"
        };
        foreach (string track in KnownBgmTracks)
        {
            var stream = GetOrLoadBgm(track, forceReload: true, suppressIndividualLog: true);
            var src = _bgmSources.GetValueOrDefault(track, AudioLoadSource.None);
            string label = src switch
            {
                AudioLoadSource.LoadedOgg => "LOADED (.ogg)",
                AudioLoadSource.LoadedWav => "LOADED (.wav)",
                _ => "FALLBACK (synth)"
            };
            double len = stream?.GetLength() ?? 0.0;
            summaryLines.Add($"  - {track,-16} | {label,-16} | {len,5:F2}s");
        }
        GD.Print(string.Join('\n', summaryLines));

        // Smoothly reload active BGM track if playing so F5 Hot-Reload picks up newly dropped files.
        if (!string.IsNullOrEmpty(_targetTrack) && _activeDeck.Playing)
            PlayBgm(_targetTrack, fadeSeconds: 0.5f, forceReload: true);
    }

    public void PlayBgm(string trackName, float fadeSeconds = 0.7f, bool forceReload = false)
    {
        if (string.IsNullOrEmpty(trackName)) return;
        if (!forceReload && trackName == _targetTrack && _activeDeck.Playing)
        {
            ClearCombatDucking();
            return;
        }

        var stream = GetOrLoadBgm(trackName, forceReload);
        if (stream is null) return;

        // Guarantee at most 2 decks ever crossfade (stop prior outgoing if switching rapidly).
        if (_outgoingDeck.Playing)
            _outgoingDeck.Stop();

        (_activeDeck, _outgoingDeck) = (_outgoingDeck, _activeDeck);
        _targetTrack = trackName;
        _crossfadeDuration = System.Math.Max(0.05f, fadeSeconds);
        _crossfadeT = 0f;

        _activeDeck.Stream = stream;
        _activeDeck.VolumeDb = SilentDb;
        _activeDeck.Play();
    }

    public void SetSuperFreezeDuck(bool active) => _duckSuperFreeze = active;
    public void SetKoSlowMoDuck(bool active) => _duckKoSlowMo = active;
    public void SetMatchEndDuck(bool active) => _duckMatchEnd = active;
    public void SetPauseDuck(bool active) => _duckPause = active;
    public void TriggerBossPhaseDuck(float durationSec = 0.7f) => _duckBossTimer = System.Math.Max(_duckBossTimer, durationSec);

    public void ClearCombatDucking()
    {
        _duckSuperFreeze = false;
        _duckKoSlowMo = false;
        _duckMatchEnd = false;
        _duckBossTimer = 0f;
    }

    public void ResetAllDucking()
    {
        ClearCombatDucking();
        _duckPause = false;
        _currentDuckDb = 0f;
        if (_crossfadeT >= 1f && _activeDeck is not null && IsInstanceValid(_activeDeck) && _activeDeck.Playing)
            _activeDeck.VolumeDb = 0f;
    }

    public void PlayUiMove() => PlaySfx("ui_move", randomizePitch: false);
    public void PlayUiConfirm() => PlaySfx("ui_confirm", randomizePitch: false);
    public void PlayUiCancel() => PlaySfx("ui_cancel", randomizePitch: false);

    public void ConsumeEvents(in SimulationEventBuffer events, StringIdRegistry registry)
    {
        for (int i = 0; i < events.Count; i++)
        {
            ref readonly var ev = ref events.Items[i];
            switch (ev.Type)
            {
                case SimulationEventType.Sfx:
                    var name = registry.GetName(ev.AssetId);
                    bool randomize = name.StartsWith("sword_swing", StringComparison.Ordinal);
                    PlaySfx(name, randomize);
                    break;
                case SimulationEventType.Hit:
                    PlaySfx(ev.AssetId != 0 ? registry.GetName(ev.AssetId) : "hit_impact", randomizePitch: true);
                    break;
                case SimulationEventType.Block:
                    PlaySfx("block_thud", randomizePitch: true);
                    break;
                case SimulationEventType.Parry:
                    PlaySfx("parry_clang", randomizePitch: false);
                    break;
                case SimulationEventType.Clash:
                    PlaySfx("clash_ring", randomizePitch: false);
                    break;
                case SimulationEventType.GuardBreak:
                    PlaySfx("guard_break", randomizePitch: false);
                    break;
                case SimulationEventType.SuperFreeze:
                    PlaySfx("ult_cast_voice", randomizePitch: false);
                    break;
                case SimulationEventType.RoundStart:
                    PlaySfx("round_gong", randomizePitch: false);
                    break;
                case SimulationEventType.Ko:
                    PlaySfx("ko_impact", randomizePitch: false);
                    break;
                case SimulationEventType.BossPhaseChanged:
                    PlaySfx("boss_phase2", randomizePitch: false);
                    TriggerBossPhaseDuck(0.7f);
                    break;
            }
        }
    }

    public void PlaySfx(string name, bool randomizePitch = false)
    {
        if (string.IsNullOrEmpty(name)) return;

        ulong nowMs = Time.GetTicksMsec();
        if (_sfxLastPlayedMs.TryGetValue(name, out ulong lastMs) && nowMs - lastMs < SfxCooldownMs)
            return;

        var stream = GetOrLoadSfx(name);
        if (stream is null) return;

        _sfxLastPlayedMs[name] = nowMs;
        int slot = PickSfxSlot();
        var player = _sfxPool[slot];
        player.Stream = stream;
        player.PitchScale = randomizePitch ? _rng.RandfRange(0.94f, 1.06f) : 1.0f;
        player.Play();
        _slotStamp[slot] = ++_playCounter;
    }

    private int PickSfxSlot()
    {
        int oldestIdx = 0;
        long oldestStamp = long.MaxValue;
        for (int i = 0; i < _sfxPool.Count; i++)
        {
            if (!_sfxPool[i].Playing)
                return i;
            if (_slotStamp[i] < oldestStamp)
            {
                oldestStamp = _slotStamp[i];
                oldestIdx = i;
            }
        }
        return oldestIdx;
    }

    private AudioStream? GetOrLoadSfx(string name)
    {
        if (_sfxClips.TryGetValue(name, out var cached))
            return cached;

        var synth = ProceduralAudioSynth.CreateSfx(name);
        if (synth is not null)
            _sfxClips[name] = synth;
        return synth;
    }

    private AudioStream? GetOrLoadBgm(string trackName, bool forceReload, bool suppressIndividualLog = false)
    {
        if (!forceReload && _bgmClips.TryGetValue(trackName, out var cached))
            return cached;

        string? bgmDir = AudioStreamLoader.ResolveAudioSubdir(_assetsRoot, "BGM", "bgm");
        var diskStream = AudioStreamLoader.LoadAudioWithSource(
            bgmDir ?? "",
            trackName,
            loop: true,
            out var source,
            resFallbackDir: "res://Assets/Audio/bgm");
        var stream = diskStream ?? ProceduralAudioSynth.CreateBgmLoop(trackName);
        _bgmSources[trackName] = source;

        if (!suppressIndividualLog && (forceReload || _loggedBgmTracks.Add(trackName)))
        {
            string label = source switch
            {
                AudioLoadSource.LoadedOgg => "LOADED (.ogg)",
                AudioLoadSource.LoadedWav => "LOADED (.wav)",
                _ => "FALLBACK (synth)"
            };
            GD.Print($"[AudioManager] BGM '{trackName}': {label} ({stream?.GetLength() ?? 0.0:F2}s)");
        }

        if (stream is not null)
            _bgmClips[trackName] = stream;
        return stream;
    }

    public static string ResolveBattleBgm(string stageId, bool isBossMode, int bossPhase)
    {
        if (isBossMode && bossPhase >= 2) return "bgm_boss_p2";
        if (isBossMode || string.Equals(stageId, "sword_tomb_01", StringComparison.OrdinalIgnoreCase)) return "bgm_boss_p1";
        if (string.Equals(stageId, "bamboo_grove_01", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(stageId, "thunder_peak_01", StringComparison.OrdinalIgnoreCase))
            return "bgm_duel_fierce";
        return "bgm_duel_calm";
    }

    private float ComputeTargetDuckDb()
    {
        float target = 0f;
        if (_duckMatchEnd || _duckKoSlowMo) target = Mathf.Min(target, -4.0f);
        if (_duckSuperFreeze || _duckBossTimer > 0f) target = Mathf.Min(target, -4.5f);
        if (_duckPause) target = Mathf.Min(target, -6.0f);
        return target;
    }

    private static float GainToDb(float gain)
        => Mathf.LinearToDb(Mathf.Max(gain, 0.0001f));
}
