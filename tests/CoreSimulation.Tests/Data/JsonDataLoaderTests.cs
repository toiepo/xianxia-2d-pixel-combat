using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Math;
using Xunit;

namespace CoreSimulation.Tests.Data;

public class JsonDataLoaderTests
{
    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void LoadsSampleJsonFiles_WithExpectedMappingsAndDefaults()
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg);
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg);
        var moves = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "moveset.json"), reg);

        Assert.True(arena.Success, arena.Error);
        Assert.True(stats.Success, stats.Error);
        Assert.True(moves.Success, moves.Error);

        Assert.Equal(FixedInt.FromInt(26), arena.Value!.MaxPlayerSeparation);
        Assert.Equal(2, arena.Value.Platforms.Length);
        Assert.Equal(FixedInt.FromInt(-5), arena.Value.Platforms[0].CenterX);
        Assert.Equal(FixedInt.FromInt(5), arena.Value.Platforms[1].CenterX);

        Assert.Equal(FixedInt.FromInt(35), stats.Value!.Pvp.GroundFriction);
        Assert.True(reg.TryGetId("atk_1", out var atk1Id) && atk1Id > 0);
        Assert.True(reg.TryGetId("atk_2", out var atk2Id) && atk2Id > 0);
        Assert.True(reg.TryGetId("atk_3", out var atk3Id) && atk3Id > 0);

        Assert.True(moves.Value!.TryGetMove(atk1Id, out var atk1));
        Assert.True(moves.Value.TryGetMove(atk2Id, out var atk2));
        Assert.True(moves.Value.TryGetMove(atk3Id, out var atk3));
        Assert.False(atk1!.IsChainOnly);
        Assert.True(atk2!.IsChainOnly);
        Assert.True(atk3!.IsChainOnly);

        // skill_1 omits is_chain_only and spawn_anchor -> defaults must be false and Caster.
        Assert.True(reg.TryGetId("skill_1", out var skill1Id));
        Assert.True(moves.Value.TryGetMove(skill1Id, out var skill1));
        Assert.False(skill1!.IsChainOnly);
        var spawnProj = Assert.Single(skill1.TimelineEvents, e => e.Type == TimelineEventType.SpawnProjectile);
        Assert.Equal(SpawnAnchor.Caster, spawnProj.SpawnAnchor);

        // ult_cast uses FloorBelowCaster.
        Assert.True(reg.TryGetId("ult_cast", out var ultId));
        Assert.True(moves.Value.TryGetMove(ultId, out var ult));
        Assert.All(ult!.TimelineEvents.Where(e => e.Type == TimelineEventType.SpawnProjectile),
            e => Assert.Equal(SpawnAnchor.FloorBelowCaster, e.SpawnAnchor));
    }

    [Fact]
    public void ReloadWithInvalidJson_ReturnsFailureWithoutThrowing()
    {
        var reg = new StringIdRegistry();
        var arenaRes = JsonDataLoader.LoadArenaFromJson("{ bad json", reg);
        var statsRes = JsonDataLoader.LoadStatsFromJson("{", reg);
        var moveRes = JsonDataLoader.LoadMovesetFromJson("not-json", reg);

        Assert.False(arenaRes.Success);
        Assert.False(statsRes.Success);
        Assert.False(moveRes.Success);
    }

    [Fact]
    public void LoadsProjectilesJson_AndHandlesMalformedJsonSafely()
    {
        var reg = new StringIdRegistry();
        var path = Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "projectiles.json");
        var res = JsonDataLoader.LoadProjectilesFromFile(path, reg);

        Assert.True(res.Success, res.Error);
        Assert.True(reg.TryGetId("sword_wave_01", out var waveId));
        Assert.True(reg.TryGetId("sword_rain_pillar", out var pillarId));
        Assert.True(res.Value!.TryGet(waveId, out var wave));
        Assert.True(res.Value.TryGet(pillarId, out var pillar));

        Assert.Equal(ProjectileBehavior.Linear, wave!.Behavior);
        Assert.True(wave.ParryReflects);
        Assert.Equal(ProjectileBehavior.StationaryAoe, pillar!.Behavior);
        Assert.Equal(10, pillar.StartupFrames);
        Assert.Equal(30, pillar.LifetimeFrames);
        Assert.Equal(8, pillar.HitIntervalFrames);

        var bad = JsonDataLoader.LoadProjectilesFromJson("{invalid", reg);
        Assert.False(bad.Success);
    }
}
