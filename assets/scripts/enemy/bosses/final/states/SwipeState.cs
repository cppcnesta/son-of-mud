using SonOfMud.Combat;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 挥开手：打开挥开手判定（伤害 20、击退 400，能格挡），按计时进收手（挥空也一样）。
/// 动画：有 swipe 就播它；没画 swipe 但画了 swipe_recover（伊姆杜这套图把挥出去和收回来画在一张里）时，
/// swipe_recover 从这里开始播、拉伸到「挥 + 收手」的总时长，收手状态接着播不重来（<see cref="CombinedWithRecover"/>）；都没有就停在前摇最后一帧。
/// </summary>
public partial class SwipeState : FinalState
{
    public float Remaining { get; private set; }
    public HitOutcome? LastOutcome { get; private set; }
    /// <summary>这次挥和收手共用 swipe_recover 一段动画。</summary>
    public bool CombinedWithRecover { get; private set; }

    public override string DisplayName => "挥开手";
    public override float AnimDuration => CombinedWithRecover ? D.SwipeActive + D.SwipeRecover : D.SwipeActive;

    public override void Enter(StateMsg msg)
    {
        CombinedWithRecover = !B.HasArt("swipe") && B.HasArt("swipe_recover");
        if (CombinedWithRecover) Play("swipe_recover");
        else Pick("swipe", "swipe_windup", "idle");
        LastOutcome = null;
        Remaining = D.SwipeActive;
        B.Facing = B.LockedDirection;
        B.Stop();
        base.Enter(msg);
        B.OpenAttack(B.SwipeHitBox, D.SwipeSpec, "swipe");
        SoundBank.Play(D.SwipeSound);
    }

    public override void Exit() => B.SwipeHitBox?.Deactivate();

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining <= 0.000001f) Machine.TransitionTo<SwipeRecoverState>(StateMsg.With(CombinedWithRecover));
    }

    public override void OnHitLanded(HurtBox target, Hit hit, HitOutcome outcome) => LastOutcome = outcome;
}
