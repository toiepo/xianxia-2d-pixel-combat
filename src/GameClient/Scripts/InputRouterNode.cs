using CoreSimulation.Input;
using Godot;

namespace GameClient;

/// <summary>
/// Reads Keyboard input for P1 (WASD + J/K/L/U/I/O, Space/W Jump) and P2 (Arrows + KP1..KP6).
/// Toggle P2 Dummy mode with F2 (default ON so you can test combos immediately).
/// </summary>
public partial class InputRouterNode : Node
{
    public bool P2IsDummy { get; set; } = true;

    private InputButtons _p1PrevHeld;
    private InputButtons _p2PrevHeld;

    public InputFrame SampleP1(int tick)
    {
        sbyte moveX = 0;
        if (Input.IsKeyPressed(Key.A)) moveX -= 1;
        if (Input.IsKeyPressed(Key.D)) moveX += 1;

        sbyte moveY = 0;
        if (Input.IsKeyPressed(Key.S)) moveY -= 1;
        if (Input.IsKeyPressed(Key.W)) moveY += 1;

        InputButtons held = InputButtons.None;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Space)) held |= InputButtons.Jump;
        if (Input.IsKeyPressed(Key.J)) held |= InputButtons.Attack;
        if (Input.IsKeyPressed(Key.K)) held |= InputButtons.Skill1;
        if (Input.IsKeyPressed(Key.L)) held |= InputButtons.Skill2;
        if (Input.IsKeyPressed(Key.U)) held |= InputButtons.Dash;
        if (Input.IsKeyPressed(Key.I)) held |= InputButtons.Guard;
        if (Input.IsKeyPressed(Key.O)) held |= InputButtons.Ultimate;

        var frame = InputFrame.FromPrevious(tick, moveX, moveY, held, _p1PrevHeld);
        _p1PrevHeld = held;
        return frame;
    }

    public InputFrame SampleP2(int tick)
    {
        if (P2IsDummy)
        {
            _p2PrevHeld = InputButtons.None;
            return new InputFrame(tick, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        }

        sbyte moveX = 0;
        if (Input.IsKeyPressed(Key.Left)) moveX -= 1;
        if (Input.IsKeyPressed(Key.Right)) moveX += 1;

        sbyte moveY = 0;
        if (Input.IsKeyPressed(Key.Down)) moveY -= 1;
        if (Input.IsKeyPressed(Key.Up)) moveY += 1;

        InputButtons held = InputButtons.None;
        if (Input.IsKeyPressed(Key.Up)) held |= InputButtons.Jump;
        if (Input.IsKeyPressed(Key.Kp1)) held |= InputButtons.Attack;
        if (Input.IsKeyPressed(Key.Kp2)) held |= InputButtons.Skill1;
        if (Input.IsKeyPressed(Key.Kp3)) held |= InputButtons.Skill2;
        if (Input.IsKeyPressed(Key.Kp4)) held |= InputButtons.Dash;
        if (Input.IsKeyPressed(Key.Kp5)) held |= InputButtons.Guard;
        if (Input.IsKeyPressed(Key.Kp6)) held |= InputButtons.Ultimate;

        var frame = InputFrame.FromPrevious(tick, moveX, moveY, held, _p2PrevHeld);
        _p2PrevHeld = held;
        return frame;
    }
}
