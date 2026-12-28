using Godot;

namespace GameClient.Vfx;

/// <summary>
/// Generic pre-allocated ObjectPool for Node2D VFX objects (zero Instantiate/QueueFree during combat).
/// Tracks free membership with a HashSet so nodes hidden by ForceStop()/Unbind() always return cleanly.
/// </summary>
public sealed class NodeObjectPool<T> where T : Node2D, new()
{
    private readonly List<T> _all = new();
    private readonly Stack<T> _free = new();
    private readonly HashSet<T> _freeSet = new();
    private readonly Node _parent;
    private readonly Action<T>? _onCreate;

    public NodeObjectPool(Node parent, int initialCount, int zIndex = 0, Action<T>? onCreate = null)
    {
        _parent = parent;
        _onCreate = onCreate;
        for (int i = 0; i < initialCount; i++)
        {
            var node = new T
            {
                Visible = false,
                ZIndex = zIndex,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest
            };
            _parent.AddChild(node);
            _onCreate?.Invoke(node);
            _all.Add(node);
            _free.Push(node);
            _freeSet.Add(node);
        }
    }

    public IReadOnlyList<T> All => _all;

    public T Acquire()
    {
        if (_free.Count > 0)
        {
            var node = _free.Pop();
            _freeSet.Remove(node);
            node.Visible = true;
            return node;
        }

        // Expand only if exhausted, preserving z-index and initialization hook.
        var extra = new T
        {
            Visible = true,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest
        };
        if (_all.Count > 0)
            extra.ZIndex = _all[0].ZIndex;
        _parent.AddChild(extra);
        _onCreate?.Invoke(extra);
        _all.Add(extra);
        return extra;
    }

    public void Release(T node)
    {
        if (!_freeSet.Add(node)) return;
        node.Visible = false;
        _free.Push(node);
    }

    public void ReleaseAll()
    {
        _free.Clear();
        _freeSet.Clear();
        foreach (var node in _all)
        {
            node.Visible = false;
            _free.Push(node);
            _freeSet.Add(node);
        }
    }
}
