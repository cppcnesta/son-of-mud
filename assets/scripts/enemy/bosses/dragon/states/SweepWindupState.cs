using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>横扫前摇：站着不动 0.8 秒（二阶段 ×0.8），朝向在进入时锁定；横扫冷却 BeginCast。主角离开范围也照样出手。</summary>
public partial class SweepWindupState : DragonState
{
    public float Duration { get; private set; }
    public float Remaining { get; private set; }

    public override string DisplayName => "横扫前摇";
    public override string AnimName => "sweep_windup";
    public override float AnimDuration => Duration;

    public override void Enter(StateMsg msg)
    {
        B.Stop();
        B.FaceTarget();
        B.LockedDirection = B.Facing;
        B.Sweep.BeginCast();
        B.Sweeps++;
        Duration = D.SweepWindup * B.WindupScale;
        Remaining = Duration;
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.Facing = B.LockedDirection;
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining <= 0.000001f) Machine.TransitionTo<SweepStrikeState>();
    }
}
