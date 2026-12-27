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
    SlashVerticalDown = 9
}

/// <summary>
/// Pooled 2D HDR glowing VFX node drawing procedural slash arcs, sparks, ripples, and bursts.
/// </summary>
public partial class VfxEffectNode : Node2D
{
    public bool IsActive { get; private set; }

    private VfxKind _kind;
    private float _elapsed;
    private float _duration;
    private Color _color;
    private sbyte _facing = 1;

    public void Play(VfxKind kind, Vector2 worldPos, sbyte facing, float duration, Color color)
    {
        _kind = kind;
        _facing = facing >= 0 ? (sbyte)1 : (sbyte)-1;
        _duration = System.Math.Max(0.05f, duration);
        _elapsed = 0f;
        _color = color;
        Position = worldPos;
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
            IsActive = false;
            Visible = false;
            return false;
        }
        QueueRedraw();
        return true;
    }

    public void ForceStop()
    {
        IsActive = false;
        Visible = false;
    }

    public override void _Draw()
    {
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
                // Crisp wide horizontal blade smear sweeping left-to-right (or mirrored).
                float halfW = 18f + t * 10f;
                float yBend = 3.5f * (1f - t * 0.4f);
                var pLeft = new Vector2(-_facing * halfW * 0.55f, yBend);
                var pMid = new Vector2(_facing * halfW * 0.15f, -yBend * 0.5f);
                var pRight = new Vector2(_facing * halfW, 0f);
                DrawLine(pLeft, pMid, c, 3.5f * (1f - t * 0.55f));
                DrawLine(pMid, pRight, c, 4.5f * (1f - t * 0.55f));
                DrawLine(pLeft + new Vector2(0f, -1f), pRight, new Color(1.8f, 2.1f, 2.4f, alpha), 1.8f);
                break;

            case VfxKind.SlashVerticalDown:
                // Heavy overhead-to-ground vertical cleave + ground impact shock.
                float vStart = _facing >= 0 ? -1.75f : -1.39f;
                float vEnd = _facing >= 0 ? 0.85f : 2.29f;
                var arcCenter = new Vector2(-_facing * 4f, 6f);
                float vr = 22f + t * 7f;
                DrawArc(arcCenter, vr, vStart, vEnd, 14, c, 5.5f * (1f - t * 0.5f));
                DrawArc(arcCenter, vr - 3f, vStart, vEnd, 12, new Color(2.2f, 2.0f, 1.3f, alpha), 2.2f);
                // Ground impact slash flash near bottom of arc
                var groundPt = new Vector2(_facing * 12f, 16f);
                DrawLine(groundPt + new Vector2(-12f - t * 10f, 0f), groundPt + new Vector2(12f + t * 10f, 0f),
                    new Color(2.2f, 1.85f, 0.8f, alpha), 2.5f * (1f - t * 0.5f));
                break;

            case VfxKind.QiBurst:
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
                float gr = 8f + t * 30f;
                DrawArc(Vector2.Zero, gr, 0f, Mathf.Tau, 16, c, 3.5f);
                break;
        }
    }
}
