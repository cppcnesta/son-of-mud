using SonOfMud.Combat;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>
/// 横扫判定：尾巴贴地扫过头前一片（HitBox），按计时收招（挥空也一样）。
/// 结果是 Blocked、Damaged 或 Killed（被挡住也算打中）→ 啃咬剩余冷却减 3 秒（只在啃咬回充中生效）。
/// </summary>
public partial class SweepStrikeState : DragonState
{
    public float Remaining { get; private set; }
    public HitOutcome? LastOutcome { get; private set; }

    public override string DisplayName => "横扫";
    public override string AnimName => "sweep_strike";
    public override float AnimDuration => D.SweepActive;

    public override void Enter(StateMsg msg)
    {
        LastOutcome = null;
        Remaining = D.SweepActive;
        B.Facing = B.LockedDirection;
        B.Stop();
        B.OpenAttack(B.SweepHitBox, D.SweepSpec, "sweep");
        SoundBank.Play(SoundBank.BossSweep);
    }

    public override void Exit() => B.SweepHitBox?.Deactivate();

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining <= 0.000001f) Machine.TransitionTo<SweepRecoverState>();
    }

    public override void OnHitLanded(HurtBox target, Hit hit, HitOutcome outcome)
    {
        LastOutcome = outcome;
        if (outcome is HitOutcome.Blocked or HitOutcome.Damaged or HitOutcome.Killed)
            if (B.Bite.Reduce(D.SweepReducesBite)) B.BiteReductions++;
    }
}
