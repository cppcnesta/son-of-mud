using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 伊姆杜被打败（任何状态下血量归零都进这里）：
/// ① 立刻：关掉判定和受击框、放开主角、召唤物全部消失；身体碎裂（defeat，没画时停在 idle）并闪白 DefeatFlash 秒。
/// ② 闪白结束：写 boss_final、发 BossDefeated（恰好一次，入口门打开、血条收起），镜头恢复跟随主角，
///    接剧情「最终Boss」（？？？改名为穆尔图库尔 → 真相 → 泥板「名字」→ 结局选项）→ Gone。
/// </summary>
public partial class DefeatState : FinalState
{
    public float Remaining { get; private set; }

    private ImdugudBoss I => (ImdugudBoss)B;

    public override string DisplayName => "碎裂";
    public override float AnimDuration => I.Imdugud.DefeatFlash;

    public override void Enter(StateMsg msg)
    {
        Pick("defeat", "idle");
        B.Resolving = true;
        B.ShutDownCombat();
        I.ClearMinions();
        I.SetParts(false, false);
        B.FlashSolid = false;
        B.FlashRemaining = I.Imdugud.DefeatFlash;
        Remaining = I.Imdugud.DefeatFlash;
        base.Enter(msg);
    }

    public override void PhysicsUpdate(double delta)
    {
        B.Stop();
        Remaining -= (float)delta;
        if (Remaining > 0.000001f) return;
        B.FlashRemaining = 0f;
        GameSession.Progress.SetVar(B.FlagKey, true);
        B.EmitDefeated();
        B.Resolving = false;
        I.FrameCamera(false);
        I.RequestStory(I.Imdugud.DefeatLabel);
        Machine.TransitionTo<GoneState>();
    }
}
