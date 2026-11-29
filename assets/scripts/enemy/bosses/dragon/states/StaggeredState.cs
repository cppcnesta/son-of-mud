using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>
/// 被弹反后的眩晕（最后一口被挡住）：StaggerWindow.Begin()——2 秒、受伤 ×1.5、挨打不缩短。
/// 没画眩晕：停在 bite_recover 的最后一帧，代码染黄。结束时啃咬冷却 EndCast，出招间隔重新计满 → 走位。
/// </summary>
public partial class StaggeredState : DragonState
{
    public override string DisplayName => "眩晕";
    public override string AnimName => "bite_recover";
    public override bool AnimFreezeLast => true;

    public override void Enter(StateMsg msg)
    {
        B.Stop();
        B.Stagger?.Begin();
    }

    public override void Exit() => B.Stagger?.End();

    public override void PhysicsUpdate(double delta)
    {
        B.Stop();
        B.ApplyGravity((float)delta);
        if (B.Stagger is { Active: true }) return;
        B.Bite.EndCast();
        B.RestartAttackGap();
        Machine.TransitionTo<ApproachState>();
    }
}
