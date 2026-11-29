using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>两口之间的收口：0.23 秒（缩头 + 扑咬 + 收口 = 每 0.7 秒开始一口），播 bite_recover → 下一口缩头。</summary>
public partial class BiteGapState : DragonState
{
    public float Remaining { get; private set; }

    public override string DisplayName => $"收口（咬完第 {B.BiteIndex}/{B.BiteCount} 口）";
    public override string AnimName => "bite_recover";
    public override float AnimDuration => D.BiteGap;

    public override void Enter(StateMsg msg)
    {
        B.Stop();
        Remaining = D.BiteGap;
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        Remaining -= dt;
        if (Remaining > 0.000001f) return;
        B.BiteContinues = true;
        Machine.TransitionTo<BiteWindupState>();
    }
}
