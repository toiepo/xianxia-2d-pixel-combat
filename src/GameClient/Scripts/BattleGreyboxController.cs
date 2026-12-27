using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Simulation;
using Godot;

namespace GameClient;

/// <summary>
/// Hosts the 60Hz fixed-timestep BattleSimulation loop, binds keyboard InputRouterNode,
/// drives camera/debug renderer, and supports F5 JSON Hot-Reload without crashing.
/// </summary>
public partial class BattleGreyboxController : Node2D
{
    private const double FixedDt = 1.0 / 60.0;

    private BattleSimulation? _sim;
    private readonly StringIdRegistry _registry = new();
    private InputRouterNode _inputRouter = null!;
    private GreyboxDebugRenderer _renderer = null!;
    private ArenaCameraController _camera = null!;
    private Label _statusLabel = null!;

    private double _accumulator;
    private string _assetsRoot = "";
    private string _lastReloadMsg = "Loaded OK";

    public override void _Ready()
    {
        _inputRouter = GetNode<InputRouterNode>("InputRouter");
        _renderer = GetNode<GreyboxDebugRenderer>("GreyboxDebugRenderer");
        _camera = GetNode<ArenaCameraController>("ArenaCamera");
        _statusLabel = GetNode<Label>("HudLayer/StatusLabel");

        _assetsRoot = ResolveAssetsRoot();
        LoadInitialSimulation();
        UpdateHud();
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
            return;

        if (key.Keycode == Key.F5)
        {
            TryHotReload();
            UpdateHud();
        }
        else if (key.Keycode == Key.F2)
        {
            _inputRouter.P2IsDummy = !_inputRouter.P2IsDummy;
            UpdateHud();
        }
        else if (key.Keycode == Key.R)
        {
            _sim?.Reset();
            UpdateHud();
        }
    }

    public override void _Process(double delta)
    {
        if (_sim is null) return;

        _accumulator += System.Math.Min(delta, 0.1);
        while (_accumulator >= FixedDt)
        {
            int nextTick = _sim.Tick + 1;
            var p1 = _inputRouter.SampleP1(nextTick);
            var p2 = _inputRouter.SampleP2(nextTick);
            _sim.Step(p1, p2);
            _accumulator -= FixedDt;
        }

        _camera.UpdateCamera(_sim.P1.Position, _sim.P2.Position, _sim.Arena.Bounds);
        _renderer.SetSimulation(_sim);
        UpdateHud();
    }

    private void LoadInitialSimulation()
    {
        var arena = JsonDataLoader.LoadArenaFromFile(GetArenaPath(), _registry);
        var stats = JsonDataLoader.LoadStatsFromFile(GetStatsPath(), _registry);
        var moves = JsonDataLoader.LoadMovesetFromFile(GetMovesetPath(), _registry);
        var projs = JsonDataLoader.LoadProjectilesFromFile(GetProjectilesPath(), _registry);

        if (!arena.Success || !stats.Success || !moves.Success || !projs.Success)
        {
            _lastReloadMsg = $"LOAD FAIL: {arena.Error ?? stats.Error ?? moves.Error ?? projs.Error}";
            GD.PushError(_lastReloadMsg);
            return;
        }

        _sim = new BattleSimulation(arena.Value!, stats.Value!, moves.Value!, _registry, CombatMode.Pvp, projs.Value!);
        _renderer.SetSimulation(_sim);
    }

    private void TryHotReload()
    {
        var arena = JsonDataLoader.LoadArenaFromFile(GetArenaPath(), _registry);
        var stats = JsonDataLoader.LoadStatsFromFile(GetStatsPath(), _registry);
        var moves = JsonDataLoader.LoadMovesetFromFile(GetMovesetPath(), _registry);
        var projs = JsonDataLoader.LoadProjectilesFromFile(GetProjectilesPath(), _registry);

        if (!arena.Success || !stats.Success || !moves.Success || !projs.Success)
        {
            _lastReloadMsg = $"RELOAD ERR (kept old): {arena.Error ?? stats.Error ?? moves.Error ?? projs.Error}";
            GD.PushWarning(_lastReloadMsg);
            return;
        }

        if (_sim is null)
            _sim = new BattleSimulation(arena.Value!, stats.Value!, moves.Value!, _registry, CombatMode.Pvp, projs.Value!);
        else
            _sim.HotReload(arena.Value!, stats.Value!, moves.Value!, projs.Value!);

        _lastReloadMsg = $"Hot-Reload OK (tick {_sim.Tick})";
        GD.Print(_lastReloadMsg);
    }

    private void UpdateHud()
    {
        string dummy = _inputRouter.P2IsDummy ? "ON" : "OFF";
        int secs = _sim is null ? 90 : (_sim.RoundTimerFrames + 59) / 60;
        string freeze = _sim is not null && _sim.SuperFreezeFrames > 0 ? $" | SUPER FREEZE ({_sim.SuperFreezeFrames}f)" : "";
        _statusLabel.Text =
            $"T:{secs}s{freeze} | P1: WASD+Space, J/K/L/U/I/O | F2 Dummy:{dummy} | F5 Reload | R Reset\n" +
            _lastReloadMsg;
    }

    private string ResolveAssetsRoot()
    {
        string projectDir = ProjectSettings.GlobalizePath("res://");
        return Path.GetFullPath(Path.Combine(projectDir, "..", "..", "Assets"));
    }

    private string GetArenaPath() => Path.Combine(_assetsRoot, "Stages", "cloud_pavilion_01", "arena.json");
    private string GetStatsPath() => Path.Combine(_assetsRoot, "Characters", "sword_cultivator_01", "stats.json");
    private string GetMovesetPath() => Path.Combine(_assetsRoot, "Characters", "sword_cultivator_01", "moveset.json");
    private string GetProjectilesPath() => Path.Combine(_assetsRoot, "Characters", "sword_cultivator_01", "projectiles.json");
}
