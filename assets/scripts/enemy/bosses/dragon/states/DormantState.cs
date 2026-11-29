namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>趴着等：不动，等主角进入竞技场 → 开战（发 BossEncounterStarted、字幕「龙蛇·战斗」）→ 走位。</summary>
public partial class DormantState : DragonState
{
    public override string DisplayName => "趴着";
    public override string AnimName => "dormant";

    public override void PhysicsUpdate(double delta)
    {
        B.Stop();
        B.ApplyGravity((float)delta);
        if (!B.HasTarget || !B.InArena(B.Target.GlobalPosition)) return;
        B.BeginFight();
        Machine.TransitionTo<ApproachState>();
    }
}
