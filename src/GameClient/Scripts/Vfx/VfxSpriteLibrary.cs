using Godot;

namespace GameClient.Vfx;

public enum VfxSheetId : byte
{
    QiBurst = 0,
    SwordPillar = 1,
    UltSeal = 2,
    HitSpark = 3,
    GuardSpark = 4,
    ParryFlash = 5,
    ThunderLance = 6,
    ThunderSeal = 7,
    ThunderPillar = 8,
    ThunderThrust = 9,
    ThunderDash = 10,
    ThunderSpark = 11,
    LotusFanProj = 12,
    LotusPetalProj = 13,
    LotusSlash = 14,
    LotusGust = 15,
    LotusUlt = 16
}

public sealed class VfxSheetSpec
{
    public Texture2D? Texture { get; init; }
    public int Cols { get; init; }
    public int Rows { get; init; }
    public int TotalFrames { get; init; }
    public Vector2 CellSize { get; init; }
    public Vector2 DisplaySize { get; init; }

    public Rect2 GetFrameRect(int frameIndex)
    {
        int clamped = System.Math.Clamp(frameIndex, 0, System.Math.Max(0, TotalFrames - 1));
        int col = clamped % Cols;
        int row = clamped / Cols;
        return new Rect2(col * CellSize.X, row * CellSize.Y, CellSize.X, CellSize.Y);
    }
}

/// <summary>
/// Loads, crops, and downsamples Combat VFX sheets (default combat/ + per-character thunder_spear_01/)
/// before creating ImageTextures so TextureFilter=Nearest stays crisp without shimmering.
/// Automatically falls back to combat/ sheets if any character-specific sheet is missing.
/// </summary>
public sealed class VfxSpriteLibrary
{
    public const string ShaderPath = "res://Shaders/vfx_combat_additive.gdshader";

    public static readonly Color P1CyanTint = new("#38F2FF");
    public static readonly Color P2CrimsonTint = new("#FF5A68");
    public static readonly Color BossPhase1Tint = new("#FF3B4E");
    public static readonly Color BossPhase2Tint = new("#FF1E38");
    public static readonly Color BossPhase2Core = new("#FFCC66");
    public static readonly Color ThunderVioletTint = new("#A86BFF");
    public static readonly Color ThunderCore = new("#F4ECFF");
    public static readonly Color ThunderMirrorP2Tint = new("#FF4F9A");
    public static readonly Color LotusPinkTint = new("#FF78B4");
    public static readonly Color LotusMirrorP2Tint = new("#A652D9");
    public static readonly Color ParryClashTint = new("#FFD85C");
    public static readonly Color GuardBreakTint = new("#FF6B2B");
    public static readonly Color WhiteCore = new(1f, 1f, 1f);

    public Shader? AdditiveShader { get; private set; }
    private readonly VfxSheetSpec?[] _sheets = new VfxSheetSpec?[17];

    public VfxSheetSpec? GetSheet(VfxSheetId id) => _sheets[(int)id];

    public void LoadFromAssetsRoot(string assetsRoot)
    {
        EnsureShaderLoaded();

        string combatDir = Path.Combine(assetsRoot, "VFX", "combat");
        _sheets[(int)VfxSheetId.QiBurst] = LoadSheet(
            Path.Combine(combatDir, "vfx_qi_burst.png"), 3, 2, 6, 0f, 1f, 384, 216, new Vector2(64f, 54f));
        _sheets[(int)VfxSheetId.SwordPillar] = LoadSheet(
            Path.Combine(combatDir, "vfx_sword_pillar.png"), 6, 1, 6, 0.16f, 0.86f, 576, 256, new Vector2(96f, 256f));
        _sheets[(int)VfxSheetId.UltSeal] = LoadSheet(
            Path.Combine(combatDir, "vfx_ult_seal.png"), 4, 1, 4, 0.30f, 0.70f, 512, 128, new Vector2(96f, 48f));
        _sheets[(int)VfxSheetId.HitSpark] = LoadSheet(
            Path.Combine(combatDir, "vfx_hit_spark.png"), 5, 1, 5, 0.20f, 0.78f, 640, 128, new Vector2(64f, 64f));
        _sheets[(int)VfxSheetId.GuardSpark] = LoadSheet(
            Path.Combine(combatDir, "vfx_guard_spark.png"), 5, 1, 5, 0.20f, 0.78f, 640, 128, new Vector2(64f, 64f));
        _sheets[(int)VfxSheetId.ParryFlash] = LoadSheet(
            Path.Combine(combatDir, "vfx_parry_flash.png"), 5, 1, 5, 0.20f, 0.78f, 640, 128, new Vector2(96f, 96f));

        // Character #2: thunder_spear_01 (falls back to combat/ sheets when missing on disk)
        string thunderDir = Path.Combine(assetsRoot, "VFX", "thunder_spear_01");
        _sheets[(int)VfxSheetId.ThunderLance] = LoadSheet(
            Path.Combine(thunderDir, "vfx_thunder_lance.png"), 3, 2, 6, 0f, 1f, 384, 216, new Vector2(64f, 48f))
            ?? _sheets[(int)VfxSheetId.QiBurst];
        _sheets[(int)VfxSheetId.ThunderSeal] = LoadSheet(
            Path.Combine(thunderDir, "vfx_thunder_seal.png"), 4, 1, 4, 0.28f, 0.72f, 512, 128, new Vector2(96f, 48f))
            ?? _sheets[(int)VfxSheetId.UltSeal];
        _sheets[(int)VfxSheetId.ThunderPillar] = LoadSheet(
            Path.Combine(thunderDir, "vfx_thunder_pillar.png"), 6, 1, 6, 0f, 1f, 672, 256, new Vector2(112f, 255f))
            ?? _sheets[(int)VfxSheetId.SwordPillar];
        _sheets[(int)VfxSheetId.ThunderThrust] = LoadSheet(
            Path.Combine(thunderDir, "vfx_thunder_thrust.png"), 5, 1, 5, 0.28f, 0.72f, 640, 128, new Vector2(80f, 44f));
        _sheets[(int)VfxSheetId.ThunderDash] = LoadSheet(
            Path.Combine(thunderDir, "vfx_thunder_dash.png"), 4, 1, 4, 0.28f, 0.72f, 512, 128, new Vector2(84f, 42f));
        _sheets[(int)VfxSheetId.ThunderSpark] = LoadSheet(
            Path.Combine(thunderDir, "vfx_thunder_spark.png"), 5, 1, 5, 0.25f, 0.75f, 640, 128, new Vector2(64f, 64f))
            ?? _sheets[(int)VfxSheetId.HitSpark];

        // Character #3: lotus_fan_01
        string lotusDir = Path.Combine(assetsRoot, "VFX", "lotus_fan_01");
        _sheets[(int)VfxSheetId.LotusFanProj] = LoadSheet(
            Path.Combine(lotusDir, "proj_lotus_fan.png"), 4, 1, 4, 0f, 1f, 384, 96, new Vector2(44f, 44f));
        _sheets[(int)VfxSheetId.LotusPetalProj] = LoadSheet(
            Path.Combine(lotusDir, "proj_lotus_petal.png"), 4, 1, 4, 0f, 1f, 384, 96, new Vector2(36f, 36f));
        _sheets[(int)VfxSheetId.LotusSlash] = LoadSheet(
            Path.Combine(lotusDir, "vfx_lotus_slash.png"), 4, 1, 4, 0f, 1f, 512, 128, new Vector2(64f, 56f));
        _sheets[(int)VfxSheetId.LotusGust] = LoadSheet(
            Path.Combine(lotusDir, "vfx_lotus_gust.png"), 4, 1, 4, 0f, 1f, 512, 128, new Vector2(76f, 54f));
        _sheets[(int)VfxSheetId.LotusUlt] = LoadSheet(
            Path.Combine(lotusDir, "vfx_lotus_ult.png"), 4, 1, 4, 0f, 1f, 512, 192, new Vector2(128f, 192f));
    }

    public static void GetOwnerPalette(int ownerIndex, bool isBossMode, int bossPhase, out Color tint, out Color core)
        => GetCharacterPalette("sword_cultivator_01", ownerIndex, isBossMode, bossPhase, isMirror: false, out tint, out core);

    public static void GetCharacterPalette(
        string charId,
        int ownerIndex,
        bool isBossMode,
        int bossPhase,
        bool isMirror,
        out Color tint,
        out Color core)
    {
        if (ownerIndex == 1 && isBossMode)
        {
            tint = bossPhase >= 2 ? BossPhase2Tint : BossPhase1Tint;
            core = bossPhase >= 2 ? BossPhase2Core : WhiteCore;
            return;
        }

        if (string.Equals(charId, "thunder_spear_01", StringComparison.OrdinalIgnoreCase))
        {
            tint = (ownerIndex == 1 && isMirror) ? ThunderMirrorP2Tint : ThunderVioletTint;
            core = ThunderCore;
            return;
        }

        if (string.Equals(charId, "lotus_fan_01", StringComparison.OrdinalIgnoreCase))
        {
            tint = (ownerIndex == 1 && isMirror) ? LotusMirrorP2Tint : LotusPinkTint;
            core = WhiteCore;
            return;
        }

        tint = ownerIndex == 0 ? P1CyanTint : P2CrimsonTint;
        core = WhiteCore;
    }

    private void EnsureShaderLoaded()
    {
        if (AdditiveShader is not null) return;
        AdditiveShader = GD.Load<Shader>(ShaderPath);
    }

    private static VfxSheetSpec? LoadSheet(
        string filePath,
        int cols,
        int rows,
        int totalFrames,
        float cropTopFrac,
        float cropBottomFrac,
        int targetW,
        int targetH,
        Vector2 displaySize)
    {
        if (!File.Exists(filePath)) return null;

        var img = new Image();
        if (img.Load(filePath) != Error.Ok) return null;

        int srcW = img.GetWidth();
        int srcH = img.GetHeight();
        int y0 = Mathf.Clamp(Mathf.RoundToInt(srcH * cropTopFrac), 0, srcH - 1);
        int y1 = Mathf.Clamp(Mathf.RoundToInt(srcH * cropBottomFrac), y0 + 1, srcH);

        Image processed = (y0 > 0 || y1 < srcH)
            ? img.GetRegion(new Rect2I(0, y0, srcW, y1 - y0))
            : img;

        if (processed.GetWidth() != targetW || processed.GetHeight() != targetH)
            processed.Resize(targetW, targetH, Image.Interpolation.Bilinear);

        return new VfxSheetSpec
        {
            Texture = ImageTexture.CreateFromImage(processed),
            Cols = cols,
            Rows = rows,
            TotalFrames = totalFrames,
            CellSize = new Vector2((float)targetW / cols, (float)targetH / rows),
            DisplaySize = displaySize
        };
    }
}
