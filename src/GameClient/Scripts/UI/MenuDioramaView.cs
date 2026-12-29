using System.Text.Json;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Live Diorama for MainMenu showcasing sword_cultivator_01 &amp; thunder_spear_01
/// playing real 60Hz idle animations directly from packed Atlases without CoreSimulation.
/// </summary>
public partial class MenuDioramaView : Node2D
{
    private const float FixedDt = 1f / 60f;
    private const int MaxMotes = 18;
    private const int LowVfxMotes = 6;

    private struct IdleClipData
    {
        public int FrameWidth;
        public int FrameHeight;
        public float PivotX;
        public float PivotY;
        public float RenderScale;
        public int AtlasCols;
        public int[] FrameIndices;
        public int[] FrameTicks;
        public int TotalTicks;
    }

    private struct FighterDisplay
    {
        public Sprite2D? Sprite;
        public IdleClipData Clip;
        public int Tick;
        public bool FlipH;
    }

    private struct QiMote
    {
        public float X;
        public float Y;
        public float SpeedY;
        public float SwayPhase;
        public float Life;
        public float MaxLife;
        public float Size;
        public bool IsViolet;
    }

    private readonly FighterDisplay[] _fighters = new FighterDisplay[2];
    private readonly QiMote[] _motes = new QiMote[MaxMotes];
    private readonly RandomNumberGenerator _rng = new();
    private Shader? _charShader;
    private float _tickAccum;
    private bool _vfxHigh = true;

    public override void _Ready()
    {
        ZIndex = 0;
        TextureFilter = TextureFilterEnum.Nearest;
        _charShader = GD.Load<Shader>("res://Shaders/character_master.gdshader");
        _rng.Seed = 20261229;
        for (int i = 0; i < MaxMotes; i++)
            RespawnMote(i, randomY: true);
    }

    public void Initialize(string assetsRoot, bool vfxHigh)
    {
        _vfxHigh = vfxHigh;
        ClearSprites();

        _fighters[0] = CreateFighter(assetsRoot, "sword_cultivator_01",
            posX: 50f, flipH: false, rimColor: new Color(0.48f, 0.85f, 0.90f));
        _fighters[1] = CreateFighter(assetsRoot, "thunder_spear_01",
            posX: 155f, flipH: true, rimColor: new Color(0.74f, 0.60f, 0.90f));
    }

    public void SetVfxHighQuality(bool high)
    {
        _vfxHigh = high;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _tickAccum += System.Math.Min(dt, 0.1f);
        while (_tickAccum >= FixedDt)
        {
            for (int i = 0; i < _fighters.Length; i++)
                StepFighter(ref _fighters[i]);
            _tickAccum -= FixedDt;
        }

        int activeCount = _vfxHigh ? MaxMotes : LowVfxMotes;
        for (int i = 0; i < activeCount; i++)
        {
            ref var m = ref _motes[i];
            m.Life += dt;
            m.Y -= m.SpeedY * dt;
            m.X += Mathf.Sin(m.Life * 1.8f + m.SwayPhase) * 6.0f * dt;
            if (m.Life >= m.MaxLife || m.Y < -86f)
                RespawnMote(i, randomY: false);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        int activeCount = _vfxHigh ? MaxMotes : LowVfxMotes;
        for (int i = 0; i < activeCount; i++)
        {
            ref readonly var m = ref _motes[i];
            float t = m.Life / m.MaxLife;
            float alpha = Mathf.Sin(t * Mathf.Pi) * (_vfxHigh ? 0.68f : 0.40f);
            Color col = m.IsViolet
                ? new Color(0.72f, 0.56f, 0.90f, alpha)
                : new Color(0.36f, 0.82f, 0.88f, alpha);
            DrawRect(new Rect2(Mathf.Round(m.X), Mathf.Round(m.Y), m.Size, m.Size), col, true);
        }
    }

    private FighterDisplay CreateFighter(string assetsRoot, string charId, float posX, bool flipH, Color rimColor)
    {
        string charDir = Path.Combine(assetsRoot, "Characters", charId);
        string sheetPath = Path.Combine(charDir, "visual_pack", $"{charId}.png");
        if (!File.Exists(sheetPath))
            sheetPath = Path.Combine(charDir, $"{charId}.png");
        string manifestPath = Path.Combine(charDir, "anim_manifest.json");
        if (!File.Exists(sheetPath) || !File.Exists(manifestPath))
            return default;

        var img = new Image();
        if (img.Load(sheetPath) != Error.Ok) return default;
        var tex = ImageTexture.CreateFromImage(img);
        if (!TryParseIdleClip(manifestPath, img.GetWidth(), out var clip))
            return default;

        var mat = new ShaderMaterial { Shader = _charShader };
        mat.SetShaderParameter("enable_palette_swap", false);
        mat.SetShaderParameter("swap_mode", 0);
        mat.SetShaderParameter("rim_color", rimColor);
        mat.SetShaderParameter("rim_strength", 0.52f);

        float offsetX = flipH ? -(clip.FrameWidth - clip.PivotX) : -clip.PivotX;
        var sprite = new Sprite2D
        {
            Texture = tex,
            Centered = false,
            RegionEnabled = true,
            FlipH = flipH,
            Offset = new Vector2(offsetX, -clip.PivotY),
            Scale = new Vector2(clip.RenderScale, clip.RenderScale),
            Position = new Vector2(posX, 0f),
            TextureFilter = TextureFilterEnum.Nearest,
            Material = mat
        };
        sprite.RegionRect = GetFrameRect(in clip, clip.FrameIndices[0]);
        AddChild(sprite);

        return new FighterDisplay { Sprite = sprite, Clip = clip, Tick = 0, FlipH = flipH };
    }

    private static void StepFighter(ref FighterDisplay f)
    {
        if (f.Sprite is null || f.Clip.TotalTicks <= 0 || f.Clip.FrameIndices.Length == 0) return;
        f.Tick = (f.Tick + 1) % f.Clip.TotalTicks;
        int acc = 0;
        int chosenIdx = f.Clip.FrameIndices[0];
        for (int i = 0; i < f.Clip.FrameIndices.Length; i++)
        {
            acc += f.Clip.FrameTicks[i];
            if (f.Tick < acc) { chosenIdx = f.Clip.FrameIndices[i]; break; }
        }
        f.Sprite.RegionRect = GetFrameRect(in f.Clip, chosenIdx);
    }

    private static Rect2 GetFrameRect(in IdleClipData clip, int frameIndex)
    {
        int col = frameIndex % clip.AtlasCols;
        int row = frameIndex / clip.AtlasCols;
        return new Rect2(col * clip.FrameWidth, row * clip.FrameHeight, clip.FrameWidth, clip.FrameHeight);
    }

    private static bool TryParseIdleClip(string manifestPath, int atlasWidth, out IdleClipData data)
    {
        data = default;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var root = doc.RootElement;
            int fw = root.TryGetProperty("cell_width", out var cwEl) ? cwEl.GetInt32()
                : root.GetProperty("frame_size").GetProperty("w").GetInt32();
            int fh = root.TryGetProperty("cell_height", out var chEl) ? chEl.GetInt32()
                : root.GetProperty("frame_size").GetProperty("h").GetInt32();
            float px = root.TryGetProperty("pivot_x", out var pxEl) ? pxEl.GetSingle()
                : root.GetProperty("pivot").GetProperty("x").GetSingle();
            float py = root.TryGetProperty("pivot_y", out var pyEl) ? pyEl.GetSingle()
                : root.GetProperty("pivot").GetProperty("y").GetSingle();
            float scale = root.TryGetProperty("render_scale", out var rsEl) ? rsEl.GetSingle() : 1.0f;
            if (fw <= 0 || fh <= 0) return false;

            var framesEl = root.GetProperty("animations").GetProperty("idle").GetProperty("frames");
            int count = framesEl.GetArrayLength();
            if (count <= 0) return false;

            var indices = new int[count];
            var ticks = new int[count];
            int total = 0;
            for (int i = 0; i < count; i++)
            {
                var fe = framesEl[i];
                indices[i] = fe.GetProperty("index").GetInt32();
                int t = System.Math.Max(1, fe.GetProperty("ticks").GetInt32());
                ticks[i] = t;
                total += t;
            }

            data = new IdleClipData
            {
                FrameWidth = fw,
                FrameHeight = fh,
                PivotX = px,
                PivotY = py,
                RenderScale = scale,
                AtlasCols = System.Math.Max(1, atlasWidth / fw),
                FrameIndices = indices,
                FrameTicks = ticks,
                TotalTicks = total
            };
            return true;
        }
        catch { return false; }
    }

    private void RespawnMote(int idx, bool randomY)
    {
        bool isViolet = idx % 2 == 1;
        float baseX = isViolet ? 155f : 50f;
        _motes[idx] = new QiMote
        {
            X = baseX + _rng.RandfRange(-36f, 36f),
            Y = randomY ? _rng.RandfRange(-68f, -4f) : _rng.RandfRange(-10f, -2f),
            SpeedY = _rng.RandfRange(10f, 22f),
            SwayPhase = _rng.RandfRange(0f, Mathf.Tau),
            Life = randomY ? _rng.RandfRange(0f, 2.5f) : 0f,
            MaxLife = _rng.RandfRange(2.4f, 4.2f),
            Size = _rng.Randf() > 0.65f ? 2f : 1f,
            IsViolet = isViolet
        };
    }

    private void ClearSprites()
    {
        for (int i = 0; i < _fighters.Length; i++)
        {
            _fighters[i].Sprite?.QueueFree();
            _fighters[i] = default;
        }
    }
}
