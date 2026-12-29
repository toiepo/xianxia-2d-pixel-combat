using Godot;

namespace GameClient.Vfx;

public enum VfxKind : byte
{
    SlashArc = 0,
    QiBurst = 1,
    DashStreak = 2,
    HitSpark = 3,
    BlockRipple = 4,
    ParryFlash = 5,
    ClashSpark = 6,
    GuardBreakBurst = 7,
    SlashHorizontal = 8,
    SlashVerticalDown = 9,
    SlashDiagonalAir = 10,
    QiBurstShatter = 11
}

/// <summary>
/// Pooled 2D HDR VFX node supporting additive sprite-sheet playback (per-slot ShaderMaterial)
/// with automatic fallback to procedural _Draw() when a sheet is absent or for slash arcs.
/// </summary>
public partial class VfxEffectNode : Node2D
{
    public bool IsActive { get; private set; }
    public bool HasMaterial => _material is not null;

    public bool IsInstantImpact => _kind is
        VfxKind.HitSpark or VfxKind.BlockRipple or VfxKind.ParryFlash or
        VfxKind.ClashSpark or VfxKind.GuardBreakBurst or VfxKind.QiBurstShatter;

    private Sprite2D _sprite = null!;
    private ShaderMaterial? _material;
    private bool _useSprite;
    private VfxSheetSpec? _sheet;
    private int _startFrame;
    private int _endFrame;
    private int _lastFrame = -1;
    private float _hdrBoost = 1.65f;

    private VfxKind _kind;
    private float _elapsed;
    private float _duration;
    private Color _color;
    private sbyte _facing = 1;

    public override void _Ready()
    {
        _sprite = new Sprite2D
        {
            Centered = true,
            RegionEnabled = true,
            Visible = false,
            TextureFilter = TextureFilterEnum.Nearest
        };
        AddChild(_sprite);
    }

    public void InitMaterial(Shader? shader)
    {
        if (shader is null) return;
        _material = new ShaderMaterial { Shader = shader };
        _sprite.Material = _material;
    }

    public void Play(VfxKind kind, Vector2 worldPos, sbyte facing, float duration, Color color)
    {
        _useSprite = false;
        _sheet = null;
        _sprite.Visible = false;
        _kind = kind;
        _facing = facing >= 0 ? (sbyte)1 : (sbyte)-1;
        _duration = System.Math.Max(0.05f, duration);
        _elapsed = 0f;
        _color = color;
        Rotation = 0f;
        Position = worldPos;
        IsActive = true;
        Visible = true;
        QueueRedraw();
    }

    public void PlaySprite(
        VfxKind kind,
        VfxSheetSpec sheet,
        int startFrame,
        int endFrame,
        Vector2 worldPos,
        sbyte facing,
        float duration,
        Color tintColor,
        Color coreColor,
        float hdrBoost,
        float scaleMultiplier = 1f,
        float rotationRad = 0f,
        bool preserveSourceColor = false,
        float blackCutoffLow = 0.08f,
        float blackCutoffHigh = 0.25f)
    {
        if (_material is null)
        {
            Play(kind, worldPos, facing, duration, tintColor);
            return;
        }

        _useSprite = true;
        _sheet = sheet;
        _kind = kind;
        _startFrame = System.Math.Clamp(startFrame, 0, sheet.TotalFrames - 1);
        _endFrame = System.Math.Clamp(endFrame, _startFrame, sheet.TotalFrames - 1);
        _lastFrame = -1;
        _facing = facing >= 0 ? (sbyte)1 : (sbyte)-1;
        _duration = System.Math.Max(0.05f, duration);
        _elapsed = 0f;
        _color = tintColor;
        _hdrBoost = hdrBoost;

        Position = worldPos;
        Rotation = 0f;

        _sprite.Texture = sheet.Texture;
        _sprite.RegionEnabled = true;
        _sprite.FlipH = _facing < 0;
        _sprite.Rotation = rotationRad;
        _sprite.Scale = new Vector2(
            (sheet.DisplaySize.X / sheet.CellSize.X) * scaleMultiplier,
            (sheet.DisplaySize.Y / sheet.CellSize.Y) * scaleMultiplier);
        _sprite.Offset = Vector2.Zero;
        _sprite.Visible = true;

        if (_material is not null)
        {
            _material.SetShaderParameter("tint_color", tintColor);
            _material.SetShaderParameter("core_color", coreColor);
            _material.SetShaderParameter("hdr_boost", hdrBoost);
            _material.SetShaderParameter("fade_alpha", 1f);
            _material.SetShaderParameter("preserve_source_color", preserveSourceColor ? 1f : 0f);
            _material.SetShaderParameter("black_cutoff_low", blackCutoffLow);
            _material.SetShaderParameter("black_cutoff_high", blackCutoffHigh);
        }

        // Apply initial frame immediately (zero 1-frame lag).
        ApplySpriteFrame(0f);

        IsActive = true;
        Visible = true;
        QueueRedraw();
    }

    public bool Tick(float delta)
    {
        if (!IsActive) return false;
        _elapsed += delta;
        if (_elapsed >= _duration)
        {
            ForceStop();
            return false;
        }

        if (_useSprite && _sheet is not null)
            ApplySpriteFrame(Mathf.Clamp(_elapsed / _duration, 0f, 1f));
        else
            QueueRedraw();
        return true;
    }

    public void ForceStop()
    {
        IsActive = false;
        Visible = false;
        _useSprite = false;
        _sheet = null;
        if (_sprite is not null) _sprite.Visible = false;
    }

    private void ApplySpriteFrame(float t)
    {
        if (_sheet is null) return;
        int span = _endFrame - _startFrame + 1;
        int frame = System.Math.Min(_endFrame, _startFrame + (int)(t * span));
        if (frame != _lastFrame)
        {
            _lastFrame = frame;
            _sprite.RegionRect = _sheet.GetFrameRect(frame);
        }
        if (_material is not null)
        {
            float fade = t > 0.75f ? Mathf.Clamp(1f - (t - 0.75f) / 0.25f, 0f, 1f) : 1f;
            _material.SetShaderParameter("fade_alpha", fade);
            _material.SetShaderParameter("hdr_boost", _hdrBoost);
        }
    }

    public override void _Draw()
    {
        if (_useSprite) return;

        float t = Mathf.Clamp(_elapsed / _duration, 0f, 1f);
        float alpha = 1f - t;
        var c = new Color(_color.R, _color.G, _color.B, alpha);

        switch (_kind)
        {
            case VfxKind.SlashArc:
                float start = _facing >= 0 ? -1.1f : Mathf.Pi - 1.1f;
                float end = _facing >= 0 ? 1.0f : Mathf.Pi + 1.0f;
                DrawArc(Vector2.Zero, 14f + t * 8f, start, end, 12, c, 3.5f * (1f - t * 0.5f));
                DrawArc(Vector2.Zero, 10f + t * 6f, start, end, 10, new Color(1.6f, 1.8f, 2.0f, alpha), 1.5f);
                break;
            case VfxKind.SlashHorizontal:
                float hHead = Mathf.Min(1f, 0.45f + t * 1.45f);
                float hTail = Mathf.Max(0f, (t - 0.12f) * 1.12f);
                float hRx = 22f + t * 6f;
                DrawMirroredCurve(Vector2.Zero, hRx, 7.5f, 2.55f, -0.35f, hTail, hHead, c, 4.2f * (1f - t * 0.45f), 14);
                DrawMirroredCurve(new Vector2(0f, -0.5f), hRx - 1f, 6.9f, 2.35f, -0.25f, hTail, hHead, new Color(1.8f, 2.15f, 2.5f, alpha), 1.8f * (1f - t * 0.4f), 12);
                DrawMirroredCurve(new Vector2(-2f, 2.5f), hRx + 3f, 10f, 2.4f, 0.35f, hTail * 0.9f, hHead * 0.85f, new Color(c.R, c.G, c.B, alpha * 0.45f), 1.2f, 10);
                break;
            case VfxKind.SlashVerticalDown:
                float vHead = Mathf.Min(1f, 0.35f + t * 2.0f);
                float vTail = Mathf.Max(0f, (t - 0.32f) * 1.48f);
                var vCenter = new Vector2(-2f, 2f);
                float vRx = 23f + t * 4f, vRy = 30f + t * 2f;
                DrawMirroredCurve(vCenter, vRx, vRy, -1.65f, 1.05f, vTail, vHead, c, 5.2f * (1f - t * 0.45f), 16);
                DrawMirroredCurve(vCenter, vRx - 3f, vRy - 2f, -1.55f, 1.0f, vTail, vHead, new Color(2.3f, 2.1f, 1.35f, alpha), 2.2f * (1f - t * 0.4f), 14);
                if (t >= 0.35f)
                {
                    float gt = Mathf.Clamp((t - 0.35f) / 0.65f, 0f, 1f);
                    float gAlpha = 1f - gt, spread = 10f + gt * 16f;
                    var impact = new Vector2(_facing * 13f, 32f);
                    var gGold = new Color(2.3f, 1.95f, 0.85f, gAlpha);
                    var gCyan = new Color(0.95f, 2.05f, 2.5f, gAlpha * 0.9f);
                    DrawLine(impact + new Vector2(-spread, 0f), impact + new Vector2(spread, 0f), gGold, 2.6f * gAlpha + 0.6f);
                    DrawLine(impact + new Vector2(-spread * 0.5f, -1f), impact + new Vector2(-spread * 0.9f, -6f - gt * 9f), gCyan, 1.6f);
                    DrawLine(impact + new Vector2(spread * 0.4f, -1f), impact + new Vector2(spread * 0.85f, -7f - gt * 10f), gCyan, 1.6f);
                    DrawLine(impact + new Vector2(0f, -1f), impact + new Vector2(_facing * (4f + gt * 8f), -10f - gt * 8f), gGold, 1.4f);
                }
                break;
            case VfxKind.SlashDiagonalAir:
                float aHead = Mathf.Min(1f, 0.45f + t * 1.55f);
                float aTail = Mathf.Max(0f, (t - 0.14f) * 1.16f);
                var aCenter = new Vector2(-2f, -2f);
                DrawMirroredCurve(aCenter, 22f + t * 5f, 18f + t * 4f, -1.35f, 0.95f, aTail, aHead, c, 4.4f * (1f - t * 0.45f), 14);
                DrawMirroredCurve(aCenter, 19.5f + t * 4f, 15.5f + t * 3.5f, -1.25f, 0.9f, aTail, aHead, new Color(1.9f, 2.2f, 2.55f, alpha), 1.9f * (1f - t * 0.4f), 12);
                break;
            case VfxKind.QiBurst:
            case VfxKind.QiBurstShatter:
                DrawCircle(Vector2.Zero, 4f + t * 14f, new Color(c.R, c.G, c.B, alpha * 0.35f));
                DrawArc(Vector2.Zero, 6f + t * 16f, 0f, Mathf.Tau, 16, c, 2f);
                break;
            case VfxKind.DashStreak:
                float len = 26f * (1f - t * 0.4f);
                DrawLine(new Vector2(-_facing * len, -4f), new Vector2(_facing * 6f, -4f), c, 2.5f);
                DrawLine(new Vector2(-_facing * len * 0.7f, 2f), new Vector2(_facing * 4f, 2f), c, 2f);
                break;
            case VfxKind.HitSpark:
                float r = 6f + t * 14f;
                for (int i = 0; i < 6; i++)
                {
                    float a = i * (Mathf.Tau / 6f) + t * 0.5f;
                    DrawLine(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (r * 0.3f),
                        new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, c, 2f);
                }
                break;
            case VfxKind.BlockRipple:
                DrawArc(Vector2.Zero, 8f + t * 12f, -1.2f, 1.2f, 10, c, 2.5f);
                DrawArc(Vector2.Zero, 8f + t * 12f, Mathf.Pi - 1.2f, Mathf.Pi + 1.2f, 10, c, 2.5f);
                break;
            case VfxKind.ParryFlash:
                float pr = 10f + t * 24f;
                DrawArc(Vector2.Zero, pr, 0f, Mathf.Tau, 20, new Color(2.2f, 2.0f, 1.1f, alpha), 3f);
                DrawLine(new Vector2(-pr, 0), new Vector2(pr, 0), new Color(2.5f, 2.5f, 2.0f, alpha), 2f);
                DrawLine(new Vector2(0, -pr), new Vector2(0, pr), new Color(2.5f, 2.5f, 2.0f, alpha), 2f);
                break;
            case VfxKind.ClashSpark:
                float cr = 12f + t * 26f;
                DrawCircle(Vector2.Zero, 6f * alpha, new Color(2.4f, 2.0f, 1.0f, alpha));
                for (int i = 0; i < 8; i++)
                {
                    float a = i * (Mathf.Tau / 8f);
                    DrawLine(Vector2.Zero, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * cr, c, 2.5f * (1f - t * 0.5f));
                }
                break;
            case VfxKind.GuardBreakBurst:
                DrawArc(Vector2.Zero, 8f + t * 30f, 0f, Mathf.Tau, 16, c, 3.5f);
                break;
        }
    }

    private void DrawMirroredCurve(Vector2 localCenter, float rx, float ry, float startAngle, float endAngle,
        float tailT, float headT, Color color, float maxWidth, int segments)
    {
        if (headT <= tailT + 0.01f) return;
        for (int i = 0; i < segments; i++)
        {
            float u0 = Mathf.Lerp(tailT, headT, (float)i / segments);
            float u1 = Mathf.Lerp(tailT, headT, (float)(i + 1) / segments);
            float a0 = Mathf.Lerp(startAngle, endAngle, u0);
            float a1 = Mathf.Lerp(startAngle, endAngle, u1);
            var p0 = new Vector2(_facing * (localCenter.X + Mathf.Cos(a0) * rx), localCenter.Y + Mathf.Sin(a0) * ry);
            var p1 = new Vector2(_facing * (localCenter.X + Mathf.Cos(a1) * rx), localCenter.Y + Mathf.Sin(a1) * ry);
            float taper = Mathf.Clamp((u1 - tailT) / System.Math.Max(0.01f, headT - tailT), 0.15f, 1f);
            DrawLine(p0, p1, color, System.Math.Max(0.8f, maxWidth * taper));
        }
    }
}
