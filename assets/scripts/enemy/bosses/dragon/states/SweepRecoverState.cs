using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>
/// 横扫收招：0.5 秒，期间受伤 ×2（受击不缩短）。没画单独的收招，停在横扫出手的最后一帧。
/// 结束时横扫冷却 EndCast（5 秒从这里开始算），出招间隔重新计满 → 走位。
/// </summary>
public partial class SweepRecoverState : DragonState
{
    public float Remaining { get; private set; }

    public override string DisplayName => "横扫收招";
    public override string AnimName => "sweep_strike";
    public override bool AnimFreezeLast => true;

    public override void Enter(StateMsg msg)
    {
        B.Stop();
        Remaining = D.SweepRecover;
        B.Stats.SetIncomingMultiplier(DragonBoss.SweepVulnerableSource, D.SweepRecoverMultiplier);
    }

    public override void Exit() => B.Stats.SetIncomingMultiplier(DragonBoss.SweepVulnerableSource, 1f);

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining > 0.000001f) return;
        B.Sweep.EndCast();
        B.RestartAttackGap();
        Machine.TransitionTo<ApproachState>();
    }
}
