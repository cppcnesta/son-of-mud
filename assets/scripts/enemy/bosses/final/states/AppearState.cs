using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 伊姆杜登场（塔姆图闪白最亮那一刻开始）：显示出来（idle），镜头固定框住整个场地；受击框都关着。
/// AppearDelay 秒后（全屏闪白退完）请求对话框「我的儿子。」（剧情暂停游戏，这段时间计时也停）；
/// 对话播完、游戏恢复后的第一帧开打：发 BossEncounterStarted（血条换成伊姆杜的），站一个出招间隔再出第一招。
/// </summary>
public partial class AppearState : FinalState
{
    public float Remaining { get; private set; }
    public bool LineRequested { get; private set; }

    private ImdugudBoss I => (ImdugudBoss)B;

    public override string DisplayName => "登场";

    public override void Enter(StateMsg msg)
    {
        Play("idle");
        B.SetPresent(true);
        I.FrameCamera(true);
        Remaining = I.Imdugud.AppearDelay;
        LineRequested = false;
        base.Enter(msg);
    }

    public override void PhysicsUpdate(double delta)
    {
        B.Stop();
        Remaining -= (float)delta;
        if (Remaining > 0.000001f) return;
        if (!LineRequested)
        {
            LineRequested = true;
            I.RequestStory(I.Imdugud.AppearLabel);
            return;
        }
        if (PauseService.IsPaused) return;
        B.BeginFight();
        B.RestartAttackGap();
        Machine.TransitionTo<StandState>();
    }
}
