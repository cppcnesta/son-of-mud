using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;
using SonOfMud.Enemy.Bosses.Dragon.States;

namespace SonOfMud.Enemy.Bosses.Dragon;

/// <summary>
/// 龙蛇泥人（屏幕名「母神之兽」，地图二 S2_04 的小 Boss，战斗策划表 6.1）。状态一个一个类，见 states/：
/// Dormant（趴着等）→ 主角进竞技场开战（发 BossEncounterStarted，接字幕「龙蛇·战斗」）→ Approach（走位）⇄
/// 横扫（SweepWindup → SweepStrike → SweepRecover，收招受伤 ×2）/ 啃咬（BiteWindup → BiteStrike → BiteGap … → BiteRecover，
/// 最后一口被挡住 → Staggered 眩晕 2 秒、受伤 ×1.5）。
/// 血量一半以下进二阶段：前摇 ×0.8，啃咬 3 口变 4 口。
/// 任何状态下血量归零 → Defeat（闪白，结束时写 boss_dragon、发 BossDefeated、接剧情「龙蛇·倒下」）→ Gone（隐藏）。
/// 以后再进房间（boss_dragon 已是 true）直接 Gone：通往 S2_06 的门、塔姆图雕像都只看 boss_dragon。
/// 子节点：Sprite（编辑器里显示趴着的图）、Stats、HurtBox、HitBox（横扫）、BiteHitBox（啃咬）、StaggerWindow、StateMachine。
/// </summary>
[GlobalClass]
public partial class DragonBoss : BossBody
{
    public static readonly StringName SweepVulnerableSource = "dragon_sweep_recover";

    /// <summary>竞技场范围（父节点坐标）。主角进入这里才开战。</summary>
    [Export] public Rect2 Arena { get; set; } = new(0f, -1000f, 4000f, 2000f);

    public DragonData Dragon => Data as DragonData;
    public HitBox SweepHitBox => AttackHitBox;
    public HitBox BiteHitBox { get; private set; }
    public StaggerWindow Stagger { get; private set; }

    public SkillCooldown Sweep { get; private set; }
    public SkillCooldown Bite { get; private set; }
    /// <summary>开战后、倒下前：冷却在计时。</summary>
    public bool FightActive { get; private set; }
    /// <summary>正在结算倒下（闪白中）。</summary>
    public bool Resolving { get; set; }
    /// <summary>闪白剩余时间（&gt;0 表示正在闪白）。</summary>
    public float FlashRemaining { get; set; }
    /// <summary>距离下一招还要走位多久（秒）。</summary>
    public float AttackGapRemaining { get; set; }

    /// <summary>这一套啃咬一共几口（开始咬时按阶段定下）、正在咬第几口（从 1 开始）。</summary>
    public int BiteCount { get; set; }
    public int BiteIndex { get; set; }
    /// <summary>收口结束、接着咬下一口（缩头状态据此区分「新一套的第 1 口」和「下一口」）。</summary>
    public bool BiteContinues { get; set; }
    /// <summary>横扫打中（含被挡住）让啃咬冷却真正减少的次数。</summary>
    public int BiteReductions { get; set; }
    /// <summary>被弹反（最后一口被挡住）的次数。</summary>
    public int Counters { get; set; }
    /// <summary>每种招用过几次（测试和调试用）。</summary>
    public int Sweeps { get; set; }
    public int BiteSets { get; set; }

    /// <summary>当前阶段的前摇倍率：二阶段 ×0.8。</summary>
    public float WindupScale => Phase >= 2 ? Dragon.Phase2WindupScale : 1f;
    /// <summary>当前阶段一套咬几口。</summary>
    public int BitesThisPhase => Mathf.Max(1, Phase >= 2 ? Dragon.Phase2Bites : Dragon.Bites);

    protected override bool ResolvingDefeat => Resolving;

    public override void _Ready()
    {
        DragonData data = Data as DragonData ?? new DragonData();
        Data = data;
        foreach (Node child in GetChildren())
        {
            if (child is HitBox box && child.Name == "BiteHitBox") BiteHitBox = box;
            if (child is StaggerWindow window) Stagger = window;
        }
        if (Stagger != null && data.Stagger != null) Stagger.Config = data.Stagger;
        Sweep = new SkillCooldown(data.SweepCooldown, true);
        Bite = new SkillCooldown(data.BiteCooldown, false);
        base._Ready();
        if (BiteHitBox != null) RegisterAttackHitBox(BiteHitBox);
        if (Stagger != null) Stagger.Stats ??= Stats;
        Stats.HealthChanged += OnHealth;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (FightActive)
        {
            Sweep.Tick((float)delta);
            Bite.Tick((float)delta);
            if (AttackGapRemaining > 0f) AttackGapRemaining = Mathf.Max(0f, AttackGapRemaining - (float)delta);
        }
        base._PhysicsProcess(delta);
    }

    // ---------- 场地 ----------

    private Vector2 ArenaOrigin => GetParent() is Node2D parent ? parent.GlobalPosition : Vector2.Zero;

    /// <summary>主角站在竞技场里（全局坐标判断）。</summary>
    public bool InArena(Vector2 globalPoint) => new Rect2(Arena.Position + ArenaOrigin, Arena.Size).HasPoint(globalPoint);

    /// <summary>身体中心能走到的最左 / 最右（全局 X）。</summary>
    public float MinX => ArenaOrigin.X + Arena.Position.X + BodySize.X * 0.5f + Dragon.ArenaMargin;
    public float MaxX => ArenaOrigin.X + Arena.End.X - BodySize.X * 0.5f - Dragon.ArenaMargin;

    /// <summary>主角离头尖多远（水平，头朝主角时；钻到身子底下时是负数）。</summary>
    public float HeadDistance => Mathf.Abs(DxToTarget) - Dragon.HeadReach;

    /// <summary>不出招时的朝向：主角水平距离在转身死区外就面朝主角。</summary>
    public void FaceTargetOutsideDeadzone()
    {
        if (!HasTarget) return;
        float dx = DxToTarget;
        if (Mathf.Abs(dx) >= Dragon.TurnDeadzone) Facing = Mathf.Sign(dx);
    }

    /// <summary>收招 / 眩晕结束：重新计满出招间隔。</summary>
    public void RestartAttackGap() => AttackGapRemaining = Dragon.AttackGap;

    // ---------- 开战 / 阶段 ----------

    /// <summary>开战：横扫就绪、啃咬从 0 开始充，发 BossEncounterStarted，接字幕「龙蛇·战斗」。</summary>
    public void BeginFight()
    {
        Sweep = new SkillCooldown(Dragon.SweepCooldown, true);
        Bite = new SkillCooldown(Dragon.BiteCooldown, false);
        FightActive = true;
        AttackGapRemaining = 0f;
        StartEncounter();
        RequestStory(Dragon.FightLabel);
    }

    private void OnHealth(int oldHealth, int newHealth)
    {
        if (!FightActive || newHealth <= 0 || Stats.MaxHealth <= 0 || Phase >= 2) return;
        if ((float)newHealth / Stats.MaxHealth <= Dragon.Phase2At) ChangePhase(2);
    }

    public void RequestStory(string label)
    {
        if (string.IsNullOrEmpty(label) || Dragon == null) return;
        Events.Instance?.EmitSignal(Events.SignalName.StoryRequested, Dragon.StoryScript, label);
    }

    // ---------- 倒下 ----------

    /// <summary>倒下第 ① 步：关掉所有判定和受击、清掉计时和易伤。</summary>
    public void ShutDownCombat()
    {
        FightActive = false;
        CloseAttacks();
        if (HurtBox != null) HurtBox.Receiving = false;
        Stagger?.End();
        Stats.SetIncomingMultiplier(SweepVulnerableSource, 1f);
        Stop();
    }

    public override void CloseAttacks()
    {
        SweepHitBox?.Deactivate();
        BiteHitBox?.Deactivate();
    }

    /// <summary>受伤不打断龙蛇的动作（Boss 没有受击硬直）。</summary>
    protected override void OnDamaged(Hit hit, int dealt) { }

    /// <summary>任何状态下血量归零 → 倒下（优先级最高）。</summary>
    protected override void OnKilled(Hit hit)
    {
        if (Resolving || Finished) return;
        Machine.TransitionTo<DefeatState>();
    }

    protected override void EnterDefeated() => Machine.TransitionTo<GoneState>();

    /// <summary>Boss 不被击退。</summary>
    protected override bool KnockbackImmune => true;

    // ---------- 外观 ----------

    /// <summary>眩晕变黄、横扫收招偏橙、横扫前摇 / 缩头偏黄（预警）。</summary>
    public override Color StateTint(Color baseColor)
    {
        if (State is StaggeredState) return new Color("ffd166");
        if (State is SweepRecoverState) return baseColor.Lerp(new Color(1f, 0.55f, 0.2f), 0.6f);
        if (State is SweepWindupState) return baseColor.Lerp(new Color(1f, 0.85f, 0.3f), 0.4f);
        if (State is BiteWindupState) return baseColor.Lerp(new Color(1f, 0.85f, 0.3f), 0.25f);
        return baseColor;
    }

    /// <summary>倒下闪白：每 0.2 秒里有 0.1 秒是白的。</summary>
    protected override float StateFlashAmount => FlashRemaining > 0f && Mathf.PosMod(FlashRemaining, 0.2f) > 0.1f ? 1f : 0f;

    /// <summary>美术图缺失时的占位外观（仓库里有全套图，正常不会画）。</summary>
    public override void _Draw()
    {
        if (!Visible || !DrawsPlaceholder) return;
        Vector2 size = BodySize;
        Color body = StateTint(Data?.Tint ?? new Color("7a3a30"));
        if (FlashAmount > 0f) body = Colors.White;
        DrawRect(new Rect2(-size.X * 0.5f, -size.Y * 0.6f, size.X, size.Y * 0.6f), body);
        DrawRect(new Rect2(Facing * size.X * 0.5f - 40f, -size.Y, 80f, 90f), body.Darkened(0.2f));
        foreach (HitBox box in new[] { SweepHitBox, BiteHitBox })
            if (box is { Active: true })
                foreach (Node child in box.GetChildren())
                    if (child is CollisionShape2D shape && shape.Shape is RectangleShape2D rect)
                        DrawRect(new Rect2(shape.Position - rect.Size * 0.5f, rect.Size), new Color(1f, 0.3f, 0.2f, 0.35f));
    }
}
