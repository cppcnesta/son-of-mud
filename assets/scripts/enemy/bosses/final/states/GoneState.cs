using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 已退场（终态）：塔姆图裂开以后、伊姆杜碎裂以后都是这个。身体隐藏、不受击、没有碰撞。
/// 以后再进这个房间（boss_final 已是 true）两个都直接是这个状态。
/// </summary>
public partial class GoneState : FinalState
{
    public override string DisplayName => "已退场";

    public override void Enter(StateMsg msg)
    {
        Play("");
        B.ShutDownCombat();
        B.FlashRemaining = 0f;
        B.SetPresent(false);
        B.CollisionLayer = 0;
        B.Velocity = Godot.Vector2.Zero;
        base.Enter(msg);
    }

    public override void PhysicsUpdate(double delta) => B.Stop();
}
