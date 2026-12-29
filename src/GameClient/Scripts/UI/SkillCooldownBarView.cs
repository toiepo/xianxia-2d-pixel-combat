using CoreSimulation.Data.Models;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Row of 4 compact skill cooldown icon slots (Skill1, Skill2, Dash, Ultimate)
/// synced directly from BattleSimulation state without per-frame allocations.
/// </summary>
public partial class SkillCooldownBarView : HBoxContainer
{
    private readonly SkillCooldownSlot[] _slots = new SkillCooldownSlot[4];
    private bool _isP2;

    private ushort _cachedSkill1Id;
    private ushort _cachedSkill2Id;
    private ushort _cachedUltId;
    private object? _cachedMovesetRef;

    private static readonly Color Skill1Accent = new(0.28f, 0.84f, 0.88f);
    private static readonly Color Skill2Accent = new(0.45f, 0.72f, 0.90f);
    private static readonly Color DashAccent = new(0.72f, 0.82f, 0.86f);
    private static readonly Color UltAccent = new(0.90f, 0.76f, 0.30f);

    public SkillCooldownBarView() { }

    public SkillCooldownBarView(bool isP2)
    {
        _isP2 = isP2;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 3);
        Alignment = _isP2 ? AlignmentMode.End : AlignmentMode.Begin;

        var specs = new (SkillIconKind Kind, string KeyP1, string KeyP2, Color Accent)[]
        {
            (SkillIconKind.Skill1Wave, "K", "2", Skill1Accent),
            (SkillIconKind.Skill2DashBlade, "L", "3", Skill2Accent),
            (SkillIconKind.DashWind, "U", "4", DashAccent),
            (SkillIconKind.UltimateSword, "O", "6", UltAccent)
        };

        for (int i = 0; i < specs.Length; i++)
        {
            int idx = _isP2 ? specs.Length - 1 - i : i;
            var sp = specs[idx];
            var slot = new SkillCooldownSlot();
            AddChild(slot);
            slot.Configure(sp.Kind, _isP2 ? sp.KeyP2 : sp.KeyP1, sp.Accent);
            _slots[idx] = slot;
        }
    }

    public void LoadIcons(string assetsRoot, string characterId)
    {
        string[] names = { "skill_1.png", "skill_2.png", "dash.png", "ult_cast.png" };
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is null) continue;
            string primary = Path.Combine(assetsRoot, "Characters", characterId, "icons", names[i]);
            string fallback = Path.Combine(assetsRoot, "Characters", "sword_cultivator_01", "icons", names[i]);
            string chosen = File.Exists(primary) ? primary : (File.Exists(fallback) ? fallback : "");
            if (string.IsNullOrEmpty(chosen))
            {
                _slots[i].SetIconTexture(null);
                continue;
            }
            var img = new Image();
            _slots[i].SetIconTexture(img.Load(chosen) == Error.Ok ? ImageTexture.CreateFromImage(img) : null);
        }
    }

    public void Sync(BattleSimulation sim, int playerIndex)
    {
        ref readonly var fighter = ref (playerIndex == 1 ? ref sim.P2 : ref sim.P1);
        var moveset = playerIndex == 1 ? sim.P2Moveset : sim.Moveset;
        var statsData = playerIndex == 1 ? sim.P2Stats : sim.Stats;
        var modeStats = statsData.GetStats(sim.Mode);

        if (!ReferenceEquals(_cachedMovesetRef, moveset))
        {
            _cachedMovesetRef = moveset;
            sim.Registry.TryGetId("skill_1", out _cachedSkill1Id);
            sim.Registry.TryGetId("skill_2", out _cachedSkill2Id);
            sim.Registry.TryGetId("ult_cast", out _cachedUltId);
        }

        FixedInt cdScale = (playerIndex == 1 && sim.Match.BattleMode == BattleMode.PvEBoss && sim.BossConfig is not null && sim.Match.BossPhase >= 2)
            ? sim.BossConfig.Phase2CooldownScale
            : FixedInt.One;

        SyncMoveSlot(_slots[0], in fighter, moveset, _cachedSkill1Id, sim.Mode, cdScale);
        SyncMoveSlot(_slots[1], in fighter, moveset, _cachedSkill2Id, sim.Mode, cdScale);

        _slots[2].ApplyState(fighter.DashCooldown, modeStats.DashCooldownFrames, hasEnoughQi: true);

        int ultCost = 100;
        if (_cachedUltId != 0 && moveset.TryGetMove(_cachedUltId, out var ultMove) && ultMove is not null)
            ultCost = System.Math.Max(1, ultMove.GetStats(sim.Mode).QiCost);
        float qiRatio = Mathf.Clamp((float)fighter.Qi / ultCost, 0f, 1f);
        _slots[3].ApplyState(
            _cachedUltId != 0 ? fighter.Cooldowns.GetRemaining(_cachedUltId) : 0,
            maxCooldownFrames: 1,
            hasEnoughQi: fighter.Qi >= ultCost,
            qiChargeRatio: qiRatio);
    }

    private static void SyncMoveSlot(
        SkillCooldownSlot slot,
        in CoreSimulation.Combat.FighterState fighter,
        MovesetData moveset,
        ushort moveId,
        CombatMode mode,
        FixedInt cdScale)
    {
        if (moveId == 0 || !moveset.TryGetMove(moveId, out var move) || move is null)
        {
            slot.ApplyState(0, 1, hasEnoughQi: false);
            return;
        }

        var ms = move.GetStats(mode);
        int maxCd = ms.CooldownFrames > 0
            ? (cdScale.Raw > 0 && cdScale != FixedInt.One
                ? System.Math.Max(1, (FixedInt.FromInt(ms.CooldownFrames) * cdScale).ToIntTruncated())
                : ms.CooldownFrames)
            : 1;
        slot.ApplyState(fighter.Cooldowns.GetRemaining(moveId), maxCd, fighter.Qi >= ms.QiCost);
    }
}
