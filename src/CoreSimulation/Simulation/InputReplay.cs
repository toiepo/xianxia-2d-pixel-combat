using CoreSimulation.Input;

namespace CoreSimulation.Simulation;

public readonly record struct ReplayTickInput(InputFrame P1, InputFrame P2);

/// <summary>
/// Deterministic input replay container storing per-tick P1/P2 InputFrames for headless runs.
/// </summary>
public sealed class InputReplay
{
    public List<ReplayTickInput> Frames { get; }

    public InputReplay(int initialCapacity = 0)
    {
        Frames = new List<ReplayTickInput>(initialCapacity);
    }

    public int Length => Frames.Count;

    public void Add(in InputFrame p1, in InputFrame p2) => Frames.Add(new ReplayTickInput(p1, p2));

    public void RunRange(BattleSimulation sim, int startIndex, int count, bool emitEvents = true)
    {
        int end = System.Math.Min(Frames.Count, startIndex + count);
        for (int i = startIndex; i < end; i++)
        {
            var pair = Frames[i];
            var p1 = pair.P1;
            var p2 = pair.P2;
            sim.Step(in p1, in p2, emitEvents);
        }
    }

    public void RunAll(BattleSimulation sim, bool emitEvents = true) => RunRange(sim, 0, Frames.Count, emitEvents);
}
