using SonOfMud.Combat;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 拥抱判定：双臂合拢，打开 EmbraceHitBox（不能格挡）。打中（扣了血、没打死）就抱住主角 → 抱着；
/// 判定时间走完还没抱住 → 抱空后摇（受伤加倍）。
/// </summary>
public partial class EmbraceState : FinalState
{
    public float Remaining { get; private set; }
    public HitOutcome? LastOutcome { get; private set; }
    private bool _caught;

    public override string DisplayName => "拥抱";
    public override float AnimDuration => D.EmbraceActive;

    public override void Enter(StateMsg msg)
    {
        Pick("embrace", "embrace_windup", "idle");
        LastOutcome = null;
        _caught = false;
        Remaining = D.EmbraceActive;
        B.Facing = B.LockedDirection;
        B.Stop();
        base.Enter(msg);
        B.OpenAttack(B.EmbraceHitBox, D.EmbraceSpec, "embrace");
        SoundBank.Play(D.EmbraceSound);
    }

    public override void Exit() => B.EmbraceHitBox?.Deactivate();

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        if (_caught)
        {
            B.LastEmbraceCaught = true;
            Machine.TransitionTo<EmbraceHoldState>();
            return;
        }
        Remaining -= dt;
        if (Remaining > 0.000001f) return;
        B.LastEmbraceCaught = false;
        Machine.TransitionTo<EmbraceRecoverState>(StateMsg.With(true));
    }

    public override void OnHitLanded(HurtBox target, Hit hit, HitOutcome outcome)
    {
        LastOutcome = outcome;
        if (outcome == HitOutcome.Damaged && B.TryGrab(target.Entity)) _caught = true;
    }
}
