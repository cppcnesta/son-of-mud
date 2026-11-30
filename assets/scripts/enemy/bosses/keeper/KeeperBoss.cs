using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;
using SonOfMud.Enemy.Bosses.Keeper.States;

namespace SonOfMud.Enemy.Bosses.Keeper;

/// <summary>
/// 守坑人：蝎（boss.md）。状态一个一个类，见 states/：
/// Dormant → Approach（巡游）⇄ 横扫（SweepWindup → SweepStrike → SweepRecover）/ 蝎尾（TailAim → TailStrike → TailRecover 或 Staggered）；
/// 任何状态下血量归零 → Transform（1 秒闪白，结束时写 boss_keeper 并发 BossDefeated）→ Gone。
/// 两个技能用「有阻回」的 SkillCooldown：开战时横扫 5/5、蝎尾 0/20，只在开战后、变身前计时。
/// 子节点：Stats、HurtBox、HitBox（横扫）、TailHitBox（蝎尾竖带）、StaggerWindow、StateMachine。
/// 老人 NPC 由 Narrative 的 NpcTalk（VisibleWhen boss_keeper）负责，这里不引用。
/// </summary>
[GlobalClass]
public partial class KeeperBoss : BossBody
{
    public static readonly StringName SweepVulnerableSource = "sweep_recover";
    public static readonly StringName TailAimSource = "tail_aim";
    /// <summary>护脸（FaceGuarded）：反制僵直以外一直无敌。</summary>
    public static readonly StringName FaceGuardSource = "face_guard";

    /// <summary>竞技场范围（父节点坐标）。玩家进入这里才开战。</summary>
    [Export] public Rect2 Arena { get; set; } = new(0f, -1000f, 4000f, 2000f);

    public KeeperData Keeper => Data as KeeperData;
    public HitBox SweepHitBox => AttackHitBox;
    public HitBox TailHitBox { get; private set; }
    public StaggerWindow Stagger { get; private set; }
    /// <summary>额头的红宝石（场景里的 Gem 节点）：反制僵直时亮起、闪动。</summary>
    public Node2D Gem { get; private set; }
    /// <summary>宝石亮着（反制僵直中，脸可以挨打）。</summary>
    public bool GemLit { get; private set; }

    /// <summary>脸（受击框中心）的全局位置。</summary>
    public Vector2 FaceCenter
    {
        get
        {
            if (HurtBox != null)
                foreach (Node child in HurtBox.GetChildren())
                    if (child is CollisionShape2D shape) return shape.GlobalPosition;
            return GlobalPosition;
        }
    }

    public SkillCooldown Sweep { get; private set; }
    public SkillCooldown Tail { get; private set; }
    /// <summary>开战后、变身前：冷却在计时。</summary>
    public bool FightActive { get; private set; }

    /// <summary>瞄准中跟随玩家的 X（预警显示用）。</summary>
    public float AimX { get; set; }
    /// <summary>瞄准结束时锁定的玩家 X。</summary>
    public float LockedTailX { get; set; }
    public bool Aiming { get; set; }
    public bool TailLocked { get; set; }
    /// <summary>变身闪白剩余时间（&gt;0 表示正在闪白）。</summary>
    public float FlashRemaining { get; set; }
    public bool Transforming { get; set; }
    /// <summary>横扫命中（含被格挡）让蝎尾冷却真正减少的次数。</summary>
    public int TailReductions { get; set; }

    // ---------- 巡游 ----------

    /// <summary>巡游的三种挑法。</summary>
    public enum RoamKind { Approach, Retreat, Cross }

    /// <summary>距离下一招还要巡游多久（秒）；开战时为 0，收招 / 反制僵直结束后重新计满 AttackGap。</summary>
    public float AttackGapRemaining { get; set; }
    /// <summary>测试用：指定下一次巡游的挑法（用一次就清掉）。</summary>
    public RoamKind? ForceNextRoam { get; set; }
    /// <summary>巡游挑法的随机数（跟着 Seed 走，测试可以 SetRoamSeed 固定）。</summary>
    public RandomNumberGenerator RoamRng { get; } = new();
    /// <summary>每种挑法用过几次（测试和调试用）。</summary>
    public int[] RoamCounts { get; } = new int[3];
    /// <summary>从玩家身下走过去（换到玩家另一边）的次数。</summary>
    public int Crossings { get; set; }

    public void SetRoamSeed(ulong seed)
    {
        if (seed == 0) RoamRng.Randomize();
        else RoamRng.Seed = seed;
    }

    /// <summary>身体中心能走到的最左 / 最右（全局 X）：场地两边各扣半个身宽和 ArenaMargin。</summary>
    public float RoamMinX => ArenaOrigin.X + Arena.Position.X + BodySize.X * 0.5f + Keeper.ArenaMargin;
    public float RoamMaxX => ArenaOrigin.X + Arena.End.X - BodySize.X * 0.5f - Keeper.ArenaMargin;

    private Vector2 ArenaOrigin => GetParent() is Node2D parent ? parent.GlobalPosition : Vector2.Zero;

    /// <summary>不出招时的朝向：玩家水平距离在转身死区外就面朝玩家，死区内保持原朝向。</summary>
    public void FaceTargetOutsideDeadzone()
    {
        if (!HasTarget || Keeper.Anchored) return;
        float dx = DxToTarget;
        if (Mathf.Abs(dx) >= Keeper.TurnDeadzone) Facing = Mathf.Sign(dx);
    }

    /// <summary>出招前转向玩家；站桩（Anchored）时不转。</summary>
    public void TurnToTarget()
    {
        if (!Keeper.Anchored) FaceTarget();
    }

    /// <summary>收招 / 反制僵直结束：重新计满出招间隔。</summary>
    public void RestartAttackGap() => AttackGapRemaining = Keeper.AttackGap;

    protected override bool ResolvingDefeat => Transforming;

    public override void _Ready()
    {
        KeeperData data = Data as KeeperData ?? new KeeperData();
        Data = data;
        foreach (Node child in GetChildren())
        {
            if (child is HitBox box && child.Name == "TailHitBox") TailHitBox = box;
            if (child is StaggerWindow window) Stagger = window;
            if (child is Node2D gem && child.Name == "Gem") Gem = gem;
            if (child is Line2D reach && child.Name == "TailReach") TailReach = reach;
            if (child is Node2D root && child.Name == "TailRoot") TailRoot = root;
            if (child is Node2D crack && child.Name == "TailCrack") TailCrack = crack;
        }
        if (Stagger != null && data.Stagger != null) Stagger.Config = data.Stagger;
        Sweep = new SkillCooldown(data.SweepCooldown, true);
        Tail = new SkillCooldown(data.TailCooldown, false);
        base._Ready();
        if (TailHitBox != null) RegisterAttackHitBox(TailHitBox, flip: false);
        if (Stagger != null) Stagger.Stats ??= Stats;
        SetGemLit(false);
        HideTail();
        SetRoamSeed(Seed == 0 ? 0 : Seed + 104729);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (FightActive)
        {
            Sweep.Tick((float)delta);
            Tail.Tick((float)delta);
            if (AttackGapRemaining > 0f) AttackGapRemaining = Mathf.Max(0f, AttackGapRemaining - (float)delta);
        }
        base._PhysicsProcess(delta);
    }

    /// <summary>玩家站在竞技场里（全局坐标判断）。</summary>
    public bool InArena(Vector2 globalPoint)
    {
        return new Rect2(Arena.Position + ArenaOrigin, Arena.Size).HasPoint(globalPoint);
    }

    public Vector2 ArenaCenter
    {
        get
        {
            Vector2 origin = GetParent() is Node2D parent ? parent.GlobalPosition : Vector2.Zero;
            return Arena.GetCenter() + origin;
        }
    }

    /// <summary>开战：横扫 5/5、蝎尾 0/20，发 BossEncounterStarted。</summary>
    public void BeginFight()
    {
        Sweep = new SkillCooldown(Keeper.SweepCooldown, true);
        Tail = new SkillCooldown(Keeper.TailCooldown, false);
        FightActive = true;
        AttackGapRemaining = 0f; // 开战第一招不受出招间隔限制
        StartEncounter();
    }

    /// <summary>
    /// 宝石亮 / 灭：亮时脸可以挨打（取消护脸无敌）、Gem 节点显示、美术里的红宝石恢复红色；灭时相反。
    /// 没勾 FaceGuarded 时只管显示，不加无敌。
    /// </summary>
    public void SetGemLit(bool lit)
    {
        GemLit = lit;
        HurtBox?.SetInvulnerable(FaceGuardSource, !lit && Keeper.FaceGuarded);
        if (Gem != null) Gem.Visible = lit;
        if (Animator?.Sprite?.Material is ShaderMaterial material) material.SetShaderParameter("gem_lit", lit ? 1f : 0f);
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (TailCrack != null && TailCrack.Visible)
        {
            _crackLeft -= (float)delta;
            float total = Mathf.Max(0.01f, Keeper.TailCrackSeconds);
            TailCrack.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(_crackLeft / (total * 0.5f), 0f, 1f));
            if (_crackLeft <= 0f) TailCrack.Visible = false;
        }
        if (Gem == null || !GemLit) return;
        float pulse = 1f + 0.18f * Mathf.Sin((float)Time.GetTicksMsec() * 0.012f);
        Gem.Scale = new Vector2(pulse, pulse);
    }

    // ---------- 长尾巴（场景里的 TailRoot / TailReach / TailCrack） ----------
    // 蝎尾出招时把美术图里背上的尾巴藏掉（着色器 tail_hide），换成 TailReach 这条线：从 TailRoot 拱成一道弧伸到尾巴尖。
    // 线的粗细、颜色、尾刺（TailReach/Stinger）、裂痕（TailCrack 下的线）都在场景里改；这里只算点。

    public Line2D TailReach { get; private set; }
    public Node2D TailRoot { get; private set; }
    public Node2D TailCrack { get; private set; }
    /// <summary>尾巴尖现在的位置（本地坐标，地面 y = 0）。</summary>
    public Vector2 TailTip { get; private set; }
    public bool TailShown => TailReach is { Visible: true };
    private float _crackLeft;
    private const int TailSamples = 20;
    /// <summary>尾刺多边形从原点到尖的长度（和场景里 Stinger 的形状对应）。</summary>
    private const float StingerLength = 70f;

    private Vector2 TailRootLocal => TailRoot?.Position ?? new Vector2(-360f, -340f);

    /// <summary>尾巴收在背上时尖端的位置（伸出 / 缩回的起止点）。</summary>
    public Vector2 TailRestTip => TailRootLocal + new Vector2(60f, -120f);

    /// <summary>把全局 X 换成本地 X。</summary>
    public float ToLocalX(float globalX) => globalX - GlobalPosition.X;

    /// <summary>摆尾巴：尖端到 tip（本地坐标），中段拱起 TailArc。第一次摆时显示长尾巴并藏掉美术里的尾巴。</summary>
    public void PoseTail(Vector2 tip)
    {
        TailTip = tip;
        if (TailReach == null) return;
        if (!TailReach.Visible)
        {
            TailReach.Visible = true;
            SetArtTailHidden(true);
        }
        Vector2 root = TailRootLocal;
        float top = Mathf.Min(root.Y, tip.Y) - Keeper.TailArc;
        Vector2 c1 = new(root.X - 40f, top), c2 = new(tip.X, top);
        var points = new Vector2[TailSamples + 1];
        for (int i = 0; i <= TailSamples; i++)
        {
            float t = i / (float)TailSamples, u = 1f - t;
            points[i] = u * u * u * root + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * tip;
        }
        TailReach.Points = points;
        if (TailReach.GetNodeOrNull<Node2D>("Stinger") is { } stinger)
        {
            // 尾刺的尖（多边形最远点约在 +78）正好落在 tip 上，不扎进地面
            Vector2 dir = (points[TailSamples] - points[TailSamples - 2]).Normalized();
            stinger.Position = tip - dir * StingerLength;
            stinger.Rotation = dir.Angle();
        }
    }

    /// <summary>收起长尾巴，美术里的尾巴重新显示。</summary>
    public void HideTail()
    {
        if (TailReach != null) TailReach.Visible = false;
        SetArtTailHidden(false);
    }

    private void SetArtTailHidden(bool hidden)
    {
        if (Animator?.Sprite?.Material is ShaderMaterial material) material.SetShaderParameter("tail_hide", hidden ? 1f : 0f);
    }

    /// <summary>砸地：在全局 X 处留下裂痕、震屏。</summary>
    public void SlamGround(float globalX)
    {
        if (TailCrack != null)
        {
            TailCrack.GlobalPosition = new Vector2(globalX, GlobalPosition.Y);
            TailCrack.Visible = true;
            TailCrack.Modulate = Colors.White;
            _crackLeft = Keeper.TailCrackSeconds;
        }
        Events.Instance?.EmitSignal(Events.SignalName.CameraShakeRequested, Keeper.TailSlamShake, Keeper.TailSlamShakeSeconds);
    }

    /// <summary>变身第 ① 步：关掉所有判定和受击、清掉计时和易伤。</summary>
    public void ShutDownCombat()
    {
        FightActive = false;
        CloseAttacks();
        if (HurtBox != null)
        {
            HurtBox.Receiving = false;
            HurtBox.SetInvulnerable(TailAimSource, false);
        }
        Stagger?.End();
        SetGemLit(false);
        HideTail();
        Stats.SetIncomingMultiplier(SweepVulnerableSource, 1f);
        Aiming = false;
        TailLocked = false;
        Stop();
    }

    public override void CloseAttacks()
    {
        SweepHitBox?.Deactivate();
        TailHitBox?.Deactivate();
    }

    /// <summary>把蝎尾竖带放到锁定的 X 处，宽 TailWidth、高 TailHeight，竖直方向以竞技场中心为准。</summary>
    public void PlaceTailBand()
    {
        if (TailHitBox == null) return;
        TailHitBox.GlobalPosition = new Vector2(LockedTailX, ArenaCenter.Y);
        foreach (Node child in TailHitBox.GetChildren())
        {
            if (child is not CollisionShape2D shape) continue;
            shape.Position = Vector2.Zero;
            shape.Shape = new RectangleShape2D { Size = new Vector2(Keeper.TailWidth, Keeper.TailHeight) };
        }
    }

    /// <summary>受伤不打断守坑人的动作（Boss 没有受击硬直）。</summary>
    protected override void OnDamaged(Hit hit, int dealt) { }

    /// <summary>任何状态下血量归零 → 变身（优先级最高）。</summary>
    protected override void OnKilled(Hit hit)
    {
        if (Transforming || Finished) return;
        Machine.TransitionTo<TransformState>();
    }

    protected override void EnterDefeated() => Machine.TransitionTo<GoneState>();

    // ---------- 外观 ----------

    /// <summary>僵直变黄、横扫收招偏橙、横扫前摇偏黄。</summary>
    public override Color StateTint(Color baseColor)
    {
        if (State is StaggeredState) return new Color("ffd166");
        if (State is SweepRecoverState) return baseColor.Lerp(new Color(1f, 0.55f, 0.2f), 0.6f);
        if (State is SweepWindupState) return baseColor.Lerp(new Color(1f, 0.85f, 0.3f), 0.4f);
        return baseColor;
    }

    /// <summary>变身闪白：每 0.2 秒里有 0.1 秒是白的。</summary>
    protected override float StateFlashAmount => FlashRemaining > 0f && Mathf.PosMod(FlashRemaining, 0.2f) > 0.1f ? 1f : 0f;

    /// <summary>Boss 不被击退（没有受击硬直，设定不变）。</summary>
    protected override bool KnockbackImmune => true;

    // ---------- 技术占位外观（当前动作没有美术图时） ----------

    public override void _Draw()
    {
        if (!Visible || !DrawsPlaceholder) return;
        Vector2 size = BodySize;
        Color body = StateTint(Data?.Tint ?? new Color("5a4632"));
        if (FlashAmount > 0f) body = Colors.White;
        DrawRect(new Rect2(-size.X * 0.5f, -size.Y, size.X, size.Y), body);
        // 蝎尾（占位）
        DrawRect(new Rect2(-Facing * size.X * 0.5f - 8f, -size.Y - 40f, 16f, 60f), body.Darkened(0.3f));
        if (Aiming || TailLocked)
        {
            float x = (TailLocked ? LockedTailX : AimX) - GlobalPosition.X;
            float top = ArenaCenter.Y - GlobalPosition.Y - Keeper.TailHeight * 0.5f;
            DrawRect(new Rect2(x - Keeper.TailWidth * 0.5f, top, Keeper.TailWidth, Keeper.TailHeight),
                TailLocked ? new Color(1f, 0.2f, 0.2f, 0.45f) : new Color(1f, 0.3f, 0.3f, 0.18f));
        }
        if (SweepHitBox is { Active: true })
            foreach (Node child in SweepHitBox.GetChildren())
                if (child is CollisionShape2D shape && shape.Shape is RectangleShape2D rect)
                    DrawRect(new Rect2(shape.Position - rect.Size * 0.5f, rect.Size), new Color(1f, 0.3f, 0.2f, 0.35f));
    }
}
