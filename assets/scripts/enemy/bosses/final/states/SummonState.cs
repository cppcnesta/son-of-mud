using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 召唤泥人（summon）：前摇 SummonWindup 秒，心脏收紧、重重搏动一次，这段时间心脏能打（×1.5）；
/// 结束时在场地两侧叫出虔诚泥人和塔庙泥卫（场上最多 SummonMax 个），召唤冷却 EndCast → 站着。
/// </summary>
public partial class SummonState : FinalState
{
    public float Remaining { get; private set; }

    private ImdugudBoss I => (ImdugudBoss)B;

    public override string DisplayName => "召唤";
    public override float AnimDuration => I.Imdugud.SummonWindup;

    public override void Enter(StateMsg msg)
    {
        Pick("summon", "idle");
        B.Stop();
        I.Summon.BeginCast();
        Remaining = I.Imdugud.SummonWindup;
        base.Enter(msg);
    }

    public override void PhysicsUpdate(double delta)
    {
        B.Stop();
        Remaining -= (float)delta;
        if (Remaining > 0.000001f) return;
        I.SpawnMinions();
        I.Summon.EndCast();
        B.RestartAttackGap();
        Machine.TransitionTo<StandState>();
    }
}
