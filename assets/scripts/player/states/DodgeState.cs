using Godot;
using SonOfMud.Core;

namespace SonOfMud.Player.States;

/// <summary>
/// 闪避：进入时锁定当前形态的闪避参数并开始冷却（水 0.65 / 泥 4 秒）。
/// 无敌（战斗策划表 G4）：从开始算 DodgeInvulnerable 秒（水 0.15，泥 0 没有），到时或闪避被打断时关掉。
/// 结束（或被打断）时开始该形态的减速恢复（泥：1 秒，从 20% 恢复）。
/// </summary>
public partial class DodgeState : PlayerState
{
    private FormConfig _profile;

    public static readonly StringName InvulnerableSource = "dodge";

    public float Remaining { get; private set; }
    /// <summary>无敌还剩多少秒。</summary>
    public float InvulnerableRemaining { get; private set; }
    public FormConfig Profile => _profile;

    public override string AnimName => "dodge";
    public override string DisplayName => "闪避";
    public override float AnimDuration => _profile?.DodgeDuration ?? 0f;

    public override void Enter(StateMsg msg)
    {
        _profile = P.Forms.Current;
        float axis = P.Axis;
        if (axis != 0f) P.Facing = Mathf.Sign(axis);
        P.Timers.DodgeCooldown = _profile.DodgeCooldown;
        Remaining = _profile.DodgeDuration;
        InvulnerableRemaining = Mathf.Max(0f, _profile.DodgeInvulnerable);
        P.HurtBox.SetInvulnerable(InvulnerableSource, InvulnerableRemaining > 0f);
        SoundBank.Play(SoundBank.PlayerDodge);
    }

    public override void Exit()
    {
        InvulnerableRemaining = 0f;
        P.HurtBox.SetInvulnerable(InvulnerableSource, false);
        if (_profile != null && _profile.PenaltyDuration > 0f)
            P.Timers.Recovery.Start(MovementRecovery.Source.Dodge, _profile.PenaltyDuration,
                _profile.PenaltyInitialMultiplier, _profile.RecoveryCurve);
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        P.Velocity = new Vector2(P.Facing * _profile.DodgeSpeed, P.Velocity.Y);
        P.ApplyGravity(dt);
        Remaining -= dt;
        if (InvulnerableRemaining > 0f)
        {
            InvulnerableRemaining = Mathf.Max(0f, InvulnerableRemaining - dt);
            if (InvulnerableRemaining <= 0.000001f) P.HurtBox.SetInvulnerable(InvulnerableSource, false);
        }
        if (Remaining <= 0.000001f) P.ToFreeState();
    }
}
