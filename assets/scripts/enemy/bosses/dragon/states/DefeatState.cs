using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>
/// 倒下（任何状态下血量归零都进这里）：
/// ① 立刻：关掉所有判定和受击、清掉易伤，停在 bite_recover 最后一帧闪白 DefeatFlash 秒（外壳碎裂没画，用闪白代替）。
/// ② 闪白结束：写 boss_dragon（通往 S2_06 的门打开、塔姆图雕像出现）、发 BossDefeated（恰好一次，入口门打开、血条收起），
///    接剧情「龙蛇·倒下」（剧本结尾也写 boss_dragon，重复写没关系）→ Gone。
/// </summary>
public partial class DefeatState : DragonState
{
    public float Remaining { get; private set; }

    public override string DisplayName => "倒下";
    public override string AnimName => "bite_recover";
    public override bool AnimFreezeLast => true;

    public override void Enter(StateMsg msg)
    {
        B.Resolving = true;
        B.ShutDownCombat();
        B.FlashRemaining = D.DefeatFlash;
        Remaining = D.DefeatFlash;
        SoundBank.Play(SoundBank.BossDeath);
    }

    public override void PhysicsUpdate(double delta)
    {
        B.Stop();
        B.ApplyGravity((float)delta);
        Remaining -= (float)delta;
        B.FlashRemaining = Remaining;
        if (Remaining > 0.000001f) return;
        B.FlashRemaining = 0f;
        GameSession.Progress.SetVar(B.FlagKey, true);
        B.EmitDefeated();
        B.Resolving = false;
        B.RequestStory(D.DefeatLabel);
        Machine.TransitionTo<GoneState>();
    }
}
