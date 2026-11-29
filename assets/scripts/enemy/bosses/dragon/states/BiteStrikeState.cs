using SonOfMud.Combat;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>
/// 啃咬的一口：扑咬（判定）0.12 秒，身体往前扑 BiteLunge 像素（到场地边为止），打开 BiteHitBox。
/// 结束后：还有下一口 → 收口（BiteGap）；这是最后一口 → 被挡住了就眩晕（Staggered），否则收招（BiteRecover）。
/// </summary>
public partial class BiteStrikeState : DragonState
{
    public float Remaining { get; private set; }
    public HitOutcome? LastOutcome { get; private set; }
    public bool Blocked { get; private set; }

    public override string DisplayName => $"扑咬（第 {B.BiteIndex}/{B.BiteCount} 口）";
    public override string AnimName => "bite_strike";
    public override float AnimDuration => D.BiteActive;

    public override void Enter(StateMsg msg)
    {
        LastOutcome = null;
        Blocked = false;
        Remaining = D.BiteActive;
        B.Facing = B.LockedDirection;
        B.OpenAttack(B.BiteHitBox, D.BiteSpec, "bite");
        SoundBank.Play(SoundBank.BossTailStab);
    }

    public override void Exit() => B.BiteHitBox?.Deactivate();

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.ApplyGravity(dt);
        float x = B.GlobalPosition.X;
        bool room = B.Facing > 0f ? x < B.MaxX : x > B.MinX;
        if (room && D.BiteActive > 0f) B.Move(B.Facing, D.BiteLunge / D.BiteActive);
        else B.Stop();
        Remaining -= dt;
        if (Remaining > 0.000001f) return;
        B.Stop();
        if (B.BiteIndex < B.BiteCount)
        {
            Machine.TransitionTo<BiteGapState>();
        }
        else if (Blocked)
        {
            B.Counters++;
            Machine.TransitionTo<StaggeredState>();
        }
        else
        {
            Machine.TransitionTo<BiteRecoverState>();
        }
    }

    public override void OnHitLanded(HurtBox target, Hit hit, HitOutcome outcome)
    {
        LastOutcome = outcome;
        if (outcome == HitOutcome.Blocked) Blocked = true;
    }
}
