using Godot;

namespace GameClient.Stage;

public enum StageWeatherKind : byte
{
    None = 0,
    BambooLeaves = 1,
    StormRain = 2,
    LotusLanterns = 3,
    AsuraEmbers = 4
}

/// <summary>
/// Zero-allocation per-stage ambient weather &amp; floor-splash particle layer.
/// Uses fixed struct arrays and respects F3 VFX High/Low quality (all colors &lt;= 0.90).
/// </summary>
public partial class StageAmbientWeather : Node2D
{
    private const int MaxAmbient = 40;
    private const int LowAmbient = 12;
    private const int MaxSplashes = 16;

    private struct AmbientParticle
    {
        public float X;
        public float Y;
        public float Vx;
        public float Vy;
        public float Phase;
        public float Size;
        public float Alpha;
    }

    private struct FloorSplash
    {
        public float X;
        public float Y;
        public float Vx;
        public float Vy;
        public float Life;
        public float MaxLife;
    }

    private readonly AmbientParticle[] _particles = new AmbientParticle[MaxAmbient];
    private readonly FloorSplash[] _splashes = new FloorSplash[MaxSplashes];
    private readonly RandomNumberGenerator _rng = new();

    private StageWeatherKind _kind = StageWeatherKind.None;
    private bool _vfxHigh = true;
    private bool _bossPhase2;
    private float _camX;
    private float _time;
    private float _lightningTimer;
    private float _lightningFlash;
    private int _splashCursor;

    public override void _Ready()
    {
        ZIndex = -14;
        _rng.Seed = 202612291;
    }

    public void Configure(StageWeatherKind kind, bool vfxHighQuality)
    {
        _kind = kind;
        _vfxHigh = vfxHighQuality;
        _lightningFlash = 0f;
        _lightningTimer = _rng.RandfRange(3.2f, 6.5f);
        for (int i = 0; i < MaxAmbient; i++)
            RespawnParticle(i, scatterY: true);
        for (int i = 0; i < MaxSplashes; i++)
            _splashes[i].Life = 0f;
        QueueRedraw();
    }

    public void SetVfxHighQuality(bool high)
    {
        _vfxHigh = high;
        if (!high) _lightningFlash = 0f;
        QueueRedraw();
    }

    public void SetBossPhase2(bool active) => _bossPhase2 = active;
    public void SyncCameraX(float camX) => _camX = camX;

    public void SpawnStepSplash(float worldX, float worldY = 0f)
    {
        if (_kind is not (StageWeatherKind.StormRain or StageWeatherKind.LotusLanterns))
            return;
        int burst = _vfxHigh ? 3 : 2;
        for (int i = 0; i < burst; i++)
        {
            ref var s = ref _splashes[_splashCursor];
            _splashCursor = (_splashCursor + 1) % MaxSplashes;
            s.X = worldX + _rng.RandfRange(-4f, 4f);
            s.Y = worldY - 1f;
            s.Vx = _rng.RandfRange(-26f, 26f);
            s.Vy = -_rng.RandfRange(20f, 44f);
            s.Life = 0.001f;
            s.MaxLife = _rng.RandfRange(0.18f, 0.30f);
        }
    }

    public override void _Process(double delta)
    {
        if (_kind == StageWeatherKind.None) return;
        float dt = (float)delta;
        _time += dt;
        float speedMul = (_kind == StageWeatherKind.AsuraEmbers && _bossPhase2) ? 1.65f : 1.0f;
        int count = _vfxHigh ? MaxAmbient : LowAmbient;

        for (int i = 0; i < count; i++)
        {
            ref var p = ref _particles[i];
            p.X += (p.Vx + (_kind == StageWeatherKind.BambooLeaves ? Mathf.Sin(_time * 2.1f + p.Phase) * 14f : 0f)) * dt * speedMul;
            p.Y += p.Vy * dt * speedMul;
            if (_kind == StageWeatherKind.LotusLanterns)
                p.X += Mathf.Sin(_time * 1.1f + p.Phase) * 5f * dt;

            bool outOfBounds = p.Y > 10f || p.Y < -240f || p.X < _camX - 310f || p.X > _camX + 310f;
            if (outOfBounds)
                RespawnParticle(i, scatterY: false);
        }

        if (_kind == StageWeatherKind.StormRain && _vfxHigh)
        {
            _lightningTimer -= dt;
            if (_lightningTimer <= 0f)
            {
                _lightningFlash = 0.24f;
                _lightningTimer = _rng.RandfRange(4.0f, 8.5f);
            }
            if (_lightningFlash > 0f)
                _lightningFlash = Mathf.Max(0f, _lightningFlash - dt * 1.35f);
        }

        for (int i = 0; i < MaxSplashes; i++)
        {
            ref var s = ref _splashes[i];
            if (s.Life <= 0f) continue;
            s.Life += dt;
            s.X += s.Vx * dt;
            s.Y += s.Vy * dt;
            s.Vy += 150f * dt;
            if (s.Life >= s.MaxLife) s.Life = 0f;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_kind == StageWeatherKind.None) return;
        int count = _vfxHigh ? MaxAmbient : LowAmbient;

        if (_lightningFlash > 0.005f)
            DrawRect(new Rect2(_camX - 340f, -260f, 680f, 290f), new Color(0.68f, 0.78f, 0.90f, _lightningFlash));

        for (int i = 0; i < count; i++)
        {
            ref readonly var p = ref _particles[i];
            switch (_kind)
            {
                case StageWeatherKind.BambooLeaves:
                    DrawRect(new Rect2(Mathf.Round(p.X), Mathf.Round(p.Y), p.Size + 1f, 2f),
                        new Color(0.80f, 0.28f, 0.26f, p.Alpha));
                    break;
                case StageWeatherKind.StormRain:
                    DrawLine(new Vector2(p.X, p.Y), new Vector2(p.X - 4f, p.Y + 11f),
                        new Color(0.64f, 0.76f, 0.88f, p.Alpha * 0.65f), 1f);
                    break;
                case StageWeatherKind.LotusLanterns:
                    float glow = 0.55f + 0.45f * Mathf.Sin(_time * 2.4f + p.Phase);
                    DrawRect(new Rect2(Mathf.Round(p.X), Mathf.Round(p.Y), p.Size, p.Size),
                        new Color(0.88f, 0.76f, 0.36f, p.Alpha * glow));
                    break;
                case StageWeatherKind.AsuraEmbers:
                    Color ember = _bossPhase2
                        ? new Color(0.90f, 0.26f, 0.20f, p.Alpha)
                        : new Color(0.84f, 0.40f, 0.24f, p.Alpha * 0.85f);
                    DrawRect(new Rect2(Mathf.Round(p.X), Mathf.Round(p.Y), p.Size, p.Size), ember);
                    break;
            }
        }

        Color splashCol = _kind == StageWeatherKind.StormRain
            ? new Color(0.68f, 0.80f, 0.90f, 0.58f)
            : new Color(0.58f, 0.82f, 0.78f, 0.55f);
        for (int i = 0; i < MaxSplashes; i++)
        {
            ref readonly var s = ref _splashes[i];
            if (s.Life <= 0f) continue;
            float a = 1f - (s.Life / s.MaxLife);
            DrawRect(new Rect2(Mathf.Round(s.X), Mathf.Round(s.Y), 1.5f, 1.5f),
                new Color(splashCol.R, splashCol.G, splashCol.B, splashCol.A * a));
        }
    }

    private void RespawnParticle(int i, bool scatterY)
    {
        float x = _camX + _rng.RandfRange(-290f, 290f);
        switch (_kind)
        {
            case StageWeatherKind.BambooLeaves:
                _particles[i] = new AmbientParticle { X = x, Y = scatterY ? _rng.RandfRange(-220f, -8f) : _rng.RandfRange(-236f, -210f), Vx = -_rng.RandfRange(16f, 34f), Vy = _rng.RandfRange(18f, 36f), Phase = _rng.RandfRange(0f, Mathf.Tau), Size = _rng.Randf() > 0.5f ? 2f : 1f, Alpha = _rng.RandfRange(0.45f, 0.78f) };
                break;
            case StageWeatherKind.StormRain:
                _particles[i] = new AmbientParticle { X = x, Y = scatterY ? _rng.RandfRange(-220f, 0f) : _rng.RandfRange(-240f, -200f), Vx = -68f, Vy = _rng.RandfRange(175f, 235f), Phase = 0f, Size = 1f, Alpha = _rng.RandfRange(0.35f, 0.65f) };
                break;
            case StageWeatherKind.LotusLanterns:
                _particles[i] = new AmbientParticle { X = x, Y = scatterY ? _rng.RandfRange(-190f, -12f) : _rng.RandfRange(-18f, -4f), Vx = 0f, Vy = -_rng.RandfRange(6f, 14f), Phase = _rng.RandfRange(0f, Mathf.Tau), Size = _rng.Randf() > 0.6f ? 2f : 1f, Alpha = _rng.RandfRange(0.40f, 0.76f) };
                break;
            case StageWeatherKind.AsuraEmbers:
                _particles[i] = new AmbientParticle { X = x, Y = scatterY ? _rng.RandfRange(-200f, -2f) : _rng.RandfRange(-6f, 4f), Vx = _rng.RandfRange(-12f, 12f), Vy = -_rng.RandfRange(20f, 46f), Phase = _rng.RandfRange(0f, Mathf.Tau), Size = _rng.Randf() > 0.55f ? 2f : 1f, Alpha = _rng.RandfRange(0.45f, 0.85f) };
                break;
        }
    }
}
