using Godot;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 换阶段（塔姆图的退场）：血量归零 → 身体裂开（split，拉伸到 SplitSeconds 秒，没画时用 idle + 闪白）。无敌、不出招，放开主角。
/// SplitCollapseAt（第 5 格，心脏闪光最亮的几格开始）：旧场景崩坏、伊姆杜跟着上场（TammuzBoss.SwapToNextForm）；
/// SplitFadeFrom → SplitHideAt（第 7 格结束）塔姆图淡出、隐藏；SplitSeconds 到 → Gone。
/// </summary>
public partial class SplitState : FinalState
{
    public float Elapsed { get; private set; }

    private TammuzBoss T => (TammuzBoss)B;
    private TammuzData TD => T.Tammuz;

    public override string DisplayName => "裂开";
    public override float AnimDuration => TD.SplitSeconds;

    public override void Enter(StateMsg msg)
    {
        Pick("split", "idle");
        B.Resolving = true;
        B.ShutDownCombat();
        if (B.HurtBox != null) B.HurtBox.Receiving = false;
        if (!B.HasArt("split"))
        {
            B.FlashRemaining = TD.SplitCollapseAt;
            B.FlashSolid = false;
        }
        Elapsed = 0f;
        base.Enter(msg);
    }

    public override void Exit()
    {
        B.Modulate = Colors.White;
        B.Resolving = false;
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        Elapsed += dt;
        if (!T.Swapped && Elapsed >= TD.SplitCollapseAt) T.SwapToNextForm();
        float fade = Mathf.Clamp((Elapsed - TD.SplitFadeFrom) / Mathf.Max(TD.SplitHideAt - TD.SplitFadeFrom, 0.0001f), 0f, 1f);
        B.Modulate = new Color(1f, 1f, 1f, 1f - fade);
        if (Elapsed >= TD.SplitHideAt && B.Visible) B.SetPresent(false);
        if (Elapsed >= Mathf.Max(TD.SplitSeconds, TD.SplitHideAt)) Machine.TransitionTo<GoneState>();
    }
}
