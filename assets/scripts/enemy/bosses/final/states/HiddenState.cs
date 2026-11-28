using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 还没登场：身体隐藏、不受击、不出招。每帧问 Boss 能不能登场（<see cref="FinalBossBody.TryAppear"/>）：
/// 塔姆图等主角走进竞技场（而且没在播剧情），伊姆杜等塔姆图裂开时叫它。
/// </summary>
public partial class HiddenState : FinalState
{
    public override string DisplayName => "未登场";

    public override void Enter(StateMsg msg)
    {
        Play("");
        B.SetPresent(false);
        base.Enter(msg);
    }

    public override void PhysicsUpdate(double delta)
    {
        B.Stop();
        B.TryAppear();
    }
}
