using Godot;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Keeper.States;

/// <summary>蝎尾收招（没被挡住时）：0.5 秒（Q6），结束时蝎尾冷却 EndCast（从 0/20 开始充）→ 逼近。</summary>
public partial class TailRecoverState : KeeperState
{
    public float Remaining { get; private set; }

    public override string DisplayName => "蝎尾收招";
    /// <summary>美术图播待机；长尾巴先在地上停一下，再缩回背上。</summary>
    public override string AnimName => "dormant";
    private Vector2 _from;

    public override void Enter(StateMsg msg)
    {
        K.Stop();
        Remaining = D.TailRecover;
        _from = K.TailTip;
    }

    public override void Exit() => K.HideTail();

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        K.Stop();
        K.ApplyGravity(dt);
        Remaining -= dt;
        // 前 40% 时间尾巴还压在地上，之后缩回背上
        float t = D.TailRecover > 0f ? Mathf.Clamp((1f - Remaining / D.TailRecover - 0.4f) / 0.6f, 0f, 1f) : 1f;
        K.PoseTail(_from.Lerp(K.TailRestTip, Mathf.SmoothStep(0f, 1f, t)));
        if (Remaining > 0.000001f) return;
        K.Tail.EndCast();
        K.RestartAttackGap(); // 出招间隔从这里重新计满
        Machine.TransitionTo<ApproachState>();
    }
}
