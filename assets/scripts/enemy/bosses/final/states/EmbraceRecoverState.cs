using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 拥抱后摇（embrace_recover；没画时停在 embrace 最后一帧），EmbraceRecover 秒：
/// 抱空（Whiff）时是反击窗口，塔姆图整个身体受伤 ×1.5、伊姆杜露出心脏 ×1.5；放开主角以后的后摇不加倍。
/// 结束时拥抱冷却 EndCast，出招间隔重新计满 → 站着。
/// </summary>
public partial class EmbraceRecoverState : FinalState
{
    public float Remaining { get; private set; }
    /// <summary>这次是抱空（反击窗口）。</summary>
    public bool Whiff { get; private set; }

    public override string DisplayName => Whiff ? "抱空后摇" : "放开后摇";
    public override float AnimDuration => D.EmbraceRecover;

    public override void Enter(StateMsg msg)
    {
        Pick("embrace_recover", "embrace", "embrace_windup", "idle");
        Whiff = msg?.Payload is true;
        Remaining = D.EmbraceRecover;
        B.Stop();
        if (Whiff) B.SetWhiffWindow(true);
        base.Enter(msg);
    }

    public override void Exit() => B.SetWhiffWindow(false);

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining > 0.000001f) return;
        B.Embrace.EndCast();
        B.RestartAttackGap();
        Machine.TransitionTo<StandState>();
    }
}
