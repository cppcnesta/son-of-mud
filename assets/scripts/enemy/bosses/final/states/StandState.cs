using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>站着 / 等出招（idle 循环）：不移动，死区外面朝主角；出招间隔走完后由 Boss 挑一招（TryStartAttack）。</summary>
public partial class StandState : FinalState
{
    public override string DisplayName => "站着";

    public override void Enter(StateMsg msg)
    {
        Play("idle");
        base.Enter(msg);
    }

    public override void PhysicsUpdate(double delta)
    {
        B.Stop();
        B.ApplyGravity((float)delta);
        if (!B.FightActive || !B.HasTarget) return;
        B.FaceTargetOutsideDeadzone();
        if (B.AttackGapRemaining > 0f) return;
        B.TryStartAttack();
    }
}
