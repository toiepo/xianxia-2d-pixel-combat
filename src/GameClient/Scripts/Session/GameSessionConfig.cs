using CoreSimulation.Simulation;
using Godot;

namespace GameClient.Session;

/// <summary>
/// Autoload session configuration shared between MainMenu and BattleGreybox.
/// Provides safe defaults when BattleGreybox.tscn is launched directly for dev debugging.
/// </summary>
public partial class GameSessionConfig : Node
{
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
        ApplyAudioSettings();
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
