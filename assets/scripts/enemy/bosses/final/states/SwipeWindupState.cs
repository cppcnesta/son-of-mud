using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>挥开手前摇：手臂往回收；朝向（伊姆杜是挥哪半边）在进入时定下；挥开手冷却 BeginCast。</summary>
public partial class SwipeWindupState : FinalState
{
    public float Remaining { get; private set; }

    public override string DisplayName => "挥开手前摇";
    public override float AnimDuration => D.SwipeWindup;

    public override void Enter(StateMsg msg)
    {
        Pick("swipe_windup", "idle");
        B.Stop();
        B.PrepareSwipe();
        B.Swipe.BeginCast();
        Remaining = D.SwipeWindup;
        base.Enter(msg);
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.Facing = B.LockedDirection;
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining <= 0.000001f) Machine.TransitionTo<SwipeState>();
    }
}
