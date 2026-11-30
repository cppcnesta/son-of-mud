using Godot;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Keeper.States;

/// <summary>
/// 蝎尾瞄准：3 秒，HurtBox 无敌（受击返回 Invulnerable）、不能移动，显示瞄准预警；蝎尾冷却 BeginCast。
/// 瞄准结束时锁定玩家当时的 X 坐标 → 蝎尾出手。
/// </summary>
public partial class TailAimState : KeeperState
{
    public float Remaining { get; private set; }

    public override string DisplayName => "蝎尾瞄准";
    /// <summary>美术图播待机（背上的尾巴被藏掉），长尾巴由 KeeperBoss.PoseTail 画。</summary>
    public override string AnimName => "dormant";
    private float _elapsed;

    public override void Enter(StateMsg msg)
    {
        K.Stop();
        K.TurnToTarget();
        K.Tail.BeginCast();
        K.HurtBox?.SetInvulnerable(KeeperBoss.TailAimSource, true);
        K.Aiming = true;
        K.TailLocked = false;
        K.AimX = K.HasTarget ? K.Target.GlobalPosition.X : K.GlobalPosition.X;
        Remaining = D.TailAim;
        _elapsed = 0f;
        K.PoseTail(K.TailRestTip);
        // 格挡教学：第一次抬尾巴时记下提示（已经看过 / 记过就不动），字幕在瞄准这几秒里出现
        if (!string.IsNullOrEmpty(D.TailTutorialFlag) && !GameSession.Progress.Flag(D.TailTutorialFlag)) GameSession.Progress.SetVar(D.TailTutorialFlag, true);
    }

    public override void Exit()
    {
        K.HurtBox?.SetInvulnerable(KeeperBoss.TailAimSource, false);
        K.Aiming = false;
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        K.Stop();
        K.ApplyGravity(dt);
        if (K.HasTarget) K.AimX = K.Target.GlobalPosition.X;
        // 长尾巴：从背上伸出去，尖端悬在主角头顶 TailHover 处，上下晃
        _elapsed += dt;
        float grow = Mathf.SmoothStep(0f, 1f, D.TailGrow > 0f ? _elapsed / D.TailGrow : 1f);
        Vector2 hover = new(K.ToLocalX(K.AimX), -D.TailHover + 14f * Mathf.Sin(_elapsed * 7f));
        K.PoseTail(K.TailRestTip.Lerp(hover, grow));
        Remaining -= dt;
        if (Remaining > 0.000001f) return;
        K.LockedTailX = K.AimX;
        K.TailLocked = true;
        Machine.TransitionTo<TailStrikeState>();
    }
}
