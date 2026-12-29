using CoreSimulation.Data.Models;
using CoreSimulation.Math;
using Godot;

namespace GameClient.Vfx;

/// <summary>
/// Pooled projectile visual synced directly to GameStateSnapshot.Projectiles by InstanceId.
/// Locks sprite sheet by projectile_id (so Parry reflection keeps shape while switching tint
/// and dropping preserve_source_color to 0.0).
/// </summary>
public partial class ProjectileVisualNode : Node2D
{
    public const float PixelsPerUnit = 16f;

    public int BoundInstanceId { get; private set; }
    public bool HasMaterial => _material is not null;
    public ProjectileBehavior Behavior { get; private set; }
    public string LastProjectileName { get; private set; } = "";
    public Vector2 LastCenterWorldPos { get; private set; }
    public sbyte LastFacing { get; private set; } = 1;
    public int LastOwnerIndex { get; private set; }
    public bool WasReflected { get; private set; }
    public bool JustBecameActive { get; private set; }

    private Sprite2D _sprite = null!;
    private ShaderMaterial? _material;
    private bool _useSprite;

    private int _initialOwnerIndex;
    private bool _wasTelegraph;
    private bool _isTelegraph;
    private Rect2 _localBox;
    private float _animTime;
    private float _pulseTime;
    private int _activeDurationFrames = 24;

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

    public void SyncState(
        int instanceId,
        string projectileName,
        ProjectileBehavior behavior,
        bool isTelegraph,
        sbyte facing,
        int ownerIndex,
        FixedVec2 worldPos,
        FixedVec2 velocity,
        BoxDef hitbox,
        int ageFrames,
        int startupFrames,
        int lifetimeRemaining,
        VfxSpriteLibrary lib,
        string ownerCharId,
        bool isBossMode,
        int bossPhase,
        bool isMirror,
        bool isHighQuality,
        bool frozen,
        float delta)
    {
        bool isNew = BoundInstanceId != instanceId;
        if (isNew)
        {
            _animTime = 0f;
            _initialOwnerIndex = ownerIndex;
            _wasTelegraph = isTelegraph;
            _activeDurationFrames = System.Math.Max(1, lifetimeRemaining - System.Math.Max(0, startupFrames - ageFrames));
        }

        JustBecameActive = !isNew && _wasTelegraph && !isTelegraph;
        _wasTelegraph = isTelegraph;

        BoundInstanceId = instanceId;
        LastProjectileName = projectileName;
        Behavior = behavior;
        _isTelegraph = isTelegraph;
        LastFacing = facing >= 0 ? (sbyte)1 : (sbyte)-1;
        LastOwnerIndex = ownerIndex;
        WasReflected = ownerIndex != _initialOwnerIndex;

        if (!frozen)
        {
            _animTime += delta;
            _pulseTime += delta * 14f;
        }

        Position = new Vector2(worldPos.X.ToFloat() * PixelsPerUnit, -worldPos.Y.ToFloat() * PixelsPerUnit);
        float w = hitbox.Width.ToFloat() * PixelsPerUnit;
        float h = hitbox.Height.ToFloat() * PixelsPerUnit;
        float ox = (LastFacing >= 0 ? hitbox.OffsetX.ToFloat() : -hitbox.OffsetX.ToFloat()) * PixelsPerUnit;
        float oy = -hitbox.OffsetY.ToFloat() * PixelsPerUnit;
        _localBox = new Rect2(ox - w * 0.5f, oy - h * 0.5f, w, h);
        LastCenterWorldPos = Position + _localBox.GetCenter();

        VfxSpriteLibrary.GetCharacterPalette(ownerCharId, ownerIndex, isBossMode, bossPhase, isMirror, out var tint, out var core);
        float hdrBoost = isHighQuality ? 1.65f : 1.0f;

        bool isThunderPillar = string.Equals(projectileName, "thunder_dragon_pillar", StringComparison.Ordinal);
        bool isThunderLance = string.Equals(projectileName, "thunder_lance_01", StringComparison.Ordinal);
        bool isLotusUlt = string.Equals(projectileName, "lotus_tempest_pillar", StringComparison.Ordinal);
        bool isLotusFan = string.Equals(projectileName, "lotus_fan_proj_01", StringComparison.Ordinal);
        bool isLotusPetal = string.Equals(projectileName, "lotus_petal_01", StringComparison.Ordinal);

        if (behavior == ProjectileBehavior.StationaryAoe)
        {
            if (isTelegraph)
            {
                var seal = lib.GetSheet(isThunderPillar ? VfxSheetId.ThunderSeal : VfxSheetId.UltSeal);
                if (seal?.Texture is not null)
                {
                    float prog = startupFrames > 0 ? Mathf.Clamp((float)ageFrames / startupFrames, 0f, 0.999f) : 0f;
                    int frame = System.Math.Min(seal.TotalFrames - 1, (int)(prog * seal.TotalFrames));
                    float targetW = Mathf.Max(_localBox.Size.X * 1.45f, 88f);
                    float pulse = 0.78f + 0.22f * Mathf.Sin(_pulseTime);
                    ApplySprite(seal, frame, new Vector2(_localBox.GetCenter().X, -2f),
                        targetW, 44f, flipH: false, tint, core, hdrBoost * (0.95f + 0.2f * pulse), pulse,
                        preserveSourceColor: false, cutoffLow: 0.08f, cutoffHigh: 0.25f);
                }
                else DisableSprite();
            }
            else if (isLotusUlt)
            {
                var tornado = lib.GetSheet(VfxSheetId.LotusUlt);
                if (tornado?.Texture is not null)
                {
                    int activeAge = System.Math.Max(0, ageFrames - startupFrames);
                    int activeTotal = System.Math.Max(1, _activeDurationFrames);
                    float prog = Mathf.Clamp((float)activeAge / activeTotal, 0f, 0.999f);
                    int frame = System.Math.Min(tornado.TotalFrames - 1, (int)(prog * tornado.TotalFrames));
                    float targetW = Mathf.Max(_localBox.Size.X * 1.4f, 112f);
                    float targetH = 192f;
                    float fade = prog > 0.78f ? Mathf.Clamp(1f - (prog - 0.78f) / 0.22f, 0f, 1f) : 1f;
                    bool preserve = !WasReflected;
                    ApplySprite(tornado, frame, new Vector2(_localBox.GetCenter().X, 4f - targetH * 0.5f),
                        targetW, targetH, flipH: false, preserve ? Colors.White : tint, core, hdrBoost * 1.0f, fade,
                        preserveSourceColor: preserve, cutoffLow: 0.08f, cutoffHigh: 0.24f);
                }
                else DisableSprite();
            }
            else
            {
                var pillar = lib.GetSheet(isThunderPillar ? VfxSheetId.ThunderPillar : VfxSheetId.SwordPillar);
                if (pillar?.Texture is not null)
                {
                    int activeAge = System.Math.Max(0, ageFrames - startupFrames);
                    int activeTotal = System.Math.Max(1, _activeDurationFrames);
                    float prog = Mathf.Clamp((float)activeAge / activeTotal, 0f, 0.999f);
                    int frame = isThunderPillar
                        ? SampleThunderPillarFrame(prog)
                        : System.Math.Min(pillar.TotalFrames - 1, (int)(prog * pillar.TotalFrames));

                    float targetW = Mathf.Max(_localBox.Size.X * (isThunderPillar ? 1.85f : 1.8f), isThunderPillar ? 96f : 88f);
                    float targetH = isThunderPillar ? 255f : 252f;
                    float centerY = 4f - targetH * 0.5f;
                    float fade = prog > 0.80f ? Mathf.Clamp(1f - (prog - 0.80f) / 0.20f, 0f, 1f) : 1f;
                    bool preserve = isThunderPillar && !WasReflected;
                    Color pTint = preserve ? Colors.White : tint;
                    ApplySprite(pillar, frame, new Vector2(_localBox.GetCenter().X, centerY),
                        targetW, targetH, flipH: false, pTint, core, hdrBoost * 1.08f, fade,
                        preserveSourceColor: preserve,
                        cutoffLow: isThunderPillar ? 0.11f : 0.08f,
                        cutoffHigh: isThunderPillar ? 0.28f : 0.25f);
                }
                else DisableSprite();
            }
        }
        else if (isLotusFan || isLotusPetal)
        {
            var lotusSheet = lib.GetSheet(isLotusFan ? VfxSheetId.LotusFanProj : VfxSheetId.LotusPetalProj);
            if (lotusSheet?.Texture is not null)
            {
                int frame = ((int)(_animTime * (isLotusFan ? 18f : 14f))) % lotusSheet.TotalFrames;
                float size = isLotusFan ? 40f : 32f;
                _useSprite = true;
                _sprite.Material = null; // Alpha-backed painted sprite (keeps white/ivory crisp).
                _sprite.Texture = lotusSheet.Texture;
                _sprite.RegionEnabled = true;
                _sprite.RegionRect = lotusSheet.GetFrameRect(frame);
                _sprite.Position = _localBox.GetCenter();
                _sprite.Modulate = WasReflected ? tint : Colors.White;
                _sprite.Scale = new Vector2(size / lotusSheet.CellSize.X, size / lotusSheet.CellSize.Y);
                if (isLotusPetal)
                {
                    // Rotate petal cluster to match exact flight vector (velocity.X, -velocity.Y in Godot Y-down).
                    // Source sprite naturally points ~35 deg downward-right (+0.61 rad in Y-down screen space).
                    float angle = Mathf.Atan2(-velocity.Y.ToFloat(), velocity.X.ToFloat());
                    _sprite.FlipH = false;
                    _sprite.Rotation = angle - 0.61f;
                }
                else
                {
                    _sprite.FlipH = LastFacing < 0;
                    _sprite.Rotation = 0f;
                }
                _sprite.Visible = true;
                QueueRedraw();
            }
            else DisableSprite();
        }
        else
        {
            var wave = lib.GetSheet(isThunderLance ? VfxSheetId.ThunderLance : VfxSheetId.QiBurst);
            if (wave?.Texture is not null)
            {
                int frame = ((int)(_animTime * 14f)) % 4;
                float targetH = Mathf.Max(_localBox.Size.Y * (isThunderLance ? 1.55f : 1.35f), isThunderLance ? 38f : 52f);
                float targetW = targetH * (wave.DisplaySize.X / wave.DisplaySize.Y);
                bool preserve = isThunderLance && !WasReflected;
                ApplySprite(wave, frame, _localBox.GetCenter(), targetW, targetH,
                    flipH: LastFacing < 0, preserve ? Colors.White : tint, core, hdrBoost, 1f,
                    preserveSourceColor: preserve, cutoffLow: 0.08f, cutoffHigh: 0.25f);
            }
            else DisableSprite();
        }

        Visible = true;
        if (!_useSprite) QueueRedraw();
    }

    public void Unbind()
    {
        BoundInstanceId = 0;
        JustBecameActive = false;
        WasReflected = false;
        _useSprite = false;
        Visible = false;
        if (_sprite is not null)
        {
            _sprite.Visible = false;
            _sprite.Rotation = 0f;
            _sprite.Modulate = Colors.White;
            if (_material is not null) _sprite.Material = _material;
        }
    }

    /// <summary>Climax pacing for 1x6 thunder pillar: F1-F2 (20%), F3-F4 (55%), F5-F6 (25%).</summary>
    private static int SampleThunderPillarFrame(float prog)
    {
        if (prog < 0.10f) return 0;
        if (prog < 0.20f) return 1;
        if (prog < 0.48f) return 2;
        if (prog < 0.75f) return 3;
        if (prog < 0.88f) return 4;
        return 5;
    }

    private void ApplySprite(
        VfxSheetSpec spec,
        int frame,
        Vector2 localPos,
        float targetW,
        float targetH,
        bool flipH,
        Color tint,
        Color core,
        float hdrBoost,
        float fadeAlpha,
        bool preserveSourceColor,
        float cutoffLow,
        float cutoffHigh)
    {
        if (_material is null)
        {
            DisableSprite();
            return;
        }

        _useSprite = true;
        _sprite.Material = _material;
        _sprite.Modulate = Colors.White;
        _sprite.Rotation = 0f;
        _sprite.Texture = spec.Texture;
        _sprite.RegionEnabled = true;
        _sprite.RegionRect = spec.GetFrameRect(frame);
        _sprite.Position = localPos;
        _sprite.FlipH = flipH;
        _sprite.Scale = new Vector2(targetW / spec.CellSize.X, targetH / spec.CellSize.Y);
        _sprite.Visible = true;

        _material.SetShaderParameter("tint_color", tint);
        _material.SetShaderParameter("core_color", core);
        _material.SetShaderParameter("hdr_boost", hdrBoost);
        _material.SetShaderParameter("fade_alpha", fadeAlpha);
        _material.SetShaderParameter("preserve_source_color", preserveSourceColor ? 1f : 0f);
        _material.SetShaderParameter("black_cutoff_low", cutoffLow);
        _material.SetShaderParameter("black_cutoff_high", cutoffHigh);
        QueueRedraw();
    }

    private void DisableSprite()
    {
        _useSprite = false;
        _sprite.Visible = false;
    }

    public override void _Draw()
    {
        if (_useSprite) return;

        if (Behavior == ProjectileBehavior.StationaryAoe)
        {
            if (_isTelegraph)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(_pulseTime);
                DrawRect(new Rect2(_localBox.Position.X, -4f, _localBox.Size.X, 4f), new Color(1.4f, 0.5f, 1.8f, 0.4f + 0.4f * pulse), true);
                DrawLine(new Vector2(_localBox.Position.X, 0f), new Vector2(_localBox.End.X, 0f), new Color(2.0f, 1.6f, 0.6f, pulse), 2f);
            }
            else
            {
                DrawRect(_localBox, new Color(1.8f, 1.2f, 0.25f, 0.65f), true);
                DrawRect(new Rect2(_localBox.Position.X + _localBox.Size.X * 0.25f, _localBox.Position.Y, _localBox.Size.X * 0.5f, _localBox.Size.Y),
                    new Color(2.6f, 2.2f, 1.2f, 0.9f), true);
            }
        }
        else
        {
            var c = _localBox.GetCenter();
            float r = _localBox.Size.Y * 0.52f;
            float start = LastFacing >= 0 ? -1.1f : Mathf.Pi - 1.1f;
            float end = LastFacing >= 0 ? 1.1f : Mathf.Pi + 1.1f;
            DrawArc(c, r, start, end, 14, new Color(0.6f, 1.5f, 2.4f, 0.85f), 5f);
            DrawArc(c + new Vector2(LastFacing * 2f, 0f), r * 0.85f, start, end, 12, new Color(1.8f, 2.2f, 2.6f, 0.95f), 2f);
        }
    }
}
