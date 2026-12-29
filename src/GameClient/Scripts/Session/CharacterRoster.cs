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
    public required Color QiBarColor { get; init; }
    public PaletteTintData? PaletteOverride { get; init; }
    public PaletteTintData? FallbackAtlasTint { get; init; }
    public PaletteTintData? MirrorP2Palette { get; init; }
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
            DisplayName = "Azure Swordsman",
            ShortTag = "Balanced • Sword Qi",
            AvatarRelPath = "Characters/sword_cultivator_01/avatar.png",
            AccentColor = new Color(0.28f, 0.85f, 0.90f),
            QiBarColor = new Color(0.22f, 0.62f, 0.86f),
            PaletteOverride = null
        },
        new()
        {
            Id = "dark_sword_01",
            DisplayName = "Obsidian Swordsman",
            ShortTag = "Agile • Shadow Dash",
            AvatarRelPath = "Characters/dark_sword_01/avatar.png",
            AccentColor = new Color(0.68f, 0.44f, 0.88f),
            QiBarColor = new Color(0.56f, 0.36f, 0.82f),
            PaletteOverride = new PaletteTintData(110, 62, 168, 720, 175, 130, 255)
        },
        new()
        {
            Id = "thunder_spear_01",
            DisplayName = "Thunder Lancer",
            ShortTag = "Long Range • Lightning",
            AvatarRelPath = "Characters/thunder_spear_01/avatar.png",
            AccentColor = new Color(0.72f, 0.52f, 0.90f),
            QiBarColor = new Color(0.54f, 0.38f, 0.84f),
            PaletteOverride = null,
            FallbackAtlasTint = new PaletteTintData(168, 152, 224, 620, 190, 145, 255),
            MirrorP2Palette = new PaletteTintData(200, 58, 118, 860, 120, 210, 255)
        }
    };

    public static readonly CharacterEntry Boss = new()
    {
        Id = "boss_sword_demon_01",
        DisplayName = "Bloodblade Demon Lord",
        ShortTag = "BOSS • 2 Phases",
        AvatarRelPath = "Characters/boss_sword_demon_01/avatar.png",
        AccentColor = new Color(0.88f, 0.28f, 0.30f),
        QiBarColor = new Color(0.82f, 0.24f, 0.28f),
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
