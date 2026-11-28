using Godot;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 换阶段：塔姆图血量归零 → 身体裂开（split，SplitSeconds 秒，没画时用 idle + 闪白）。无敌、不出招，放开主角。
/// 全屏闪白：SplitFlashIn 开始变亮（split 第 5 格），到 SplitSwapAt 最亮，这一刻换成伊姆杜、换背景（TammuzBoss.SwapToNextForm）；
/// SplitFlashOut（第 7 格结束）开始退，SplitFlashFade 秒退完 → Gone。
/// </summary>
public partial class SplitState : FinalState
{
    public float Elapsed { get; private set; }
    /// <summary>现在的全屏闪白亮度（0~1）。</summary>
    public float Flash { get; private set; }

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
            B.FlashRemaining = TD.SplitSwapAt;
            B.FlashSolid = false;
        }
        Elapsed = 0f;
        Flash = 0f;
        base.Enter(msg);
    }

    public override void Exit()
    {
        T.ClearSplitFlash();
        B.Resolving = false;
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        Elapsed += dt;
        Flash = FlashAt(Elapsed);
        T.SetSplitFlash(Flash);
        if (!T.Swapped && Elapsed >= TD.SplitSwapAt) T.SwapToNextForm();
        if (Elapsed >= Mathf.Max(TD.SplitSeconds, TD.SplitFlashOut + TD.SplitFlashFade)) Machine.TransitionTo<GoneState>();
    }

    /// <summary>t 秒时的闪白亮度：In 之前 0，In→SwapAt 线性变亮，SwapAt→Out 全白，Out 之后 Fade 秒退完。</summary>
    public float FlashAt(float t)
    {
        if (t < TD.SplitFlashIn) return 0f;
        if (t < TD.SplitSwapAt) return Mathf.Clamp((t - TD.SplitFlashIn) / Mathf.Max(TD.SplitSwapAt - TD.SplitFlashIn, 0.0001f), 0f, 1f);
        if (t < TD.SplitFlashOut) return 1f;
        return Mathf.Clamp(1f - (t - TD.SplitFlashOut) / Mathf.Max(TD.SplitFlashFade, 0.0001f), 0f, 1f);
    }
}
