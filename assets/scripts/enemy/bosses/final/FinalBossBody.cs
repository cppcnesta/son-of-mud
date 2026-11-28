using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;
using SonOfMud.Enemy.Bosses.Final.States;

namespace SonOfMud.Enemy.Bosses.Final;

/// <summary>
/// 最终 Boss 两个阶段共用的部分（写法照守坑人 KeeperBoss：状态一个一个类，见 states/）：
/// - 两个阶段是同一场战斗：BossId 都是 final（变量 boss_final），塔姆图倒下时不发 BossDefeated，
///   伊姆杜开打时再发一次 BossEncounterStarted（血条换成伊姆杜的），打败伊姆杜才发 BossDefeated（入口门打开）。
/// - 招式：拥抱（前摇 → 合拢 → 抱住 / 抱空 → 后摇）、挥开手（前摇 → 挥 → 收手），都用「有阻回」的 SkillCooldown，
///   只在开战后计时；收招后站 AttackGap 秒才出下一招。具体挑哪一招由 <see cref="TryStartAttack"/>（各阶段自己写）决定。
/// - 抱住：主角实现 Combat.IGrabbable（不认识玩家类）。抱着时每 HoldTick 秒扣一次血，主角每按一下挣脱键剩余时间减 MashReduce，
///   到时或挣脱 → 放开（弹开 + 无敌），Boss 进后摇（不加倍）。
/// - Boss 不会被打断、不会被击退；没有接触伤害。
/// 子节点：Stats、HurtBox、HitBox（挥开手）、EmbraceHitBox（拥抱）、StateMachine。
/// </summary>
[GlobalClass]
public partial class FinalBossBody : BossBody
{
    public static readonly StringName WhiffSource = "embrace_whiff";
    public static readonly StringName RiseSource = "final_rise";

    public FinalBossData Final => Data as FinalBossData;
    public HitBox SwipeHitBox => AttackHitBox;
    public HitBox EmbraceHitBox { get; private set; }

    public SkillCooldown Embrace { get; protected set; }
    public SkillCooldown Swipe { get; protected set; }
    /// <summary>开战后、倒下前：冷却在计时。</summary>
    public bool FightActive { get; protected set; }
    /// <summary>距离下一招还要站多久（秒）。</summary>
    public float AttackGapRemaining { get; set; }
    /// <summary>正在结算倒下（塔姆图裂开 / 伊姆杜碎裂）：这时自己写 boss_final 不算外部写入。</summary>
    public bool Resolving { get; set; }
    /// <summary>状态自己的闪白剩余时间（&gt;0 时闪）。</summary>
    public float FlashRemaining { get; set; }
    /// <summary>闪白一直亮着（不一闪一闪）。</summary>
    public bool FlashSolid { get; set; }

    // ---------- 抱住 ----------

    /// <summary>正抱着的主角（没抱着时为 null）。</summary>
    public IGrabbable Grabbed { get; private set; }
    public int Grabs { get; private set; }
    public int Releases { get; private set; }
    /// <summary>测试和调试用：最近一次拥抱的结果（抱住 / 抱空）。</summary>
    public bool LastEmbraceCaught { get; set; }

    protected override bool ResolvingDefeat => Resolving;

    public override void _Ready()
    {
        Data ??= new FinalBossData();
        foreach (Node child in GetChildren())
            if (child is HitBox box && child.Name == "EmbraceHitBox") EmbraceHitBox = box;
        ResetCooldowns();
        base._Ready();
        if (EmbraceHitBox != null) RegisterAttackHitBox(EmbraceHitBox);
    }

    protected virtual void ResetCooldowns()
    {
        FinalBossData d = Final ?? new FinalBossData();
        Embrace = new SkillCooldown(d.EmbraceCooldown, true);
        Swipe = new SkillCooldown(d.SwipeCooldown, true);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (FightActive)
        {
            float dt = (float)delta;
            TickCooldowns(dt);
            if (AttackGapRemaining > 0f) AttackGapRemaining = Mathf.Max(0f, AttackGapRemaining - dt);
        }
        if (FlashRemaining > 0f) FlashRemaining = Mathf.Max(0f, FlashRemaining - (float)delta);
        base._PhysicsProcess(delta);
    }

    protected virtual void TickCooldowns(float dt)
    {
        Embrace.Tick(dt);
        Swipe.Tick(dt);
    }

    /// <summary>开战：冷却重置，发 BossEncounterStarted（血条出现 / 换成这一阶段的）。</summary>
    public void BeginFight()
    {
        ResetCooldowns();
        FightActive = true;
        AttackGapRemaining = 0f;
        StartEncounter();
    }

    /// <summary>收招以后重新计满出招间隔。</summary>
    public void RestartAttackGap() => AttackGapRemaining = Final.AttackGap;

    /// <summary>不出招时面朝玩家（死区外）。</summary>
    public void FaceTargetOutsideDeadzone()
    {
        if (!HasTarget) return;
        float dx = DxToTarget;
        if (Mathf.Abs(dx) >= Final.TurnDeadzone) Facing = Mathf.Sign(dx);
    }

    /// <summary>站着、出招间隔走完时挑一招（转到对应的前摇状态返回 true）。各阶段覆盖。</summary>
    public virtual bool TryStartAttack() => false;

    /// <summary>挥开手前摇开始时（伊姆杜在这里定挥哪半边）。</summary>
    public virtual void PrepareSwipe()
    {
        FaceTarget();
        LockedDirection = Facing;
    }

    /// <summary>抱住时主角被拉到哪里（全局，脚的位置）。</summary>
    public virtual Vector2 HoldPoint => GlobalPosition;

    /// <summary>抱空后摇开始 / 结束：塔姆图整个身体受伤 ×1.5，伊姆杜换成心脏 ×1.5。</summary>
    public virtual void SetWhiffWindow(bool open) =>
        Stats.SetIncomingMultiplier(WhiffSource, open ? Final.EmbraceWhiffMultiplier : 1f);

    /// <summary>当前状态变了：伊姆杜按状态开关手和心脏的受击框。</summary>
    public virtual void OnStateEntered() { }

    /// <summary>出现 / 隐藏：看得见、受击框收不收伤害。</summary>
    public virtual void SetPresent(bool on)
    {
        Visible = on;
        if (HurtBox != null) HurtBox.Receiving = on;
    }

    /// <summary>未登场时每帧问一次：条件满足就登场（转到登场状态）。各阶段覆盖。</summary>
    public virtual void TryAppear() { }

    /// <summary>进房间时 boss_final 已经是 true：直接退场。</summary>
    protected override void EnterDefeated() => Machine.TransitionTo<GoneState>();

    // ---------- 抱住 / 放开 ----------

    public bool TryGrab(Node target)
    {
        if (target is not IGrabbable grabbable || Grabbed != null) return false;
        if (!grabbable.TryGrab(this, HoldPoint)) return false;
        Grabbed = grabbable;
        Grabs++;
        return true;
    }

    /// <summary>主角还被自己抱着。</summary>
    public bool Holding => Grabbed != null && Grabbed is GodotObject o && IsInstanceValid(o) && Grabbed.IsGrabbed;

    public void ReleaseGrab()
    {
        if (Grabbed == null) return;
        if (Grabbed is GodotObject o && IsInstanceValid(o))
            Grabbed.Release(this, HoldPoint, Final.ReleaseKnockback, Final.ReleaseInvulnerable);
        Grabbed = null;
        Releases++;
    }

    /// <summary>关掉所有判定、放开主角、清掉易伤。</summary>
    public virtual void ShutDownCombat()
    {
        FightActive = false;
        CloseAttacks();
        ReleaseGrab();
        SetWhiffWindow(false);
        Stop();
    }

    public override void CloseAttacks()
    {
        SwipeHitBox?.Deactivate();
        EmbraceHitBox?.Deactivate();
    }

    /// <summary>这个动作有美术图。</summary>
    public bool HasArt(string action) => Animator != null && Animator.HasArt(action);

    /// <summary>受伤不打断（Boss 没有受击硬直）。</summary>
    protected override void OnDamaged(Hit hit, int dealt) { }

    protected override bool KnockbackImmune => true;

    // ---------- 外观 ----------

    /// <summary>拥抱前摇偏黄（预警）、挥开手前摇淡黄、抱空后摇偏橙。</summary>
    public override Color StateTint(Color baseColor)
    {
        if (State is EmbraceWindupState) return baseColor.Lerp(new Color(1f, 0.85f, 0.3f), 0.35f);
        if (State is SwipeWindupState) return baseColor.Lerp(new Color(1f, 0.9f, 0.5f), 0.25f);
        if (State is EmbraceRecoverState { Whiff: true }) return baseColor.Lerp(new Color(1f, 0.55f, 0.2f), 0.35f);
        return baseColor;
    }

    /// <summary>状态闪白：FlashSolid 时一直白，否则每 0.2 秒里白 0.1 秒（同守坑人变身）。</summary>
    protected override float StateFlashAmount =>
        FlashRemaining <= 0f ? 0f : FlashSolid ? 1f : Mathf.PosMod(FlashRemaining, 0.2f) > 0.1f ? 1f : 0f;

    // ---------- 技术占位外观（当前动作没有美术图时） ----------

    public override void _Draw()
    {
        if (!Visible || !DrawsPlaceholder) return;
        Vector2 size = BodySize;
        Color body = StateTint(Data?.Tint ?? new Color("3a4a7a"));
        if (FlashAmount > 0f) body = Colors.White;
        DrawRect(new Rect2(-size.X * 0.5f, -size.Y, size.X, size.Y), body);
        foreach (HitBox box in new[] { SwipeHitBox, EmbraceHitBox })
            if (box is { Active: true })
                foreach (Node child in box.GetChildren())
                    if (child is CollisionShape2D shape && shape.Shape is RectangleShape2D rect)
                        DrawRect(new Rect2(shape.Position - rect.Size * 0.5f, rect.Size), new Color(1f, 0.3f, 0.2f, 0.35f));
    }
}
