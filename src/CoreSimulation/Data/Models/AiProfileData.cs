using CoreSimulation.Math;

namespace CoreSimulation.Data.Models;

/// <summary>
/// Immutable deterministic AI profile loaded from Assets/Data/ai_profiles.json.
/// All probabilities are stored as integer permille (0..1000) to avoid floating-point math.
/// </summary>
public sealed class AiProfileDef
{
    public required ushort ProfileId { get; init; }
    public required string ProfileName { get; init; }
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

    public AiProfileCatalogData(AiProfileDef[] profiles)
    {
        Profiles = profiles;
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

    public bool TryGetByName(string name, StringIdRegistry registry, out AiProfileDef? def)
    {
        if (registry.TryGetId(name, out ushort id))
            return TryGet(id, out def);
        def = null;
        return false;
    }
}
