using CoreSimulation.Simulation;
using Godot;

namespace GameClient.Session;

/// <summary>
/// Autoload session &amp; persistent user settings configuration (user://settings.cfg).
/// Handles Alt+Enter fullscreen toggle globally at _Input priority so menus never fire ui_accept.
/// </summary>
public partial class GameSessionConfig : Node
{
    private const string SettingsPath = "user://settings.cfg";

    public static GameSessionConfig Instance { get; private set; } = null!;

    public string P1CharacterId { get; set; } = "sword_cultivator_01";
    public string P2CharacterId { get; set; } = "sword_cultivator_01";
    public string SelectedCharacterId
    {
        get => P1CharacterId;
        set => P1CharacterId = value;
    }
    public BattleMode SelectedBattleMode { get; set; } = BattleMode.PvPLocal;
    public bool VsAiEnabled { get; set; } = false;
    public bool RandomizeP2 { get; set; } = false;
    public string AiDifficulty { get; set; } = "normal";
    public string BossConfigRelPath { get; set; } = "Characters/boss_sword_demon_01/boss_config.json";
    public string StageId { get; set; } = "cloud_pavilion_01";
    public bool RandomizeStage { get; set; } = false;
    public bool OpenModeSelectOnMenu { get; set; } = false;

    public bool VfxHighQuality { get; set; } = true;
    public bool SimulateSafeArea20x9 { get; set; } = false;
    public bool IsFullscreen { get; set; } = false;
    public bool VSyncEnabled { get; set; } = true;

    public float MasterVolume { get; set; } = 0.85f;
    public float BgmVolume { get; set; } = 0.65f;
    public float SfxVolume { get; set; } = 0.85f;

    public static GameSessionConfig GetOrCreateFallback()
    {
        if (Instance is not null) return Instance;
        var fallback = new GameSessionConfig();
        Instance = fallback;
        return fallback;
    }

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        LoadSettings();
        ApplyAudioSettings();
        ApplyDisplaySettings();
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo &&
            key.AltPressed && key.Keycode is Key.Enter or Key.KpEnter)
        {
            IsFullscreen = !IsFullscreen;
            ApplyDisplaySettings();
            SaveSettings();
            GetViewport()?.SetInputAsHandled();
        }
    }

    public void LoadSettings()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(SettingsPath) != Error.Ok) return;

        MasterVolume = Mathf.Clamp((float)cfg.GetValue("audio", "master", MasterVolume), 0f, 1f);
        BgmVolume = Mathf.Clamp((float)cfg.GetValue("audio", "bgm", BgmVolume), 0f, 1f);
        SfxVolume = Mathf.Clamp((float)cfg.GetValue("audio", "sfx", SfxVolume), 0f, 1f);

        VfxHighQuality = (bool)cfg.GetValue("video", "vfx_high", VfxHighQuality);
        IsFullscreen = (bool)cfg.GetValue("video", "fullscreen", IsFullscreen);
        VSyncEnabled = (bool)cfg.GetValue("video", "vsync", VSyncEnabled);
    }

    public void SaveSettings()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("audio", "master", MasterVolume);
        cfg.SetValue("audio", "bgm", BgmVolume);
        cfg.SetValue("audio", "sfx", SfxVolume);

        cfg.SetValue("video", "vfx_high", VfxHighQuality);
        cfg.SetValue("video", "fullscreen", IsFullscreen);
        cfg.SetValue("video", "vsync", VSyncEnabled);
        cfg.Save(SettingsPath);
    }

    public void ApplyDisplaySettings()
    {
        if (OS.HasFeature("web")) return;
        DisplayServer.WindowSetMode(IsFullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetVsyncMode(VSyncEnabled ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
    }

    public void ApplyAudioSettings()
    {
        SetBusVolume("Master", MasterVolume);
        SetBusVolume("BGM", BgmVolume);
        SetBusVolume("SFX", SfxVolume);
    }

    public static void SetBusVolume(string busName, float linear01)
    {
        int busIdx = AudioServer.GetBusIndex(busName);
        if (busIdx < 0) return;

        float clamped = Mathf.Clamp(linear01, 0f, 1f);
        if (clamped <= 0.0001f)
        {
            AudioServer.SetBusMute(busIdx, true);
            AudioServer.SetBusVolumeDb(busIdx, -80f);
        }
        else
        {
            AudioServer.SetBusMute(busIdx, false);
            AudioServer.SetBusVolumeDb(busIdx, Mathf.LinearToDb(clamped));
        }
    }
}
