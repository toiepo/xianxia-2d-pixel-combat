using System.Text.Json;
using System.Text.Json.Serialization;
using CoreSimulation.Data.Models;
using CoreSimulation.Math;

namespace CoreSimulation.Data;

/// <summary>
/// Loads ai_profiles.json and boss_config.json into immutable FixedInt / permille models.
/// Returns LoadResult so hot-reload never crashes.
/// </summary>
public static class AiAndBossJsonLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private sealed class AiProfilesDto
    {
        [JsonPropertyName("profiles")] public List<AiProfileDto> Profiles { get; set; } = new();
        [JsonPropertyName("character_overrides")] public Dictionary<string, AiProfileDto>? CharacterOverrides { get; set; }
    }

    private sealed class AiProfileDto
    {
        [JsonPropertyName("profile_id")] public string ProfileId { get; set; } = "";
        [JsonPropertyName("style")] public string Style { get; set; } = "default";
        [JsonPropertyName("reaction_delay_frames")] public int ReactionDelayFrames { get; set; } = 12;
        [JsonPropertyName("aggression")] public decimal Aggression { get; set; } = 0.5m;
        [JsonPropertyName("guard_rate")] public decimal GuardRate { get; set; } = 0.5m;
        [JsonPropertyName("parry_rate")] public decimal ParryRate { get; set; } = 0.1m;
        [JsonPropertyName("anti_air_rate")] public decimal AntiAirRate { get; set; } = 0.3m;
        [JsonPropertyName("combo_confirm_rate")] public decimal ComboConfirmRate { get; set; } = 0.5m;
        [JsonPropertyName("skill_usage_rate")] public decimal SkillUsageRate { get; set; } = 0.4m;
        [JsonPropertyName("spacing_min")] public decimal SpacingMin { get; set; } = 1.8m;
        [JsonPropertyName("spacing_max")] public decimal SpacingMax { get; set; } = 4.0m;
    }

    private sealed class BossConfigDto
    {
        [JsonPropertyName("boss_id")] public string BossId { get; set; } = "";
        [JsonPropertyName("display_name")] public string DisplayName { get; set; } = "";
        [JsonPropertyName("base_character_id")] public string BaseCharacterId { get; set; } = "";
        [JsonPropertyName("max_hp")] public int MaxHp { get; set; } = 1800;
        [JsonPropertyName("qi_gain_multiplier")] public decimal QiGainMultiplier { get; set; } = 1.0m;
        [JsonPropertyName("phase2_hp_threshold_percent")] public int Phase2HpThresholdPercent { get; set; } = 50;
        [JsonPropertyName("phase2_damage_multiplier")] public decimal Phase2DamageMultiplier { get; set; } = 1.25m;
        [JsonPropertyName("phase2_cooldown_scale")] public decimal Phase2CooldownScale { get; set; } = 0.7m;
        [JsonPropertyName("phase2_freeze_frames")] public int Phase2FreezeFrames { get; set; } = 24;
        [JsonPropertyName("phase1_ai_profile")] public string Phase1AiProfile { get; set; } = "boss_phase_1";
        [JsonPropertyName("phase2_ai_profile")] public string Phase2AiProfile { get; set; } = "boss_phase_2";
        [JsonPropertyName("phase1_palette")] public PaletteDto Phase1Palette { get; set; } = new();
        [JsonPropertyName("phase2_palette")] public PaletteDto Phase2Palette { get; set; } = new();
    }

    private sealed class PaletteDto
    {
        [JsonPropertyName("tint_r")] public int TintR { get; set; } = 180;
        [JsonPropertyName("tint_g")] public int TintG { get; set; } = 60;
        [JsonPropertyName("tint_b")] public int TintB { get; set; } = 60;
        [JsonPropertyName("tint_strength")] public decimal TintStrength { get; set; } = 0.5m;
        [JsonPropertyName("rim_r")] public int RimR { get; set; } = 255;
        [JsonPropertyName("rim_g")] public int RimG { get; set; } = 100;
        [JsonPropertyName("rim_b")] public int RimB { get; set; } = 100;
    }

    public static LoadResult<AiProfileCatalogData> LoadAiProfilesFromFile(string path, StringIdRegistry registry)
        => LoadFromFile(path, json => LoadAiProfilesFromJson(json, registry));

    public static LoadResult<AiProfileCatalogData> LoadAiProfilesFromJson(string json, StringIdRegistry registry)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<AiProfilesDto>(json, Options)
                ?? throw new InvalidDataException("ai_profiles.json deserialized to null.");

            var profiles = new AiProfileDef[dto.Profiles.Count];
            for (int i = 0; i < dto.Profiles.Count; i++)
            {
                var p = dto.Profiles[i];
                if (string.IsNullOrWhiteSpace(p.ProfileId))
                    throw new InvalidDataException($"ai_profiles.json profile[{i}] missing profile_id.");

                profiles[i] = MapAiProfile(p, registry, p.ProfileId);
            }

            Dictionary<string, AiProfileDef>? overrides = null;
            if (dto.CharacterOverrides is not null && dto.CharacterOverrides.Count > 0)
            {
                overrides = new Dictionary<string, AiProfileDef>(StringComparer.OrdinalIgnoreCase);
                foreach (var (charId, ovDto) in dto.CharacterOverrides)
                {
                    string name = string.IsNullOrWhiteSpace(ovDto.ProfileId) ? charId : ovDto.ProfileId;
                    overrides[charId] = MapAiProfile(ovDto, registry, name);
                }
            }

            return LoadResult<AiProfileCatalogData>.Ok(new AiProfileCatalogData(profiles, overrides));
        }
        catch (Exception ex) { return LoadResult<AiProfileCatalogData>.Fail($"ai_profiles.json error: {ex.Message}"); }
    }

    private static AiProfileDef MapAiProfile(AiProfileDto p, StringIdRegistry registry, string name) => new()
    {
        ProfileId = registry.Register(name),
        ProfileName = name,
        Style = ParseAiStyle(p.Style),
        ReactionDelayFrames = System.Math.Max(0, p.ReactionDelayFrames),
        AggressionPermille = ToPermille(p.Aggression),
        GuardRatePermille = ToPermille(p.GuardRate),
        ParryRatePermille = ToPermille(p.ParryRate),
        AntiAirRatePermille = ToPermille(p.AntiAirRate),
        ComboConfirmRatePermille = ToPermille(p.ComboConfirmRate),
        SkillUsageRatePermille = ToPermille(p.SkillUsageRate),
        SpacingMin = FixedInt.FromDecimal(p.SpacingMin),
        SpacingMax = FixedInt.FromDecimal(p.SpacingMax)
    };

    private static AiStyle ParseAiStyle(string? style) => style?.ToLowerInvariant() switch
    {
        "spear_midrange" => AiStyle.SpearMidrange,
        "lotus_zoner" => AiStyle.LotusZoner,
        _ => AiStyle.Default
    };

    public static LoadResult<BossConfigData> LoadBossConfigFromFile(string path, StringIdRegistry registry)
        => LoadFromFile(path, json => LoadBossConfigFromJson(json, registry));

    public static LoadResult<BossConfigData> LoadBossConfigFromJson(string json, StringIdRegistry registry)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<BossConfigDto>(json, Options)
                ?? throw new InvalidDataException("boss_config.json deserialized to null.");
            if (string.IsNullOrWhiteSpace(dto.BossId))
                throw new InvalidDataException("boss_config.json missing boss_id.");

            return LoadResult<BossConfigData>.Ok(new BossConfigData
            {
                BossId = registry.Register(dto.BossId),
                BossName = dto.BossId,
                DisplayName = dto.DisplayName,
                BaseCharacterId = dto.BaseCharacterId,
                MaxHp = System.Math.Max(1, dto.MaxHp),
                QiGainMultiplier = FixedInt.FromDecimal(dto.QiGainMultiplier),
                Phase2HpThresholdPercent = System.Math.Clamp(dto.Phase2HpThresholdPercent, 1, 99),
                Phase2DamageMultiplier = FixedInt.FromDecimal(dto.Phase2DamageMultiplier),
                Phase2CooldownScale = FixedInt.FromDecimal(dto.Phase2CooldownScale),
                Phase2FreezeFrames = System.Math.Max(0, dto.Phase2FreezeFrames),
                Phase1AiProfileId = registry.Register(dto.Phase1AiProfile),
                Phase2AiProfileId = registry.Register(dto.Phase2AiProfile),
                Phase1Palette = MapPalette(dto.Phase1Palette),
                Phase2Palette = MapPalette(dto.Phase2Palette)
            });
        }
        catch (Exception ex) { return LoadResult<BossConfigData>.Fail($"boss_config.json error: {ex.Message}"); }
    }

    private static PaletteTintData MapPalette(PaletteDto p) => new(
        (byte)System.Math.Clamp(p.TintR, 0, 255),
        (byte)System.Math.Clamp(p.TintG, 0, 255),
        (byte)System.Math.Clamp(p.TintB, 0, 255),
        ToPermille(p.TintStrength),
        (byte)System.Math.Clamp(p.RimR, 0, 255),
        (byte)System.Math.Clamp(p.RimG, 0, 255),
        (byte)System.Math.Clamp(p.RimB, 0, 255));

    private static int ToPermille(decimal ratio)
        => System.Math.Clamp((int)decimal.Round(ratio * 1000m), 0, 1000);

    private static LoadResult<T> LoadFromFile<T>(string path, Func<string, LoadResult<T>> parse)
    {
        try
        {
            if (!File.Exists(path))
                return LoadResult<T>.Fail($"File not found: {path}");
            return parse(File.ReadAllText(path));
        }
        catch (Exception ex) { return LoadResult<T>.Fail($"IO error reading '{path}': {ex.Message}"); }
    }
}
