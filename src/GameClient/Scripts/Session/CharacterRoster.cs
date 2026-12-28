using CoreSimulation.Data.Models;
using Godot;

namespace GameClient.Session;

public sealed class CharacterEntry
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string ShortTag { get; init; }
    public required string AvatarRelPath { get; init; }
    public required Color AccentColor { get; init; }
    public PaletteTintData? PaletteOverride { get; init; }
}

/// <summary>
/// Central roster metadata for selectable fighters and Boss portrait in CharacterSelectPanel &amp; HUD.
/// </summary>
public static class CharacterRoster
{
    public static readonly CharacterEntry[] Playable =
    {
        new()
        {
            Id = "sword_cultivator_01",
            DisplayName = "Thanh Vân Kiếm Tu",
            ShortTag = "Cân bằng • Kiếm khí",
            AvatarRelPath = "Characters/sword_cultivator_01/avatar.png",
            AccentColor = new Color(0.28f, 0.85f, 0.92f),
            PaletteOverride = null
        },
        new()
        {
            Id = "dark_sword_01",
            DisplayName = "Hắc Kiếm Tu",
            ShortTag = "Tốc độ • 3-Hit Lướt",
            AvatarRelPath = "Characters/dark_sword_01/avatar.png",
            AccentColor = new Color(0.68f, 0.44f, 0.92f),
            PaletteOverride = new PaletteTintData(110, 62, 168, 720, 175, 130, 255)
        }
    };

    public static readonly CharacterEntry Boss = new()
    {
        Id = "boss_sword_demon_01",
        DisplayName = "Huyết Kiếm Ma",
        ShortTag = "BOSS • 2 Giai Đoạn",
        AvatarRelPath = "Characters/boss_sword_demon_01/avatar.png",
        AccentColor = new Color(0.88f, 0.28f, 0.30f),
        PaletteOverride = null
    };

    public static CharacterEntry FindById(string id)
    {
        foreach (var entry in Playable)
            if (string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase))
                return entry;
        return Playable[0];
    }

    public static string PickRandomId(RandomNumberGenerator rng)
        => Playable[rng.RandiRange(0, Playable.Length - 1)].Id;

    public static Texture2D? LoadAvatar(string assetsRoot, string relPath)
    {
        string absPath = Path.Combine(assetsRoot, relPath);
        if (!File.Exists(absPath)) return null;
        var img = new Image();
        return img.Load(absPath) == Error.Ok ? ImageTexture.CreateFromImage(img) : null;
    }
}
