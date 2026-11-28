using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>登场：塔姆图从心脏里升起（rise，没画时用 idle）。这段时间不受伤、不出招；结束后站着，等一个出招间隔再出第一招。</summary>
public partial class RiseState : FinalState
{
    public float Remaining { get; private set; }

    public override string DisplayName => "升起";
    public override float AnimDuration => Seconds;

    private float Seconds => (D as TammuzData)?.RiseSeconds ?? 0.67f;

    public override void Enter(StateMsg msg)
    {
        Pick("rise", "idle");
        B.Stop();
        B.FaceTarget();
        B.SetPresent(true);
        B.HurtBox?.SetInvulnerable(FinalBossBody.RiseSource, true);
        Remaining = Seconds;
        base.Enter(msg);
    }

    public override void Exit() => B.HurtBox?.SetInvulnerable(FinalBossBody.RiseSource, false);

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining > 0.000001f) return;
        B.RestartAttackGap();
        Machine.TransitionTo<StandState>();
    }
}
