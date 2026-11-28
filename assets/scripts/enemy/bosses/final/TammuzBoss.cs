using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;
using SonOfMud.Enemy.Bosses.Final.States;

namespace SonOfMud.Enemy.Bosses.Final;

/// <summary>
/// 最终 Boss 第一阶段：塔姆图（战斗策划表 6.2，动画命名清单「最终 Boss 第一阶段」）。状态见 states/：
/// Hidden（等主角走进竞技场）→ Rise（从心脏里升起，不受伤）→ Stand ⇄ 拥抱（EmbraceWindup → Embrace → EmbraceHold / EmbraceRecover）
/// / 挥开手（SwipeWindup → Swipe → SwipeRecover）；任何状态下血量归零 → Split（身体裂开 2 秒，无敌）→ Gone。
/// - 出招选择：主角在 SwipeRange 以内且挥开手好了 → 挥开手；在 EmbraceRange 以内且拥抱好了 → 拥抱；否则站着。
/// - 不移动；图本身画朝左（不镜像），主角跑到身后时转身。
/// - 裂开：split 第 5 格开始（SplitCollapseAt，闪光最亮的第 5～7 格）旧场景崩坏、伊姆杜跟着上场（<see cref="NextForm"/>.Activate）
///   （发 Events.StoryEventRaised(换背景, imdugud)，房间里的 BackgroundCollapse 接）；塔姆图播完第 7 格后淡出。
///   这时不写 boss_final、不发 BossDefeated：两个阶段是同一场战斗，打败伊姆杜才算赢。
/// </summary>
[GlobalClass]
public partial class TammuzBoss : FinalBossBody
{
    /// <summary>竞技场范围（父节点坐标）。主角走进来才登场。</summary>
    [Export] public Rect2 Arena { get; set; } = new(256f, 0f, 1472f, 1312f);
    /// <summary>第二阶段（房间里的伊姆杜）。</summary>
    [Export] public ImdugudBoss NextForm { get; set; }

    public TammuzData Tammuz => Data as TammuzData;
    /// <summary>已经换成伊姆杜（场景开始崩坏）。</summary>
    public bool Swapped { get; private set; }

    public override void _Ready()
    {
        Data = Data as TammuzData ?? new TammuzData();
        base._Ready();
    }

    private Vector2 ArenaOrigin => GetParent() is Node2D parent ? parent.GlobalPosition : Vector2.Zero;

    public bool InArena(Vector2 globalPoint) => new Rect2(Arena.Position + ArenaOrigin, Arena.Size).HasPoint(globalPoint);

    /// <summary>主角走进竞技场、没在播剧情（走进房间时的「塔顶」）→ 开战、升起。</summary>
    public override void TryAppear()
    {
        if (PauseService.IsPaused || !HasTarget || !InArena(Target.GlobalPosition)) return;
        BeginFight();
        Machine.TransitionTo<RiseState>();
    }

    public override bool TryStartAttack()
    {
        float distance = Mathf.Abs(DxToTarget);
        if (distance <= Tammuz.SwipeRange && Swipe.IsReady)
        {
            Machine.TransitionTo<SwipeWindupState>();
            return true;
        }
        if (distance <= Tammuz.EmbraceRange && Embrace.IsReady)
        {
            Machine.TransitionTo<EmbraceWindupState>();
            return true;
        }
        return false;
    }

    public override Vector2 HoldPoint => GlobalPosition + new Vector2(Facing * Tammuz.HoldForward, 0f);

    /// <summary>任何状态下血量归零 → 裂开（优先级最高）。</summary>
    protected override void OnKilled(Hit hit)
    {
        if (Resolving || Finished) return;
        Machine.TransitionTo<SplitState>();
    }

    /// <summary>split 第 5 格：旧场景崩坏，伊姆杜跟着上场。只做一次。</summary>
    public void SwapToNextForm()
    {
        if (Swapped) return;
        Swapped = true;
        Finished = true; // 塔姆图这一段结束了；之后写 boss_final 的是伊姆杜，不再理会
        Events.Instance?.EmitSignal(Events.SignalName.StoryEventRaised, Tammuz.BackgroundEvent, Tammuz.BackgroundId);
        NextForm?.Activate();
    }
}
