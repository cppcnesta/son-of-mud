using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>拥抱前摇：双臂慢慢张开到最大（预警），朝向在进入时锁定；拥抱冷却 BeginCast。</summary>
public partial class EmbraceWindupState : FinalState
{
    public float Remaining { get; private set; }

    public override string DisplayName => "拥抱前摇";
    public override float AnimDuration => D.EmbraceWindup;

    public override void Enter(StateMsg msg)
    {
        Pick("embrace_windup", "idle");
        B.Stop();
        B.FaceTarget();
        B.LockedDirection = B.Facing;
        B.Embrace.BeginCast();
        Remaining = D.EmbraceWindup;
        base.Enter(msg);
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.Facing = B.LockedDirection;
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining <= 0.000001f) Machine.TransitionTo<EmbraceState>();
    }
}
