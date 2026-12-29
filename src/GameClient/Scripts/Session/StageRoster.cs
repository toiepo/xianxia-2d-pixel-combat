using Godot;

namespace GameClient.Session;

public sealed class StageEntry
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string LayoutTag { get; init; }
    public required Color AccentColor { get; init; }
    public required Color DefaultClearColor { get; init; }
    public string ThumbRelPath => $"Stages/{Id}/thumb.png";
}

/// <summary>
/// Central registry for selectable battle stages in CharacterSelectPanel &amp; stage renderer.
/// </summary>
public static class StageRoster
{
    public static readonly StageEntry[] All =
    {
        new()
        {
            Id = "cloud_pavilion_01",
            DisplayName = "Cloud Pavilion Summit",
            LayoutTag = "2 SYM PLATS",
            AccentColor = new Color(0.45f, 0.80f, 0.88f),
            DefaultClearColor = new Color(0.020f, 0.035f, 0.078f)
        },
        new()
        {
            Id = "bamboo_grove_01",
            DisplayName = "Crimson Bamboo Grove",
            LayoutTag = "FLAT • 0 PLAT",
            AccentColor = new Color(0.86f, 0.42f, 0.36f),
            DefaultClearColor = new Color(0.106f, 0.047f, 0.078f)
        },
        new()
        {
            Id = "thunder_peak_01",
            DisplayName = "Thunderpeak Cliff",
            LayoutTag = "1 CENTER PLAT",
            AccentColor = new Color(0.56f, 0.68f, 0.88f),
            DefaultClearColor = new Color(0.024f, 0.031f, 0.071f)
        },
        new()
        {
            Id = "lotus_shrine_01",
            DisplayName = "Sunken Lotus Shrine",
            LayoutTag = "2 LOW PLATS",
            AccentColor = new Color(0.46f, 0.82f, 0.68f),
            DefaultClearColor = new Color(0.078f, 0.149f, 0.165f)
        },
        new()
        {
            Id = "sword_tomb_01",
            DisplayName = "Asura Sword Tomb",
            LayoutTag = "2 SYM PLATS",
            AccentColor = new Color(0.88f, 0.34f, 0.32f),
            DefaultClearColor = new Color(0.004f, 0.004f, 0.004f)
        }
    };

    public static StageEntry FindById(string id)
    {
        foreach (var entry in All)
            if (string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase))
                return entry;
        return All[0];
    }

    public static int FindIndex(string id)
    {
        for (int i = 0; i < All.Length; i++)
            if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return i;
        return 0;
    }

    public static string PickRandomId(RandomNumberGenerator rng)
        => All[rng.RandiRange(0, All.Length - 1)].Id;

    public static Texture2D? LoadThumb(string assetsRoot, string relPath)
    {
        string absPath = Path.Combine(assetsRoot, relPath);
        if (!File.Exists(absPath)) return null;
        var img = new Image();
        return img.Load(absPath) == Error.Ok ? ImageTexture.CreateFromImage(img) : null;
    }
}
