using CoreSimulation.Math;

namespace CoreSimulation.Data.Models;

public enum AiStyle : byte
{
    Default = 0,
    SpearMidrange = 1,
    LotusZoner = 2
}

/// <summary>
/// Immutable deterministic AI profile loaded from Assets/Data/ai_profiles.json.
/// All probabilities are stored as integer permille (0..1000) to avoid floating-point math.
/// </summary>
public sealed class AiProfileDef
{
    public required ushort ProfileId { get; init; }
    public required string ProfileName { get; init; }
    public AiStyle Style { get; init; } = AiStyle.Default;
    public required int ReactionDelayFrames { get; init; }
    public required int AggressionPermille { get; init; }
    public required int GuardRatePermille { get; init; }
    public required int ParryRatePermille { get; init; }
    public required int AntiAirRatePermille { get; init; }
    public required int ComboConfirmRatePermille { get; init; }
    public required int SkillUsageRatePermille { get; init; }
    public required FixedInt SpacingMin { get; init; }
    public required FixedInt SpacingMax { get; init; }
}

public sealed class AiProfileCatalogData
{
    public static readonly AiProfileCatalogData Empty = new([]);

    public AiProfileDef[] Profiles { get; }
    public IReadOnlyDictionary<string, AiProfileDef> CharacterOverrides { get; }
    private readonly Dictionary<(ushort ProfileId, string CharacterId), AiProfileDef> _resolvedCache = new();

    public AiProfileCatalogData(AiProfileDef[] profiles, Dictionary<string, AiProfileDef>? characterOverrides = null)
    {
        Profiles = profiles;
        CharacterOverrides = characterOverrides is not null
            ? new Dictionary<string, AiProfileDef>(characterOverrides, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, AiProfileDef>(StringComparer.OrdinalIgnoreCase);

        // Pre-blend all (profileId, characterId) overrides at load time for strict 0-byte GC at 60Hz.
        if (characterOverrides is not null)
        {
            foreach (var baseDef in profiles)
            {
                if (string.IsNullOrEmpty(baseDef.ProfileName) ||
                    baseDef.ProfileName.StartsWith("boss_", StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (var (charId, ov) in characterOverrides)
                {
                    _resolvedCache[(baseDef.ProfileId, charId)] = new AiProfileDef
                    {
                        ProfileId = baseDef.ProfileId,
                        ProfileName = baseDef.ProfileName,
                        Style = ov.Style,
                        ReactionDelayFrames = baseDef.ReactionDelayFrames,
                        AggressionPermille = baseDef.AggressionPermille,
                        GuardRatePermille = baseDef.GuardRatePermille,
                        ParryRatePermille = baseDef.ParryRatePermille,
                        AntiAirRatePermille = baseDef.AntiAirRatePermille,
                        ComboConfirmRatePermille = baseDef.ComboConfirmRatePermille,
                        SkillUsageRatePermille = System.Math.Max(baseDef.SkillUsageRatePermille, ov.SkillUsageRatePermille),
                        SpacingMin = ov.SpacingMin,
                        SpacingMax = ov.SpacingMax
                    };
                }
            }
        }
    }

    public bool TryGet(ushort profileId, out AiProfileDef? def)
    {
        if (profileId != 0)
        {
            for (int i = 0; i < Profiles.Length; i++)
            {
                if (Profiles[i].ProfileId == profileId)
                {
                    def = Profiles[i];
                    return true;
                }
            }
        }
        def = null;
        return false;
    }

    /// <summary>
    /// Zero-allocation lookup of pre-blended character AI profile override, with fallback to base profile.
    /// </summary>
    public bool TryResolveForCharacter(ushort profileId, string? characterId, out AiProfileDef? def)
    {
        if (!string.IsNullOrEmpty(characterId))
        {
            if (_resolvedCache.TryGetValue((profileId, characterId), out var cached))
            {
                def = cached;
                return true;
            }
            if (!TryGet(profileId, out _) && CharacterOverrides.TryGetValue(characterId, out var ov))
            {
                def = ov;
                return true;
            }
        }
        return TryGet(profileId, out def);
    }

    public bool TryGetByName(string name, StringIdRegistry registry, out AiProfileDef? def)
    {
        if (registry.TryGetId(name, out ushort id))
            return TryGet(id, out def);
        def = null;
        return false;
    }
}
