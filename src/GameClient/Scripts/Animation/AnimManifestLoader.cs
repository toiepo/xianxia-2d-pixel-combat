using System.Text.Json;
using System.Text.Json.Serialization;
using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using Godot;

namespace GameClient.Animation;

public sealed class AnimClip
{
    public required bool Loop { get; init; }
    public required int[] FrameByTick { get; init; }

    public int SampleFrameIndex(int stateFrame)
    {
        if (FrameByTick.Length == 0) return 0;
        if (stateFrame < 0) stateFrame = 0;
        if (Loop)
            return FrameByTick[stateFrame % FrameByTick.Length];
        return stateFrame >= FrameByTick.Length ? FrameByTick[^1] : FrameByTick[stateFrame];
    }
}

/// <summary>
/// Pre-indexed animation manifest allowing zero-string per-tick lookups from FighterState.
/// </summary>
public sealed class AnimManifest
{
    public required string SpriteSheetRelPath { get; init; }
    public required int FrameWidth { get; init; }
    public required int FrameHeight { get; init; }
    public required Vector2 Pivot { get; init; }
    public required float RenderScale { get; init; } = 1.0f;
    public required int Columns { get; init; }
    public required Dictionary<string, AnimClip> ClipsByName { get; init; }
    public required AnimClip?[] ByFighterState { get; init; }
    public required Dictionary<ushort, AnimClip> ByMoveId { get; init; }
    public AnimClip? UltFreezePoseClip { get; init; }

    public Rect2 GetFrameRect(int frameIndex)
    {
        int col = Columns > 0 ? frameIndex % Columns : frameIndex;
        int row = Columns > 0 ? frameIndex / Columns : 0;
        return new Rect2(col * FrameWidth, row * FrameHeight, FrameWidth, FrameHeight);
    }

    public AnimClip? ResolveClip(FighterStateId state, ushort moveId)
    {
        if (state == FighterStateId.Move && ByMoveId.TryGetValue(moveId, out var moveClip))
            return moveClip;

        int idx = (int)state;
        if (idx >= 0 && idx < ByFighterState.Length && ByFighterState[idx] is AnimClip stateClip)
            return stateClip;

        return ClipsByName.GetValueOrDefault("idle");
    }
}

public static class AnimManifestLoader
{
    private sealed class ManifestDto
    {
        [JsonPropertyName("sprite_sheet")] public string SpriteSheet { get; set; } = "";
        [JsonPropertyName("frame_size")] public SizeDto FrameSize { get; set; } = new();
        [JsonPropertyName("pivot")] public PivotDto Pivot { get; set; } = new();
        [JsonPropertyName("render_scale")] public float RenderScale { get; set; } = 1.0f;
        [JsonPropertyName("animations")] public Dictionary<string, ClipDto> Animations { get; set; } = new();
    }

    private sealed class SizeDto
    {
        [JsonPropertyName("w")] public int W { get; set; } = 64;
        [JsonPropertyName("h")] public int H { get; set; } = 64;
    }

    private sealed class PivotDto
    {
        [JsonPropertyName("x")] public float X { get; set; } = 32f;
        [JsonPropertyName("y")] public float Y { get; set; } = 64f;
    }

    private sealed class ClipDto
    {
        [JsonPropertyName("loop")] public bool Loop { get; set; }
        [JsonPropertyName("frames")] public List<FrameDto> Frames { get; set; } = new();
    }

    private sealed class FrameDto
    {
        [JsonPropertyName("index")] public int Index { get; set; }
        [JsonPropertyName("ticks")] public int Ticks { get; set; } = 1;
    }

    public static (bool Success, AnimManifest? Manifest, string? Error) LoadFromFile(
        string manifestPath,
        int sheetPixelWidth,
        MovesetData moveset,
        StringIdRegistry registry)
    {
        try
        {
            if (!File.Exists(manifestPath))
                return (false, null, $"anim_manifest.json not found: {manifestPath}");

            var dto = JsonSerializer.Deserialize<ManifestDto>(File.ReadAllText(manifestPath))
                ?? throw new InvalidDataException("anim_manifest.json deserialized to null.");

            var clips = new Dictionary<string, AnimClip>(StringComparer.Ordinal);
            foreach (var (name, clipDto) in dto.Animations)
            {
                var expanded = new List<int>();
                foreach (var f in clipDto.Frames)
                {
                    int count = System.Math.Max(1, f.Ticks);
                    for (int i = 0; i < count; i++)
                        expanded.Add(f.Index);
                }
                clips[name] = new AnimClip { Loop = clipDto.Loop, FrameByTick = expanded.ToArray() };
            }

            var byState = new AnimClip?[32];
            MapState(byState, FighterStateId.Idle, clips, "idle");
            MapState(byState, FighterStateId.Run, clips, "run");
            MapState(byState, FighterStateId.JumpUp, clips, "jump_up");
            MapState(byState, FighterStateId.Fall, clips, "fall");
            MapState(byState, FighterStateId.Dash, clips, "dash");
            MapState(byState, FighterStateId.Guard, clips, "guard");
            MapState(byState, FighterStateId.Blockstun, clips, "blockstun");
            MapState(byState, FighterStateId.ParryWindow, clips, "parry");
            MapState(byState, FighterStateId.ParryWhiff, clips, "guard");
            MapState(byState, FighterStateId.ParrySuccess, clips, "parry");
            MapState(byState, FighterStateId.GuardBreak, clips, "hit");
            MapState(byState, FighterStateId.Clash, clips, "parry");
            MapState(byState, FighterStateId.Hitstun, clips, "hit");
            MapState(byState, FighterStateId.AirHitstun, clips, "air_hit");
            MapState(byState, FighterStateId.Knockdown, clips, "knockdown");
            MapState(byState, FighterStateId.Getup, clips, "getup");
            MapState(byState, FighterStateId.Victory, clips, "victory");
            MapState(byState, FighterStateId.Defeat, clips, "defeat");

            var byMove = new Dictionary<ushort, AnimClip>(moveset.Moves.Length);
            foreach (var m in moveset.Moves)
            {
                string animName = registry.GetName(m.AnimStateId);
                if (clips.TryGetValue(animName, out var clip))
                    byMove[m.MoveId] = clip;
            }

            int fw = System.Math.Max(1, dto.FrameSize.W);
            int cols = System.Math.Max(1, sheetPixelWidth / fw);

            return (true, new AnimManifest
            {
                SpriteSheetRelPath = dto.SpriteSheet,
                FrameWidth = fw,
                FrameHeight = System.Math.Max(1, dto.FrameSize.H),
                Pivot = new Vector2(dto.Pivot.X, dto.Pivot.Y),
                RenderScale = dto.RenderScale > 0f ? dto.RenderScale : 1.0f,
                Columns = cols,
                ClipsByName = clips,
                ByFighterState = byState,
                ByMoveId = byMove,
                UltFreezePoseClip = clips.GetValueOrDefault("ult_freeze_pose")
            }, null);
        }
        catch (Exception ex)
        {
            return (false, null, $"anim_manifest.json error: {ex.Message}");
        }
    }

    private static void MapState(AnimClip?[] table, FighterStateId state, Dictionary<string, AnimClip> clips, string name)
    {
        if (clips.TryGetValue(name, out var clip))
            table[(int)state] = clip;
    }
}
