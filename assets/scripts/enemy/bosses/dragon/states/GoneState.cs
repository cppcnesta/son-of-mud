using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>已击败（终态）：身体隐藏、关掉碰撞和判定。以后再进这个房间（boss_dragon 已是 true）直接是这个状态。</summary>
public partial class GoneState : DragonState
{
    public override string DisplayName => "已击败";

    public override void Enter(StateMsg msg)
    {
        B.ShutDownCombat();
        B.FlashRemaining = 0f;
        B.Visible = false;
        B.CollisionLayer = 0;
        B.Velocity = Godot.Vector2.Zero;
    }

    public override void PhysicsUpdate(double delta) => B.Stop();
}
