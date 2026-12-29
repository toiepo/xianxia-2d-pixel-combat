using CoreSimulation.Data.Models;
using Godot;

namespace GameClient.Session;

public sealed class CharacterEntry
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string ShortTag { get; init; }
    public required string AvatarRelPath { get; init; }
    public string? PortraitRelPath { get; init; }
    public int Pwr { get; init; } = 3;
    public int Spd { get; init; } = 3;
    public int Rng { get; init; } = 3;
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
            Pwr = 3, Spd = 3, Rng = 3,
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
            Pwr = 3, Spd = 4, Rng = 3,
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
            Pwr = 4, Spd = 4, Rng = 4,
            AccentColor = new Color(0.72f, 0.52f, 0.90f),
            QiBarColor = new Color(0.54f, 0.38f, 0.84f),
            PaletteOverride = null,
            FallbackAtlasTint = new PaletteTintData(168, 152, 224, 620, 190, 145, 255),
            MirrorP2Palette = new PaletteTintData(200, 58, 118, 860, 120, 210, 255)
        },
        new()
        {
            Id = "lotus_fan_01",
            DisplayName = "Lotus Fan",
            ShortTag = "Zoner • Air Control",
            AvatarRelPath = "Characters/lotus_fan_01/portrait.png",
            PortraitRelPath = "Characters/lotus_fan_01/portrait.png",
            Pwr = 2, Spd = 4, Rng = 5,
            AccentColor = new Color(0.90f, 0.54f, 0.74f),
            QiBarColor = new Color(0.84f, 0.44f, 0.68f),
            PaletteOverride = null
        }
    };

    public static readonly CharacterEntry Boss = new()
    {
        Id = "boss_sword_demon_01",
        DisplayName = "Bloodblade Demon Lord",
        ShortTag = "BOSS • 2 Phases",
        AvatarRelPath = "Characters/boss_sword_demon_01/avatar.png",
        Pwr = 5, Spd = 4, Rng = 4,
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

    /// <summary>
    /// Loads a dedicated portrait.png if available; otherwise extracts a crisp square upper-body
    /// crop from idle frame 0 in the fighter's atlas (with optional tint for palette variants).
    /// </summary>
    public static Texture2D? LoadPortraitOrIdleCrop(string assetsRoot, CharacterEntry entry)
    {
        if (!string.IsNullOrEmpty(entry.PortraitRelPath))
        {
            var dedicated = LoadAvatar(assetsRoot, entry.PortraitRelPath);
            if (dedicated is not null) return dedicated;
        }

        string atlasCharId = entry.Id == "dark_sword_01" ? "sword_cultivator_01" : entry.Id;
        string charDir = Path.Combine(assetsRoot, "Characters", atlasCharId);
        string manifestPath = Path.Combine(charDir, "anim_manifest.json");
        string atlasPath = Path.Combine(charDir, "visual_pack", $"{atlasCharId}.png");
        if (!File.Exists(atlasPath)) atlasPath = Path.Combine(charDir, $"{atlasCharId}.png");

        if (File.Exists(manifestPath) && File.Exists(atlasPath))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifestPath));
                var root = doc.RootElement;
                int cw = root.TryGetProperty("cell_width", out var cwe) ? cwe.GetInt32() : 128;
                int ch = root.TryGetProperty("cell_height", out var che) ? che.GetInt32() : 128;
                int px = root.TryGetProperty("pivot_x", out var pxe) ? pxe.GetInt32() : cw / 2;
                int py = root.TryGetProperty("pivot_y", out var pye) ? pye.GetInt32() : ch;

                int frameIdx = 0;
                if (root.TryGetProperty("animations", out var anims) &&
                    anims.TryGetProperty("idle", out var idle) &&
                    idle.TryGetProperty("frames", out var frames) &&
                    frames.GetArrayLength() > 0 &&
                    frames[0].TryGetProperty("index", out var idxEl))
                    frameIdx = idxEl.GetInt32();

                var img = new Image();
                if (img.Load(atlasPath) == Error.Ok)
                {
                    int cols = System.Math.Max(1, img.GetWidth() / cw);
                    int ox = (frameIdx % cols) * cw;
                    int oy = (frameIdx / cols) * ch;
                    int cropSize = 52;
                    int sx = Mathf.Clamp(ox + px - cropSize / 2, ox, ox + cw - cropSize);
                    int sy = Mathf.Clamp(oy + py - 68, oy, oy + ch - cropSize);
                    var sub = img.GetRegion(new Rect2I(sx, sy, cropSize, cropSize));

                    if (entry.Id == "dark_sword_01")
                    {
                        for (int y = 0; y < sub.GetHeight(); y++)
                            for (int x = 0; x < sub.GetWidth(); x++)
                            {
                                var c = sub.GetPixel(x, y);
                                if (c.A > 0.05f && c.G > c.R * 1.15f && c.B > c.R * 1.15f)
                                    sub.SetPixel(x, y, new Color(c.R * 0.85f + 0.16f, c.G * 0.45f, c.B * 0.90f, c.A));
                            }
                    }
                    return ImageTexture.CreateFromImage(sub);
                }
            }
            catch { /* fall back below */ }
        }

        return LoadAvatar(assetsRoot, entry.AvatarRelPath);
    }
}
