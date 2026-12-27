using CoreSimulation.Data.Models;
using CoreSimulation.Math;
using Godot;

namespace GameClient.Vfx;

/// <summary>
/// Pooled projectile visual synced directly to GameStateSnapshot.Projectiles by InstanceId.
/// Renders sword_wave_vfx, pillar_warning_mark (telegraph), and gold_sword_pillar_vfx (active).
/// </summary>
public partial class ProjectileVisualNode : Node2D
{
    public const float PixelsPerUnit = 16f;

    public int BoundInstanceId { get; private set; }
    private ProjectileBehavior _behavior;
    private bool _isTelegraph;
    private sbyte _facing = 1;
    private Rect2 _localBox;
    private float _pulseTime;

    public void SyncState(int instanceId, ProjectileBehavior behavior, bool isTelegraph, sbyte facing, FixedVec2 worldPos, BoxDef hitbox, float delta)
    {
        BoundInstanceId = instanceId;
        _behavior = behavior;
        _isTelegraph = isTelegraph;
        _facing = facing;
        _pulseTime += delta * 14f;

        Position = new Vector2(worldPos.X.ToFloat() * PixelsPerUnit, -worldPos.Y.ToFloat() * PixelsPerUnit);
        float w = hitbox.Width.ToFloat() * PixelsPerUnit;
        float h = hitbox.Height.ToFloat() * PixelsPerUnit;
        float ox = (facing >= 0 ? hitbox.OffsetX.ToFloat() : -hitbox.OffsetX.ToFloat()) * PixelsPerUnit;
        float oy = -hitbox.OffsetY.ToFloat() * PixelsPerUnit;
        _localBox = new Rect2(ox - w * 0.5f, oy - h * 0.5f, w, h);

        Visible = true;
        QueueRedraw();
    }

    public void Unbind()
    {
        BoundInstanceId = 0;
        Visible = false;
    }

    public override void _Draw()
    {
        if (_behavior == ProjectileBehavior.StationaryAoe)
        {
            if (_isTelegraph)
            {
                // pillar_warning_mark: pulsing purple/gold rune mark on floor.
                float pulse = 0.55f + 0.45f * Mathf.Sin(_pulseTime);
                var markCol = new Color(1.4f, 0.5f, 1.8f, 0.4f + 0.4f * pulse);
                DrawRect(new Rect2(_localBox.Position.X, -4f, _localBox.Size.X, 4f), markCol, true);
                DrawLine(new Vector2(_localBox.Position.X, 0f), new Vector2(_localBox.End.X, 0f), new Color(2.0f, 1.6f, 0.6f, pulse), 2f);
                DrawLine(new Vector2(_localBox.GetCenter().X, _localBox.Position.Y), new Vector2(_localBox.GetCenter().X, 0f),
                    new Color(1.2f, 0.5f, 1.8f, 0.25f * pulse), 2f);
            }
            else
            {
                // gold_sword_pillar_vfx: HDR golden beam rising from floor.
                DrawRect(_localBox, new Color(1.8f, 1.2f, 0.25f, 0.65f), true);
                var core = new Rect2(_localBox.Position.X + _localBox.Size.X * 0.25f, _localBox.Position.Y,
                    _localBox.Size.X * 0.5f, _localBox.Size.Y);
                DrawRect(core, new Color(2.6f, 2.2f, 1.2f, 0.9f), true);
                DrawRect(new Rect2(_localBox.Position.X - 4f, -3f, _localBox.Size.X + 8f, 6f), new Color(2.4f, 1.8f, 0.6f, 0.8f), true);
            }
        }
        else
        {
            // sword_wave_vfx: glowing crescent blade wave.
            var c = _localBox.GetCenter();
            float r = _localBox.Size.Y * 0.52f;
            float start = _facing >= 0 ? -1.1f : Mathf.Pi - 1.1f;
            float end = _facing >= 0 ? 1.1f : Mathf.Pi + 1.1f;
            DrawArc(c, r, start, end, 14, new Color(0.6f, 1.5f, 2.4f, 0.85f), 5f);
            DrawArc(c + new Vector2(_facing * 2f, 0f), r * 0.85f, start, end, 12, new Color(1.8f, 2.2f, 2.6f, 0.95f), 2f);
        }
    }
}
