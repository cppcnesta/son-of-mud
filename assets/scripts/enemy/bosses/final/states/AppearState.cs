using Godot;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 伊姆杜上场（塔姆图 split 第 5 格、旧场景开始崩坏的那一刻开始）：idle，AppearRise 秒内从 AppearRiseDistance 下面升上来、
/// 从透明变成不透明（只动图，身体不动）；镜头用 CameraMoveSeconds 秒移到固定取景；受击框都关着。
/// AppearDelay 秒后（场景崩完、镜头到位）请求对话框「我的儿子。」（剧情暂停游戏，这段时间计时也停）；
/// 对话播完、游戏恢复后的第一帧开打：发 BossEncounterStarted（血条换成伊姆杜的），站一个出招间隔再出第一招。
/// </summary>
public partial class AppearState : FinalState
{
    public float Remaining { get; private set; }
    public float Elapsed { get; private set; }
    public bool LineRequested { get; private set; }

    private ImdugudBoss I => (ImdugudBoss)B;

    public override string DisplayName => "登场";

    public override void Enter(StateMsg msg)
    {
        Play("idle");
        B.SetPresent(true);
        I.FrameCamera(true, I.Imdugud.CameraMoveSeconds);
        Remaining = I.Imdugud.AppearDelay;
        Elapsed = 0f;
        LineRequested = false;
        base.Enter(msg);
        Rise();
    }

    public override void Exit()
    {
        B.Modulate = Colors.White;
        if (B.Animator?.Sprite is { } sprite) sprite.Position = Vector2.Zero;
    }

    /// <summary>升上来、显出来：只动图（Sprite 往下偏、整个身体变透明），身体本身不动。</summary>
    private void Rise()
    {
        float t = Mathf.Clamp(Elapsed / Mathf.Max(I.Imdugud.AppearRise, 0.0001f), 0f, 1f);
        float e = 1f - (1f - t) * (1f - t);
        B.Modulate = new Color(1f, 1f, 1f, e);
        if (B.Animator?.Sprite is { } sprite) sprite.Position = new Vector2(0f, (1f - e) * I.Imdugud.AppearRiseDistance);
    }

    public override void PhysicsUpdate(double delta)
    {
        B.Stop();
        Elapsed += (float)delta;
        Rise();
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
