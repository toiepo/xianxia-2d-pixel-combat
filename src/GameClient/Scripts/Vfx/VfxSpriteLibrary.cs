using Godot;

namespace GameClient.Vfx;

public enum VfxSheetId : byte
{
    QiBurst = 0,
    SwordPillar = 1,
    UltSeal = 2,
    HitSpark = 3,
    GuardSpark = 4,
    ParryFlash = 5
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
/// Loads, crops, and downsamples the 6 additive-black Combat VFX sheets from Assets/VFX/combat/
/// before creating ImageTextures so TextureFilter=Nearest stays crisp without shimmering.
/// Also centralizes canonical faction/state VFX color palettes.
/// </summary>
public sealed class VfxSpriteLibrary
{
    public const string ShaderPath = "res://Shaders/vfx_combat_additive.gdshader";

    public static readonly Color P1CyanTint = new("#38F2FF");
    public static readonly Color P2CrimsonTint = new("#FF5A68");
    public static readonly Color BossPhase1Tint = new("#FF3B4E");
    public static readonly Color BossPhase2Tint = new("#FF1E38");
    public static readonly Color BossPhase2Core = new("#FFCC66");
    public static readonly Color ParryClashTint = new("#FFD85C");
    public static readonly Color GuardBreakTint = new("#FF6B2B");
    public static readonly Color WhiteCore = new(1f, 1f, 1f);

    public Shader? AdditiveShader { get; private set; }
    private readonly VfxSheetSpec?[] _sheets = new VfxSheetSpec?[6];

    public VfxSheetSpec? GetSheet(VfxSheetId id) => _sheets[(int)id];

    public void LoadFromDirectory(string combatVfxDir)
    {
        if (AdditiveShader is null)
        {
            AdditiveShader = ResourceLoader.Load<Shader>(ShaderPath);
            if (AdditiveShader is null)
            {
                string absShaderPath = ProjectSettings.GlobalizePath(ShaderPath);
                if (File.Exists(absShaderPath))
                    AdditiveShader = new Shader { Code = File.ReadAllText(absShaderPath) };
            }
        }

        // 1. vfx_qi_burst.png (2x3, 6f): F1-F4 loop, F5-F6 shatter
        _sheets[(int)VfxSheetId.QiBurst] = LoadSheet(
            Path.Combine(combatVfxDir, "vfx_qi_burst.png"),
            cols: 3, rows: 2, totalFrames: 6,
            cropTopFrac: 0f, cropBottomFrac: 1f,
            targetW: 384, targetH: 216,
            displaySize: new Vector2(64f, 54f));

        // 2. vfx_sword_pillar.png (1x6, 6f): vertical column aligned to ground impact baseline
        _sheets[(int)VfxSheetId.SwordPillar] = LoadSheet(
            Path.Combine(combatVfxDir, "vfx_sword_pillar.png"),
            cols: 6, rows: 1, totalFrames: 6,
            cropTopFrac: 0.16f, cropBottomFrac: 0.86f,
            targetW: 576, targetH: 256,
            displaySize: new Vector2(96f, 256f));

        // 3. vfx_ult_seal.png (1x4, 4f): flat perspective floor seal
        _sheets[(int)VfxSheetId.UltSeal] = LoadSheet(
            Path.Combine(combatVfxDir, "vfx_ult_seal.png"),
            cols: 4, rows: 1, totalFrames: 4,
            cropTopFrac: 0.30f, cropBottomFrac: 0.70f,
            targetW: 512, targetH: 128,
            displaySize: new Vector2(96f, 48f));

        // 4-6. 1x5 high-res 2688x1512 sheets: crop vertical band 20%..78% (removes bottom-right faint star in cell 5)
        //      and downsample cleanly to 128x128 per cell before applying Nearest filtering.
        _sheets[(int)VfxSheetId.HitSpark] = LoadSheet(
            Path.Combine(combatVfxDir, "vfx_hit_spark.png"),
            cols: 5, rows: 1, totalFrames: 5,
            cropTopFrac: 0.20f, cropBottomFrac: 0.78f,
            targetW: 640, targetH: 128,
            displaySize: new Vector2(64f, 64f));

        _sheets[(int)VfxSheetId.GuardSpark] = LoadSheet(
            Path.Combine(combatVfxDir, "vfx_guard_spark.png"),
            cols: 5, rows: 1, totalFrames: 5,
            cropTopFrac: 0.20f, cropBottomFrac: 0.78f,
            targetW: 640, targetH: 128,
            displaySize: new Vector2(64f, 64f));

        _sheets[(int)VfxSheetId.ParryFlash] = LoadSheet(
            Path.Combine(combatVfxDir, "vfx_parry_flash.png"),
            cols: 5, rows: 1, totalFrames: 5,
            cropTopFrac: 0.20f, cropBottomFrac: 0.78f,
            targetW: 640, targetH: 128,
            displaySize: new Vector2(96f, 96f));
    }

    public static void GetOwnerPalette(int ownerIndex, bool isBossMode, int bossPhase, out Color tint, out Color core)
    {
        if (ownerIndex == 0)
        {
            tint = P1CyanTint;
            core = WhiteCore;
            return;
        }
        if (isBossMode)
        {
            if (bossPhase >= 2)
            {
                tint = BossPhase2Tint;
                core = BossPhase2Core;
                return;
            }
            tint = BossPhase1Tint;
            core = WhiteCore;
            return;
        }
        tint = P2CrimsonTint;
        core = WhiteCore;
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

        var tex = ImageTexture.CreateFromImage(processed);
        return new VfxSheetSpec
        {
            Texture = tex,
            Cols = cols,
            Rows = rows,
            TotalFrames = totalFrames,
            CellSize = new Vector2((float)targetW / cols, (float)targetH / rows),
            DisplaySize = displaySize
        };
    }
}
