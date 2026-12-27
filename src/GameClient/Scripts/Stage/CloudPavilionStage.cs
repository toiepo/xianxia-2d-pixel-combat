using CoreSimulation.Data.Models;
using Godot;

namespace GameClient.Stage;

/// <summary>
/// Hi-bit Pixel Art Parallax2D stage (cloud_pavilion_01) spanning 640x270 native layers
/// with RepeatSize for wide 20:9 screens & SuperFreeze zoom, exact arena.json floor/platform
/// alignment, F5 Hot-Reload support, and smooth Blood Moon (Huyết Nguyệt) shift in Boss Phase 2.
/// </summary>
public partial class CloudPavilionStage : Node2D
{
    public const float PixelsPerUnit = 16f;
    private const float LayerWidth = 640f;
    private const float LayerHeight = 270f;
    private const float LayerTopY = -224f; // Floor Y=0 sits cleanly near viewport bottom (224px below top)
    private const float SkyScrollX = 0.08f;

    private Parallax2D _mtnParallax = null!;
    private Parallax2D _midParallax = null!;
    private Sprite2D _skySprite = null!;
    private Sprite2D _mtnSprite = null!;
    private Sprite2D _midSprite = null!;
    private StageDeckLayer _deckLayer = null!;

    private bool _hasTextures;
    private float _bloodMoonT;
    private float _bloodMoonTarget;

    private static readonly Color NormalSkyTint = new(1.0f, 1.0f, 1.0f);
    private static readonly Color BloodSkyTint = new(0.95f, 0.42f, 0.42f);
    private static readonly Color NormalMidTint = new(1.0f, 1.0f, 1.0f);
    private static readonly Color BloodMidTint = new(0.92f, 0.50f, 0.48f);

    public override void _Ready()
    {
        ZIndex = -20;
        TextureFilter = TextureFilterEnum.Nearest;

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

    public void SyncCameraX(float cameraX)
    {
        if (_skySprite is null) return;
        float snappedCamX = Mathf.Round(cameraX);
        float skyX = snappedCamX - Mathf.Round(snappedCamX * SkyScrollX);
        _skySprite.Position = new Vector2(skyX, LayerTopY + LayerHeight * 0.5f);
    }

    public void SetArena(ArenaData arena) => _deckLayer.SetArena(arena);

    public void SetBloodMoon(bool active, bool immediate = false)
    {
        _bloodMoonTarget = active ? 1f : 0f;
        if (immediate)
        {
            _bloodMoonT = _bloodMoonTarget;
            ApplyBloodMoonTint();
        }
    }

    public bool LoadStageAssets(string stageDir)
    {
        var skyTex = LoadPng(Path.Combine(stageDir, "layer_0_sky.png"));
        var mtnTex = LoadPng(Path.Combine(stageDir, "layer_1_mountains.png"));
        var midTex = LoadPng(Path.Combine(stageDir, "layer_2_midground.png"));
        var floorTex = LoadPng(Path.Combine(stageDir, "floor_tile.png"));
        var platTex = LoadPng(Path.Combine(stageDir, "platform_jade.png"));

        _hasTextures = skyTex is not null;
        if (_skySprite is not null) _skySprite.Texture = skyTex;
        if (_mtnSprite is not null) _mtnSprite.Texture = mtnTex;
        if (_midSprite is not null) _midSprite.Texture = midTex;

        _deckLayer.SetTextures(floorTex, platTex);
        ApplyBloodMoonTint();
        return _hasTextures;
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
        var skyTint = NormalSkyTint.Lerp(BloodSkyTint, _bloodMoonT);
        var midTint = NormalMidTint.Lerp(BloodMidTint, _bloodMoonT);
        if (_skySprite is not null) _skySprite.Modulate = skyTint;
        if (_mtnSprite is not null) _mtnSprite.Modulate = midTint;
        if (_midSprite is not null) _midSprite.Modulate = midTint;
        _deckLayer.SetBloodMoonAmount(_bloodMoonT);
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
    private Texture2D? _platTex;
    private float _bloodMoonT;

    public void SetArena(ArenaData arena)
    {
        _arena = arena;
        QueueRedraw();
    }

    public void SetTextures(Texture2D? floorTex, Texture2D? platTex)
    {
        _floorTex = floorTex;
        _platTex = platTex;
        QueueRedraw();
    }

    public void SetBloodMoonAmount(float t)
    {
        _bloodMoonT = t;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_arena is null) return;
        var b = _arena.Bounds;
        float left = b.LeftX.ToFloat() * PixelsPerUnit;
        float right = b.RightX.ToFloat() * PixelsPerUnit;
        float floorY = -b.FloorY.ToFloat() * PixelsPerUnit;

        var floorTint = new Color(1f, 1f, 1f).Lerp(new Color(0.95f, 0.72f, 0.70f), _bloodMoonT);
        var edgeGlow = new Color(0.58f, 0.78f, 0.90f, 0.45f).Lerp(new Color(0.90f, 0.36f, 0.34f, 0.55f), _bloodMoonT);

        // Extend stone skirt beyond arena walls for 20:9 & zoom margin without altering physical bounds.
        float drawLeft = left - 320f;
        float drawRight = right + 320f;

        if (_floorTex is not null)
        {
            float tileW = _floorTex.GetWidth();
            float tileH = _floorTex.GetHeight();
            for (float x = drawLeft; x < drawRight; x += tileW)
                DrawTextureRect(_floorTex, new Rect2(x, floorY, tileW, tileH), false, floorTint);
        }
        else
        {
            DrawRect(new Rect2(drawLeft, floorY, drawRight - drawLeft, 80f), new Color(0.13f, 0.16f, 0.22f));
        }

        // Subtle luminous arena boundary markers strictly at physics left_x / right_x
        DrawLine(new Vector2(left, floorY), new Vector2(left, floorY - 24f), edgeGlow, 1.5f);
        DrawLine(new Vector2(right, floorY), new Vector2(right, floorY - 24f), edgeGlow, 1.5f);

        // Floating one_way platforms strictly matching arena.json center_x, width, y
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
}
