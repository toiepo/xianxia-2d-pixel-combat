namespace CoreSimulation.Data;

/// <summary>
/// Maps string identifiers from JSON (character_id, move_id, vfx_id, sfx_id, etc.)
/// to compact ushort IDs for zero-allocation simulation state. ID 0 is reserved for empty/none.
/// </summary>
public sealed class StringIdRegistry
{
    public const ushort NoneId = 0;

    private readonly Dictionary<string, ushort> _toId = new(StringComparer.Ordinal);
    private readonly List<string> _toName = new() { string.Empty };

    public int Count => _toName.Count - 1;

    public ushort Register(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return NoneId;

        if (_toId.TryGetValue(name, out var existing))
            return existing;

        if (_toName.Count >= ushort.MaxValue)
            throw new InvalidOperationException("StringIdRegistry exceeded ushort capacity.");

        var id = (ushort)_toName.Count;
        _toId[name] = id;
        _toName.Add(name);
        return id;
    }

    public bool TryGetId(string? name, out ushort id)
    {
        if (string.IsNullOrEmpty(name))
        {
            id = NoneId;
            return false;
        }
        return _toId.TryGetValue(name, out id);
    }

    public string GetName(ushort id)
        => id < _toName.Count ? _toName[id] : string.Empty;

    public void Clear()
    {
        _toId.Clear();
        _toName.Clear();
        _toName.Add(string.Empty);
    }
}
