using System.Text.Json;
using CoreSimulation.Data.Models;
using Godot;

namespace GameClient.Stage;

/// <summary>
/// Multi-stage Hi-bit Pixel Art Parallax2D renderer supporting both legacy cloud_pavilion_01
/// and data-driven stages (bamboo_grove_01, thunder_peak_01, lotus_shrine_01, sword_tomb_01)
/// with stage_visual.json, seamless mirrored floor strips, props, ambient weather, and Boss Phase 2 tint.
/// </summary>
public partial class CloudPavilionStage : Node2D
{
    public const float PixelsPerUnit = 16f;
    private const float LayerWidth = 640f;
    private const float LayerHeight = 270f;
    private const float LayerTopY = -224f;

    public Color CurrentClearColor { get; private set; } = new(0.020f, 0.035f, 0.078f, 1.0f);

    private Parallax2D _mtnParallax = null!;
    private Parallax2D _midParallax = null!;
    private Sprite2D _skyCapSprite = null!;
    private Sprite2D _skySprite = null!;
    private Sprite2D _mtnSprite = null!;
    private Sprite2D _midSprite = null!;
    private StageDeckLayer _deckLayer = null!;
    private StageAmbientWeather _weather = null!;

    private bool _hasTextures;
    private float _skyScrollX = 0.08f;
    private float _skyOffsetX;
    private bool _skyMirrored;
    private float _bloodMoonT;
    private float _bloodMoonTarget;
    private bool _eclipseFlare;
    private bool _vfxHigh = true;

    private static readonly Color NormalTint = new(1.0f, 1.0f, 1.0f);
    private Color _bloodSkyTint = new(0.95f, 0.42f, 0.42f);
    private Color _bloodMidTint = new(0.92f, 0.50f, 0.48f);

    public override void _Ready()
    {
        ZIndex = -20;
        TextureFilter = TextureFilterEnum.Nearest;

        _skyCapSprite = new Sprite2D
        {
            Centered = false,
            Scale = new Vector2(600f, 300f / 128f),
            Position = new Vector2(-1200f, LayerTopY - 296f),
            ZIndex = -31,
            TextureFilter = TextureFilterEnum.Nearest
        };
        RebuildSkyCap(CurrentClearColor, new Color(0.063f, 0.125f, 0.208f));
        AddChild(_skyCapSprite);

        _skySprite = new Sprite2D
        {
            Centered = true,
            Position = new Vector2(0f, LayerTopY + LayerHeight * 0.5f),
            ZIndex = -30,
            TextureFilter = TextureFilterEnum.Nearest
        };
        AddChild(_skySprite);
        _mtnParallax = CreateParallax(0.22f, -26, out _mtnSprite);
        _midParallax = CreateParallax(0.45f, -22, out _midSprite);

        _deckLayer = new StageDeckLayer { ZIndex = -18 };
        AddChild(_deckLayer);

        _weather = new StageAmbientWeather();
        AddChild(_weather);
    }

    public override void _Process(double delta)
    {
        if (!_hasTextures) return;
        float target = _bloodMoonTarget;
        if (Mathf.Abs(_bloodMoonT - target) > 0.001f)
        {
            _bloodMoonT = Mathf.MoveToward(_bloodMoonT, target, (float)delta * 1.4f);
            ApplyBloodMoonTint();
        }
    }

    public void SetSkyPresentation(bool mirrorHorizontal, float offsetX = 0f)
    {
        _skyMirrored = mirrorHorizontal;
        _skyOffsetX = offsetX;
        if (_skySprite is not null) _skySprite.FlipH = _skyMirrored;
    }

    public void SyncCameraX(float cameraX)
    {
        if (_skySprite is null) return;
        float snappedCamX = Mathf.Round(cameraX);
        float skyX = snappedCamX - Mathf.Round(snappedCamX * _skyScrollX) + _skyOffsetX;
        _skySprite.Position = new Vector2(skyX, LayerTopY + LayerHeight * 0.5f);
        if (_skyCapSprite is not null)
            _skyCapSprite.Position = new Vector2(snappedCamX - 1200f, LayerTopY - 296f);
        _weather?.SyncCameraX(snappedCamX);
    }

    public void SetArena(ArenaData arena) => _deckLayer.SetArena(arena);
    public void SetCombatPlatformsVisible(bool visible) => _deckLayer.SetCombatPlatformsVisible(visible);
    public void SetVfxHighQuality(bool high) { _vfxHigh = high; _weather?.SetVfxHighQuality(high); }
    public void TriggerFloorSplash(float worldX) => _weather?.SpawnStepSplash(worldX, 0f);

    public void SetBloodMoon(bool active, bool immediate = false)
    {
        _bloodMoonTarget = active ? 1f : 0f;
        _weather?.SetBossPhase2(active);
        if (immediate)
        {
            _bloodMoonT = _bloodMoonTarget;
            ApplyBloodMoonTint();
        }
    }

    public bool LoadStageAssets(string stageDir)
    {
        // Load visual metadata if present; fallback cleanly for cloud_pavilion_01.
        Color clearCol = new(0.020f, 0.035f, 0.078f, 1f);
        Color skyTopCol = new(0.063f, 0.125f, 0.208f, 1f);
        float farScroll = 0.08f, midScroll = 0.45f, floorOffsetY = 0f, propMargin = 18f;
        StageWeatherKind weatherKind = StageWeatherKind.None;
        _bloodSkyTint = new Color(0.95f, 0.42f, 0.42f);
        _bloodMidTint = new Color(0.92f, 0.50f, 0.48f);
        _eclipseFlare = false;

        string visualPath = Path.Combine(stageDir, "stage_visual.json");
        if (File.Exists(visualPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(visualPath));
                var r = doc.RootElement;
                if (r.TryGetProperty("clear_color", out var cc)) clearCol = Color.FromHtml(cc.GetString() ?? "#050914");
                if (r.TryGetProperty("sky_top_color", out var st)) skyTopCol = Color.FromHtml(st.GetString() ?? "#102035");
                if (r.TryGetProperty("parallax_far_x", out var pf)) farScroll = pf.GetSingle();
                if (r.TryGetProperty("parallax_mid_x", out var pm)) midScroll = pm.GetSingle();
                if (r.TryGetProperty("floor_offset_y", out var fo)) floorOffsetY = fo.GetSingle();
                if (r.TryGetProperty("prop_outer_margin_px", out var prm)) propMargin = prm.GetSingle();
                if (r.TryGetProperty("boss_phase2_tint", out var bp))
                {
                    _bloodSkyTint = Color.FromHtml(bp.GetString() ?? "#EB6B6B");
                    _bloodMidTint = _bloodSkyTint.Lerp(Colors.White, 0.15f);
                }
                if (r.TryGetProperty("eclipse_flare", out var ef)) _eclipseFlare = ef.GetBoolean();
                if (r.TryGetProperty("ambient_particles_type", out var ap))
                {
                    weatherKind = ap.GetString() switch
                    {
                        "bamboo_leaves" => StageWeatherKind.BambooLeaves,
                        "storm_rain" => StageWeatherKind.StormRain,
                        "lotus_lanterns" => StageWeatherKind.LotusLanterns,
                        "asura_embers" => StageWeatherKind.AsuraEmbers,
                        _ => StageWeatherKind.None
                    };
                }
            }
            catch { /* keep safe defaults */ }
        }

        CurrentClearColor = clearCol;
        _skyScrollX = farScroll;
        _midParallax.ScrollScale = new Vector2(midScroll, 1.0f);
        RebuildSkyCap(clearCol, skyTopCol);

        // Support both legacy cloud_pavilion_01 and packed stage filenames.
        var skyTex = LoadPng(Path.Combine(stageDir, "bg_far.png")) ?? LoadPng(Path.Combine(stageDir, "layer_0_sky.png"));
        var mtnTex = LoadPng(Path.Combine(stageDir, "layer_1_mountains.png"));
        var midTex = LoadPng(Path.Combine(stageDir, "bg_mid.png")) ?? LoadPng(Path.Combine(stageDir, "layer_2_midground.png"));
        var floorTex = LoadPng(Path.Combine(stageDir, "floor_strip.png")) ?? LoadPng(Path.Combine(stageDir, "floor_tile.png"));
        var platTex = LoadPng(Path.Combine(stageDir, "platform_oneway.png")) ?? LoadPng(Path.Combine(stageDir, "platform_jade.png"));
        var propLeftTex = LoadPng(Path.Combine(stageDir, "prop_left.png"));
        var propRightTex = LoadPng(Path.Combine(stageDir, "prop_right.png"));

        _hasTextures = skyTex is not null;
        if (_skySprite is not null) _skySprite.Texture = skyTex;
        if (_mtnSprite is not null) _mtnSprite.Texture = mtnTex;
        if (_midSprite is not null) _midSprite.Texture = midTex;

        _deckLayer.SetVisuals(floorTex, platTex, propLeftTex, propRightTex, floorOffsetY, propMargin);
        _weather.Configure(weatherKind, _vfxHigh);
        ApplyBloodMoonTint();
        return _hasTextures;
    }

    private void RebuildSkyCap(Color topCol, Color bottomCol)
    {
        var grad = new Gradient();
        grad.Offsets = new[] { 0.0f, 0.65f, 1.0f };
        grad.Colors = new[] { topCol, topCol.Lerp(bottomCol, 0.55f), bottomCol };
        _skyCapSprite.Texture = new GradientTexture2D
        {
            Gradient = grad,
            Width = 4,
            Height = 128,
            FillFrom = new Vector2(0.5f, 0f),
            FillTo = new Vector2(0.5f, 1f)
        };
    }

    private Parallax2D CreateParallax(float scrollX, int zIndex, out Sprite2D sprite)
    {
        var p = new Parallax2D
        {
            ScrollScale = new Vector2(scrollX, 1.0f),
            RepeatSize = new Vector2(LayerWidth, 0f),
            RepeatTimes = 3,
            ZIndex = zIndex
        };
        sprite = new Sprite2D
        {
            Centered = false,
            Position = new Vector2(-LayerWidth * 0.5f, LayerTopY),
            TextureFilter = TextureFilterEnum.Nearest
        };
        p.AddChild(sprite);
        AddChild(p);
        return p;
    }

    private void ApplyBloodMoonTint()
    {
        var skyTint = _eclipseFlare && _bloodMoonT > 0.01f
            ? NormalTint.Lerp(_bloodSkyTint.Lerp(new Color(1f, 0.55f, 0.45f), 0.2f), _bloodMoonT)
            : NormalTint.Lerp(_bloodSkyTint, _bloodMoonT);
        var midTint = NormalTint.Lerp(_bloodMidTint, _bloodMoonT);
        if (_skySprite is not null) _skySprite.Modulate = skyTint;
        if (_skyCapSprite is not null) _skyCapSprite.Modulate = skyTint;
        if (_mtnSprite is not null) _mtnSprite.Modulate = midTint;
        if (_midSprite is not null) _midSprite.Modulate = midTint;
        _deckLayer.SetBloodMoonAmount(_bloodMoonT, _bloodMidTint);
    }

    private static Texture2D? LoadPng(string path)
    {
        if (!File.Exists(path)) return null;
        var img = new Image();
        return img.Load(path) == Error.Ok ? ImageTexture.CreateFromImage(img) : null;
    }
}

internal partial class StageDeckLayer : Node2D
{
    private const float PixelsPerUnit = CloudPavilionStage.PixelsPerUnit;
    private ArenaData? _arena;
    private Texture2D? _floorTex;
    private Texture2D? _floorMirrorTex;
    private Texture2D? _platTex;
    private Texture2D? _propLeftTex;
    private Texture2D? _propLeftMirrorTex;
    private Texture2D? _propRightTex;
    private float _floorOffsetY;
    private float _propMarginPx = 18f;
    private float _bloodMoonT;
    private Color _bloodTint = new(0.95f, 0.72f, 0.70f);
    private bool _showCombatPlatforms = true;

    public void SetArena(ArenaData arena) { _arena = arena; QueueRedraw(); }
    public void SetCombatPlatformsVisible(bool visible) { if (_showCombatPlatforms == visible) return; _showCombatPlatforms = visible; QueueRedraw(); }

    public void SetVisuals(Texture2D? floorTex, Texture2D? platTex, Texture2D? propLeft, Texture2D? propRight, float floorOffsetY, float propMarginPx)
    {
        _floorTex = floorTex;
        _floorMirrorTex = CreateMirroredTexture(floorTex);
        _platTex = platTex;
        _propLeftTex = propLeft;
        _propRightTex = propRight;
        _propLeftMirrorTex = propLeft is null ? CreateMirroredTexture(propRight) : null;
        _floorOffsetY = floorOffsetY;
        _propMarginPx = propMarginPx;
        QueueRedraw();
    }

    public void SetBloodMoonAmount(float t, Color tint) { _bloodMoonT = t; _bloodTint = tint; QueueRedraw(); }

    public override void _Draw()
    {
        if (_arena is null) return;
        var b = _arena.Bounds;
        float left = b.LeftX.ToFloat() * PixelsPerUnit;
        float right = b.RightX.ToFloat() * PixelsPerUnit;
        float floorY = -b.FloorY.ToFloat() * PixelsPerUnit + _floorOffsetY;

        var floorTint = new Color(1f, 1f, 1f).Lerp(_bloodTint.Lerp(Colors.White, 0.35f), _bloodMoonT);

        float drawLeft = left - 320f;
        float drawRight = right + 320f;

        if (_floorTex is not null)
        {
            float tileW = _floorTex.GetWidth();
            float tileH = _floorTex.GetHeight();
            int tileIdx = 0;
            for (float x = drawLeft; x < drawRight; x += tileW, tileIdx++)
            {
                var tex = (tileIdx % 2 == 1 && _floorMirrorTex is not null) ? _floorMirrorTex : _floorTex;
                DrawTextureRect(tex, new Rect2(x, floorY, tileW, tileH), false, floorTint);
            }
        }
        else
        {
            DrawRect(new Rect2(drawLeft, floorY, drawRight - drawLeft, 80f), new Color(0.13f, 0.16f, 0.22f));
        }

        if (!_showCombatPlatforms) return;

        // Edge props anchored outside physical arena walls (mirror prop_right if prop_left is absent).
        if (_propRightTex is not null)
        {
            float rw = _propRightTex.GetWidth(), rh = _propRightTex.GetHeight();
            DrawTextureRect(_propRightTex, new Rect2(right + _propMarginPx - rw * 0.5f, floorY - rh + 2f, rw, rh), false, floorTint);
            var leftTex = _propLeftTex ?? _propLeftMirrorTex;
            if (leftTex is not null)
            {
                float lw = leftTex.GetWidth(), lh = leftTex.GetHeight();
                DrawTextureRect(leftTex, new Rect2(left - _propMarginPx - lw * 0.5f, floorY - lh + 2f, lw, lh), false, floorTint);
            }
        }

        foreach (var plat in _arena.Platforms)
        {
            float px = plat.Left.ToFloat() * PixelsPerUnit;
            float pw = plat.Width.ToFloat() * PixelsPerUnit;
            float py = -plat.Y.ToFloat() * PixelsPerUnit;
            if (_platTex is not null)
                DrawTextureRect(_platTex, new Rect2(px, py, pw, _platTex.GetHeight()), false, floorTint);
            else
            {
                DrawRect(new Rect2(px, py, pw, 9f), new Color(0.18f, 0.24f, 0.34f));
                DrawLine(new Vector2(px, py), new Vector2(px + pw, py), new Color(0.75f, 0.92f, 1.0f), 1.5f);
            }
        }
    }

    private static Texture2D? CreateMirroredTexture(Texture2D? src)
    {
        if (src is null) return null;
        var img = src.GetImage();
        if (img is null) return null;
        img.FlipX();
        return ImageTexture.CreateFromImage(img);
    }
}
