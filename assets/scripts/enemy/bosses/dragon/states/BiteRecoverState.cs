using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>咬完收招：0.6 秒，播 bite_recover。结束时啃咬冷却 EndCast（8 秒从这里开始算），出招间隔重新计满 → 走位。</summary>
public partial class BiteRecoverState : DragonState
{
    public float Remaining { get; private set; }

    public override string DisplayName => "啃咬收招";
    public override string AnimName => "bite_recover";
    public override float AnimDuration => D.BiteRecover;

    public override void Enter(StateMsg msg)
    {
        B.Stop();
        Remaining = D.BiteRecover;
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining > 0.000001f) return;
        B.Bite.EndCast();
        B.RestartAttackGap();
        Machine.TransitionTo<ApproachState>();
    }
}
