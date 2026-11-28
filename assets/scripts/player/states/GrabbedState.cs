using Godot;
using SonOfMud.Core;

namespace SonOfMud.Player.States;

/// <summary>
/// 被抓住（最终 Boss 的拥抱，见 Combat.IGrabbable）：不能移动、不能出招，播 stunned；身体每帧往抓取点拉（HoldPull 像素/秒）。
/// 每按一下攻击键（J）或跳跃键（空格）记一次挣脱（MashPresses），什么时候放开由抓人的 Boss 决定（PlayerCharacter.Release）。
/// 照样能挨打（PlayerCharacter.OnDamaged 里不会把这个状态打断）；输入锁不打断它（剧情暂停时整个游戏本来就停着）。
/// </summary>
public partial class GrabbedState : PlayerState
{
    /// <summary>身体往抓取点拉的速度（像素/秒）。</summary>
    public const float HoldPull = 900f;

    public Node Grabber { get; private set; }
    public Vector2 HoldPoint { get; private set; }
    public int MashPresses { get; private set; }

    public override string AnimName => "stunned";
    public override string DisplayName => "被抱住";
    public override bool Lockable => false;

    public override void Enter(StateMsg msg)
    {
        MashPresses = 0;
        P.CloseHitBoxes();
        P.Velocity = Vector2.Zero;
    }

    public override void Exit() => Grabber = null;

    public void Hold(Node grabber, Vector2 point)
    {
        Grabber = grabber;
        HoldPoint = point;
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        if (P.JustPressed(PlayerActions.Attack) || P.JustPressed(PlayerActions.Jump)) MashPresses++;
        float dx = HoldPoint.X - P.GlobalPosition.X;
        float vx = Mathf.Abs(dx) <= HoldPull * dt ? dx / Mathf.Max(dt, 0.0001f) : Mathf.Sign(dx) * HoldPull;
        P.Velocity = new Vector2(vx, P.Velocity.Y);
        P.ApplyGravity(dt);
        // 抓人的一方没了（被打败、换房）：自己放开，回自由状态
        if (Grabber == null || !GodotObject.IsInstanceValid(Grabber) || !Grabber.IsInsideTree()) P.ToFreeState();
    }
}
