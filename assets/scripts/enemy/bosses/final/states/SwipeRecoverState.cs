using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 挥开手收手（swipe_recover；没画时停在 swipe 最后一帧），SwipeRecover 秒。
/// 挥的时候已经在播 swipe_recover 的话接着播（不从头来）。结束时冷却 EndCast，出招间隔重新计满 → 站着。
/// </summary>
public partial class SwipeRecoverState : FinalState
{
    public float Remaining { get; private set; }
    private bool _continues;

    public override string DisplayName => "挥开手收手";
    public override float AnimDuration => D.SwipeRecover;
    public override bool AnimContinues => _continues;

    public override void Enter(StateMsg msg)
    {
        _continues = msg?.Payload is true;
        if (_continues) Play("swipe_recover");
        else Pick("swipe_recover", "swipe", "swipe_windup", "idle");
        Remaining = D.SwipeRecover;
        B.Stop();
        base.Enter(msg);
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining > 0.000001f) return;
        B.Swipe.EndCast();
        B.RestartAttackGap();
        Machine.TransitionTo<StandState>();
    }
}
