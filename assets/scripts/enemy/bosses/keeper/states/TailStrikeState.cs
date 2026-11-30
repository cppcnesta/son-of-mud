using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Keeper.States;

/// <summary>
/// 蝎尾出手：先 0.1 秒过渡，然后在锁定的 X 处打开竖带判定（宽 96、高度覆盖整个房间，只跳躲不开）。
/// Hit 带 3 秒眩晕和 CounterOnBlock。结果是 Blocked → 反制僵直；其他情况（包括没打中）按计时 → 收招。
/// </summary>
public partial class TailStrikeState : KeeperState
{
    public float Remaining { get; private set; }
    public bool Striking { get; private set; }
    public HitOutcome? LastOutcome { get; private set; }
    private bool _countered;

    public override string DisplayName => Striking ? "蝎尾判定" : "蝎尾出手";
    /// <summary>美术图播待机（背上的尾巴被藏掉），长尾巴砸下去由 KeeperBoss.PoseTail 画。</summary>
    public override string AnimName => "dormant";

    public override void Enter(StateMsg msg)
    {
        K.Stop();
        Striking = false;
        _countered = false;
        LastOutcome = null;
        Remaining = D.TailDelay;
        SoundBank.Play(SoundBank.BossTailStab);
    }

    public override void Exit()
    {
        K.TailHitBox?.Deactivate();
        K.TailLocked = false;
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        K.Stop();
        K.ApplyGravity(dt);
        if (_countered)
        {
            Machine.TransitionTo<StaggeredState>();
            return;
        }
        Remaining -= dt;
        // 长尾巴：出手过渡期间从头顶加速砸到锁定处的地面
        float lockedLocal = K.ToLocalX(K.LockedTailX);
        if (!Striking)
        {
            float t = D.TailDelay > 0f ? Mathf.Clamp(1f - Remaining / D.TailDelay, 0f, 1f) : 1f;
            K.PoseTail(new Vector2(lockedLocal, -D.TailHover * (1f - t * t)));
        }
        if (Remaining > 0.000001f) return;
        if (!Striking)
        {
            Striking = true;
            Remaining += D.TailActive;
            K.PoseTail(new Vector2(lockedLocal, 0f));
            K.SlamGround(K.LockedTailX);
            K.PlaceTailBand();
            K.OpenAttack(K.TailHitBox, D.TailSpec, "tail");
            if (_countered) Machine.TransitionTo<StaggeredState>();
            return;
        }
        Machine.TransitionTo<TailRecoverState>();
    }

    public override void OnHitLanded(HurtBox target, Hit hit, HitOutcome outcome)
    {
        LastOutcome = outcome;
        if (outcome == HitOutcome.Blocked && hit.CounterOnBlock) _countered = true;
    }
}
