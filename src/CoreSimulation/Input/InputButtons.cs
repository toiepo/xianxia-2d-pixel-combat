namespace CoreSimulation.Input;

[Flags]
public enum InputButtons : ushort
{
    None = 0,
    Jump = 1 << 0,
    Attack = 1 << 1,
    Skill1 = 1 << 2,
    Skill2 = 1 << 3,
    Dash = 1 << 4,
    Guard = 1 << 5,
    Ultimate = 1 << 6
}
