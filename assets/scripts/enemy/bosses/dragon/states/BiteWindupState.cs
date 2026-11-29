using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>
/// 啃咬的一口：缩头（前摇）0.35 秒（二阶段 ×0.8）。从走位进来是第 1 口：按阶段定下这一套咬几口、啃咬冷却 BeginCast；
/// 从收口进来（B.BiteContinues）是下一口。每一口开始时都重新转向主角（主角从身下穿过去，下一口就咬向另一边）。
/// </summary>
public partial class BiteWindupState : DragonState
{
    public float Duration { get; private set; }
    public float Remaining { get; private set; }

    public override string DisplayName => $"缩头（第 {B.BiteIndex}/{B.BiteCount} 口）";
    public override string AnimName => "bite_windup";
    public override float AnimDuration => Duration;

    public override void Enter(StateMsg msg)
    {
        B.Stop();
        if (!B.BiteContinues)
        {
            B.BiteCount = B.BitesThisPhase;
            B.BiteIndex = 0;
            B.Bite.BeginCast();
            B.BiteSets++;
        }
        B.BiteContinues = false;
        B.BiteIndex++;
        B.FaceTarget();
        B.LockedDirection = B.Facing;
        Duration = D.BiteWindup * B.WindupScale;
        Remaining = Duration;
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.Facing = B.LockedDirection;
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining <= 0.000001f) Machine.TransitionTo<BiteStrikeState>();
    }
}
