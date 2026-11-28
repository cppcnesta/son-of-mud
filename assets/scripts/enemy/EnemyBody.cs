using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;
using SonOfMud.Enemy.States;

namespace SonOfMud.Enemy;

/// <summary>
/// 敌人主体（普通敌人直接用它，Boss 从 BossBody 派生）。子节点：Stats、HurtBox、HitBox（攻击判定，被动型可以没有）、
/// StateMachine（状态见 states/）。只依赖 Core 和 Combat。
///
/// - 找玩家：_EnterTree 里先读 PlayerRegistry.Current，再订阅 Changed，_ExitTree 取消订阅。
///   房间比玩家晚加载也能拿到玩家；只当 Node2D 用，不认识玩家类。
/// - 每个物理帧：当前状态 PhysicsUpdate（设速度、切状态）→ 加上击退速度 MoveAndSlide → 速度还原成状态自己的值。
/// - 打击感（Hit.Feel）：被打中（受伤 / 打死）都闪白；没打死时被推开（击退是独立的速度分量，不属于任何状态，
///   逃跑、反击、受击硬直、不理会都照常发生），打死时清掉还没结束的击退。
/// - 受击：HurtBox 结算后，没死 → 按行为组合反应（逃跑 / 起身反击 / 受击硬直）；
///   死了 → 关掉判定、发 EnemyKilled 恰好一次，按掉落表（摆放点可以覆盖）发 ItemDropped，进入 Dead。
/// - 攻击结果：HitBox.HitLanded 转给当前状态（只用来分支，收招一律按状态自己的计时器）。
/// - 随机数分两路：反应（逃跑概率）和掉落，各自可以用固定种子（测试用 SetSeeds）。
/// 没有接触伤害（Q8）：身体只在敌人层，玩家身体不和它碰撞。
/// </summary>
[GlobalClass]
public partial class EnemyBody : CharacterBody2D
{
    public static readonly StringName Group = "enemies";

    [Export] public EnemyData Data { get; set; }
    /// <summary>初始朝向：1 朝右，-1 朝左。</summary>
    [Export] public float InitialFacing { get; set; } = -1f;
    /// <summary>随机种子；0 表示随机。</summary>
    [Export] public ulong Seed { get; set; }
    /// <summary>这个摆放点自己的掉落表；不填就用 Data.Drops（占卜之城的祈祷泥人 100% 掉泥瓶）。</summary>
    [Export] public DropTable DropsOverride { get; set; }

    public Stats Stats { get; private set; }
    public HurtBox HurtBox { get; private set; }
    public HitBox AttackHitBox { get; private set; }
    public StateMachine Machine { get; private set; }
    /// <summary>美术图（见 EnemyAnimator）；_Ready 里挂上。</summary>
    public EnemyAnimator Animator { get; private set; }
    /// <summary>本体自己画占位外观（色块、攻击红框、死亡红泥）：当前动作没有美术图时为 true；有图时本体什么都不画。</summary>
    public bool DrawsPlaceholder => Animator == null || !Animator.CurrentIsArt;
    public EnemyState State => Machine?.Current as EnemyState;

    /// <summary>当前玩家（来自 PlayerRegistry）；没有时为 null。</summary>
    public Node2D Target { get; private set; }
    /// <summary>进入场景树那一刻从 PlayerRegistry 读到的玩家（晚加载验收用）。</summary>
    public Node2D TargetAtEnterTree { get; private set; }
    public float Facing { get; set; } = -1f;
    /// <summary>冲锋型在前摇开始时锁定的方向。</summary>
    public float LockedDirection { get; set; } = -1f;
    /// <summary>出生点（巡逻的中心）。</summary>
    public Vector2 Home { get; private set; }
    public bool IsDead { get; private set; }
    /// <summary>发过的 EnemyKilled 次数（应当最多 1）。</summary>
    public int KilledEmits { get; private set; }
    /// <summary>最近一次受击反应："flee"（逃跑）/ "counter"（起身反击）/ "hurt"（受击硬直）/ "none"；还没被打过是空字符串。</summary>
    public string LastReaction { get; private set; } = "";
    public int Reactions { get; private set; }
    /// <summary>出过手的次数（被动型只有被打之后的反击才会加）。</summary>
    public int AttacksStarted { get; private set; }
    /// <summary>远程型扔出去的投掷物个数。</summary>
    public int ProjectilesThrown { get; private set; }
    /// <summary>最近一次扔出去的投掷物（可能已经释放，用前先 IsInstanceValid）。</summary>
    public Projectile LastProjectile { get; private set; }
    /// <summary>远程型每扔出一个投掷物就通知一次（测试和以后的表现用）。</summary>
    public event System.Action<Projectile> ProjectileThrown;
    /// <summary>当前生效的掉落表：摆放点覆盖优先。</summary>
    public DropTable Drops => DropsOverride ?? Data?.Drops;

    public RandomNumberGenerator ReactionRng { get; } = new();
    public RandomNumberGenerator DropRng { get; } = new();

    public bool HasTarget => Target != null && IsInstanceValid(Target) && Target.IsInsideTree();
    public float DxToTarget => HasTarget ? Target.GlobalPosition.X - GlobalPosition.X : 0f;
    public Vector2 BodySize => Data?.BodySize ?? new Vector2(48f, 64f);

    private int _attackSequence;
    private readonly System.Collections.Generic.List<(CollisionShape2D shape, Vector2 basePosition)> _attackShapes = new();
    private bool _subscribed;

    // ---------- 生命周期 ----------

    public override void _EnterTree()
    {
        // 先读当前玩家，再订阅变化：房间晚于玩家加载时也能直接拿到。
        Target = PlayerRegistry.Current;
        TargetAtEnterTree = Target;
        if (!_subscribed)
        {
            PlayerRegistry.Changed += OnPlayerChanged;
            _subscribed = true;
        }
    }

    public override void _ExitTree()
    {
        if (_subscribed) PlayerRegistry.Changed -= OnPlayerChanged;
        _subscribed = false;
    }

    private void OnPlayerChanged(Node2D player)
    {
        if (!IsInstanceValid(this)) return;
        Target = player;
    }

    public override void _Ready()
    {
        AddToGroup(Group);
        Data ??= new EnemyData();
        foreach (Node child in GetChildren())
        {
            switch (child)
            {
                case Stats s when Stats == null: Stats = s; break;
                case HurtBox h when HurtBox == null: HurtBox = h; break;
                case HitBox hb when AttackHitBox == null && child.Name == "HitBox": AttackHitBox = hb; break;
                case StateMachine m when Machine == null: Machine = m; break;
            }
        }
        if (Stats == null)
        {
            Stats = new Stats { Name = "Stats" };
            AddChild(Stats);
        }
        Stats.MaxHealth = Data.MaxHealth;
        Stats.Refill();

        CollisionLayer = Layers.EnemyBody;
        CollisionMask = Layers.World;
        Facing = InitialFacing >= 0f ? 1f : -1f;
        LockedDirection = Facing;
        Home = GlobalPosition;
        SetSeeds(Seed, Seed == 0 ? 0 : Seed + 7919);

        if (HurtBox != null) RegisterHurtBox(HurtBox);
        if (AttackHitBox != null) RegisterAttackHitBox(AttackHitBox);
        if (Machine != null) Machine.SetPhysicsProcess(false);
        Animator = EnemyAnimator.Attach(this);
    }

    /// <summary>登记一个受击框（同一个身体可以有几个，例如伊姆杜的手和心脏）：共用 Stats，受伤 / 打死都走同一套处理。</summary>
    protected void RegisterHurtBox(HurtBox box)
    {
        box.EntityRoot ??= this;
        box.Stats ??= Stats;
        box.CollisionLayer = Layers.EnemyHurt;
        box.CollisionMask = 0;
        box.Damaged += OnHurtDamaged;
        box.Killed += OnHurtKilled;
    }

    /// <summary>登记一个攻击判定框：设好碰撞层、把结算结果转给当前状态；flip 为 true 时记下形状的基准位置，出手时按朝向左右翻转。</summary>
    protected void RegisterAttackHitBox(HitBox box, bool flip = true)
    {
        box.CollisionLayer = Layers.EnemyHit;
        box.CollisionMask = Layers.PlayerHurt;
        if (flip)
            foreach (Node child in box.GetChildren())
                if (child is CollisionShape2D shape) _attackShapes.Add((shape, shape.Position));
        box.HitLanded += OnHitLanded;
    }

    /// <summary>重设两路随机数的种子；0 表示随机（测试用固定种子）。</summary>
    public void SetSeeds(ulong reactionSeed, ulong dropSeed)
    {
        if (reactionSeed == 0) ReactionRng.Randomize(); else ReactionRng.Seed = reactionSeed;
        if (dropSeed == 0) DropRng.Randomize(); else DropRng.Seed = dropSeed;
    }

    // ---------- 每帧 ----------

    public override void _PhysicsProcess(double delta)
    {
        State?.PhysicsUpdate(delta);
        float own = Velocity.X;
        if (KnockbackVelocity != 0f && LedgeAhead(Mathf.Sign(KnockbackVelocity))) KnockbackVelocity = 0f;
        Velocity = new Vector2(own + KnockbackVelocity, Velocity.Y);
        MoveAndSlide();
        if (KnockbackVelocity != 0f && IsOnWall() && GetWallNormal().X * KnockbackVelocity < 0f) KnockbackVelocity = 0f;
        // 状态下一帧看到的仍是自己算的速度：击退不会被状态覆盖，也不会累积
        Velocity = new Vector2(own, Velocity.Y);
        KnockbackVelocity = Mathf.MoveToward(KnockbackVelocity, 0f, _knockbackDecay * (float)delta);
    }

    public override void _Process(double delta)
    {
        if (_hitFlashLeft > 0f) _hitFlashLeft = Mathf.Max(0f, _hitFlashLeft - (float)delta);
        QueueRedraw();
    }

    // ---------- 打击感：闪白、击退 ----------

    /// <summary>击退速度（水平，像素 / 秒）：独立于状态，每帧加在状态的速度上，逐渐减到 0。</summary>
    public float KnockbackVelocity { get; private set; }
    /// <summary>被打中闪白还剩多少秒。</summary>
    public float HitFlashRemaining => _hitFlashLeft;
    /// <summary>不会被击退（守坑人）。</summary>
    protected virtual bool KnockbackImmune => false;

    private float _knockbackDecay;
    private float _hitFlashLeft;

    private void StartHitFlash(Hit hit)
    {
        if (hit?.Feel != null) _hitFlashLeft = Mathf.Max(_hitFlashLeft, hit.Feel.FlashSeconds);
    }

    /// <summary>沿「攻击来源 → 自己」的水平方向推开；新的一下替换旧的，不叠加。不改朝向。</summary>
    private void StartKnockback(Hit hit)
    {
        if (KnockbackImmune || hit?.Feel == null || hit.Feel.Knockback <= 0f) return;
        float dir = Mathf.Sign(GlobalPosition.X - hit.SourcePosition.X);
        if (dir == 0f) dir = -Facing;
        KnockbackVelocity = dir * hit.Feel.Knockback;
        _knockbackDecay = Mathf.Max(0f, hit.Feel.KnockbackDecay);
    }

    // ---------- 感知与移动（各状态共用） ----------

    /// <summary>看得见玩家：水平距离在 range（默认视野）以内，高度差不超过视野高度。</summary>
    public bool CanSeeTarget(float range = -1f)
    {
        if (!HasTarget) return false;
        float reach = range < 0f ? Data.VisionRange : range;
        Vector2 d = Target.GlobalPosition - GlobalPosition;
        return Mathf.Abs(d.X) <= reach && Mathf.Abs(d.Y) <= Data.VisionHeight;
    }

    public void FaceTarget()
    {
        float dx = DxToTarget;
        if (Mathf.Abs(dx) > 0.5f) Facing = Mathf.Sign(dx);
    }

    /// <summary>按方向走；前面是悬崖就停下（不会自己走下平台）。</summary>
    public void Walk(float direction, float speed)
    {
        if (direction == 0f)
        {
            Stop();
            return;
        }
        Facing = Mathf.Sign(direction);
        float vx = LedgeAhead(Facing) ? 0f : Facing * speed;
        Velocity = new Vector2(vx, Velocity.Y);
    }

    /// <summary>
    /// 只移动、不改朝向（守坑人往后退时钳子仍朝玩家）：按 direction 走，悬崖按移动方向检测。
    /// 前面是悬崖就停下并返回 false；direction 为 0 时停下。
    /// </summary>
    public bool Move(float direction, float speed)
    {
        if (direction == 0f)
        {
            Stop();
            return false;
        }
        float dir = Mathf.Sign(direction);
        if (LedgeAhead(dir))
        {
            Stop();
            return false;
        }
        Velocity = new Vector2(dir * speed, Velocity.Y);
        return true;
    }

    public void Stop() => Velocity = new Vector2(0f, Velocity.Y);

    public void ApplyGravity(float delta)
    {
        float g = Data?.Gravity ?? 1600f;
        float vy = IsOnFloor() ? g * delta : Mathf.Min(Velocity.Y + g * delta, 1200f);
        Velocity = new Vector2(Velocity.X, vy);
    }

    /// <summary>朝 direction 再走一小步就会踩空（只在站在地面上时判断）。</summary>
    public bool LedgeAhead(float direction)
    {
        if (!IsOnFloor() || !IsInsideTree()) return false;
        float x = GlobalPosition.X + direction * (BodySize.X * 0.5f + 6f);
        var query = PhysicsRayQueryParameters2D.Create(new Vector2(x, GlobalPosition.Y - 4f), new Vector2(x, GlobalPosition.Y + 40f), Layers.World);
        return GetWorld2D().DirectSpaceState.IntersectRay(query).Count == 0;
    }

    // ---------- 攻击 ----------

    public string NextAttackId(string kind) => $"enemy_{GetInstanceId()}_{kind}_{++_attackSequence}";

    /// <summary>
    /// 远程型出手：从出手点朝玩家（瞄准扔出那一刻玩家的位置）抛出一个敌方投掷物，挂在自己的父节点（房间）下。
    /// 只朝前摇时锁定的方向扔：玩家跑到身后时，扔向前方同样远的地方。没有玩家时扔向前方 AttackRange 处。
    /// </summary>
    public Projectile Throw()
    {
        AttacksStarted++;
        Vector2 from = GlobalPosition + new Vector2(Mathf.Abs(Data.ThrowOrigin.X) * Facing, Data.ThrowOrigin.Y);
        Vector2 to = HasTarget ? Target.GlobalPosition : from + new Vector2(Facing * Data.AttackRange, -Data.ThrowOrigin.Y);
        if ((to.X - from.X) * Facing < 0f) to = new Vector2(from.X + Facing * Mathf.Abs(to.X - from.X), to.Y);
        float gravity = Data.ThrowSpec?.Gravity ?? 1200f;
        Vector2 velocity = Projectile.ArcVelocity(from, to, gravity, Data.ThrowSpeed);
        Hit hit = Hit.From(Data.AttackSpec, NextAttackId("throw"), from, 1f, this);
        Node parent = GetParent() ?? this;
        Projectile projectile = Projectile.Launch(parent, from, velocity, hit, ProjectileTeam.Enemy, Data.ThrowSpec);
        ProjectilesThrown++;
        LastProjectile = projectile;
        ProjectileThrown?.Invoke(projectile);
        return projectile;
    }

    /// <summary>按当前朝向摆好判定形状，用 spec 打开判定（同一帧立即查询一次）。</summary>
    public void OpenAttack(HitBox box, HitSpec spec, string kind)
    {
        if (box == null || spec == null) return;
        AttacksStarted++;
        AlignAttackShapes(box);
        box.Activate(Hit.From(spec, NextAttackId(kind), GlobalPosition, 1f, this));
    }

    /// <summary>box 的判定形状按朝向左右翻转（基准位置写在场景里，按朝右摆）。</summary>
    public void AlignAttackShapes(HitBox box)
    {
        foreach (var (shape, basePosition) in _attackShapes)
            if (IsInstanceValid(shape) && shape.GetParent() == box) shape.Position = new Vector2(Mathf.Abs(basePosition.X) * Facing, basePosition.Y);
    }

    /// <summary>关掉所有攻击判定。</summary>
    public virtual void CloseAttacks() => AttackHitBox?.Deactivate();

    private void OnHitLanded(HurtBox target, Hit hit, int outcome) => OnAttackResolved(target, hit, (HitOutcome)outcome);

    /// <summary>自己的攻击结算了（没打中不会有回调）。默认转给当前状态。</summary>
    protected virtual void OnAttackResolved(HurtBox target, Hit hit, HitOutcome outcome) => State?.OnHitLanded(target, hit, outcome);

    // ---------- 受击 ----------

    private void OnHurtDamaged(Hit hit, int dealt)
    {
        if (IsDead || Stats.IsDepleted) return; // 打死的情况由 Killed 处理
        SoundBank.Play(Data?.HitSound); // G5 没被打断但掉了血也响
        StartHitFlash(hit);
        StartKnockback(hit); // 在反应之前；反应规则（React / Boss 覆盖）不变
        OnDamaged(hit, dealt);
    }

    private void OnHurtKilled(Hit hit)
    {
        // 致死的一下只响一个：死亡声，还没有文件时用受击声
        SoundBank.PlayFirst(Data?.DeathSound, Data?.HitSound);
        StartHitFlash(hit);
        KnockbackVelocity = 0f; // 死了就不再滑
        OnKilled(hit);
    }

    /// <summary>正在出招（前摇 / 判定 / 后摇）。</summary>
    public bool IsActing => State is AttackWindupState or AttackActiveState or AttackRecoverState;

    /// <summary>没被打断的受击次数（G5：出招中被不能打断的攻击打中，只扣血、闪白、击退）。</summary>
    public int UninterruptedHits { get; private set; }

    /// <summary>
    /// 受到没打死自己的攻击。普通敌人按行为组合反应；Boss 覆盖。
    /// G5：正在出招时被不能打断出招的攻击（水）打中，不进受击反应，招照常出完（闪白、击退在这之前已经做了）。
    /// </summary>
    protected virtual void OnDamaged(Hit hit, int dealt)
    {
        if (!hit.InterruptsActions && IsActing)
        {
            UninterruptedHits++;
            return;
        }
        React();
    }

    /// <summary>
    /// 受击反应（被打中没死时，每次都重新决定）：先按 FleeChance 逃跑（掷一次反应随机数；为 0 时不掷）。
    /// 没逃跑时：被动型（祈祷泥人）配了攻击就起身反击——前摇、挥击、收招各一次，之后回去跪着，不会追；没配攻击就不理会。
    /// 攻击型进受击硬直（打断前摇和出手）。
    /// </summary>
    public void React()
    {
        Reactions++;
        bool flee = Data.FleeChance > 0f && ReactionRng.Randf() < Data.FleeChance;
        if (flee)
        {
            LastReaction = "flee";
            Machine.TransitionTo<FleeState>();
        }
        else if (Data.Behaviour == EnemyBehaviour.Passive)
        {
            if (Data.AttackSpec != null && AttackHitBox != null)
            {
                LastReaction = "counter";
                Machine.TransitionTo<AttackWindupState>();
            }
            else
            {
                LastReaction = "none";
            }
        }
        else
        {
            LastReaction = "hurt";
            Machine.TransitionTo<HurtState>();
        }
    }

    /// <summary>血量归零。普通敌人死亡；Boss 覆盖（守坑人变身）。</summary>
    protected virtual void OnKilled(Hit hit)
    {
        if (IsDead) return;
        IsDead = true;
        CloseAttacks();
        if (HurtBox != null) HurtBox.Receiving = false;
        CollisionLayer = 0;
        KilledEmits++;
        Events.Instance?.EmitSignal(Events.SignalName.EnemyKilled, Data.Kind, GlobalPosition);
        DropTable drops = Drops;
        if (drops != null && drops.Roll(DropRng))
            Events.Instance?.EmitSignal(Events.SignalName.ItemDropped, drops.ItemId, GlobalPosition);
        Machine.TransitionTo<DeadState>();
    }

    /// <summary>行为结束后回到自由状态：看得见玩家的攻击型去追，否则待机（被动型回去跪着）。</summary>
    public void ToFreeState()
    {
        if (Data.Behaviour != EnemyBehaviour.Passive && CanSeeTarget()) Machine.TransitionTo<ChaseState>();
        else Machine.TransitionTo<IdleState>();
    }

    // ---------- 外观 ----------

    /// <summary>美术图按哪个朝向翻转（默认就是 Facing；固定在背景里的伊姆杜永远不翻）。</summary>
    public virtual float ArtFacing => Facing;

    /// <summary>状态颜色：逃跑变浅、攻击前摇偏黄。色块用 Data.Tint 作底色，美术图用白色作底色（染在 Sprite 的 Modulate 上）。</summary>
    public virtual Color StateTint(Color baseColor)
    {
        if (State is FleeState) baseColor = baseColor.Lightened(0.3f);
        if (State is AttackWindupState) baseColor = baseColor.Lerp(new Color(1f, 0.85f, 0.3f), 0.5f);
        return baseColor;
    }

    /// <summary>闪白的程度（0~1）：被打中的闪白和状态自己的闪白（守坑人变身）取较大的。</summary>
    public float FlashAmount => Mathf.Max(_hitFlashLeft > 0f ? 1f : 0f, StateFlashAmount);

    /// <summary>状态自己的闪白；普通敌人没有，守坑人变身时闪。</summary>
    protected virtual float StateFlashAmount => 0f;

    // ---------- 技术占位外观（当前动作没有美术图时） ----------

    public override void _Draw()
    {
        if (!DrawsPlaceholder) return;
        Vector2 size = BodySize;
        if (IsDead)
        {
            // 死亡时流出红色的泥土（占位）
            DrawRect(new Rect2(-size.X * 0.8f, -6f, size.X * 1.6f, 6f), new Color(0.6f, 0.1f, 0.08f));
            return;
        }
        Color tint = StateTint(Data?.Tint ?? new Color("8a6a4a"));
        if (FlashAmount > 0f) tint = Colors.White;
        // 被动型待着时是跪坐祈祷的姿势（矮一截、双手合在胸前）；逃跑和反击时站起来。
        bool kneeling = Data?.Behaviour == EnemyBehaviour.Passive && State is IdleState;
        float height = kneeling ? size.Y * 0.7f : size.Y;
        DrawRect(new Rect2(-size.X * 0.5f, -height, size.X, height), tint);
        DrawRect(new Rect2(Facing > 0 ? size.X * 0.2f : -size.X * 0.4f, -height * 0.85f, size.X * 0.2f, 6f), Colors.Black);
        if (kneeling) DrawRect(new Rect2(Facing * size.X * 0.25f - 6f, -height * 0.6f, 12f, 14f), tint.Darkened(0.25f));
        if (State is AttackWindupState && Data?.Behaviour == EnemyBehaviour.Passive)
        {
            // 反击前摇：泥手高高举起（占位）
            DrawRect(new Rect2(Facing * size.X * 0.5f - 5f, -size.Y - 24f, 10f, 30f), tint.Darkened(0.2f));
        }
        if (State is AttackWindupState && Data?.Behaviour == EnemyBehaviour.Ranged)
        {
            // 投掷前摇：手里举着一块泥肝（占位）
            Color liver = Data.ThrowSpec?.Tint ?? new Color(0.55f, 0.2f, 0.16f);
            DrawCircle(new Vector2(-Facing * size.X * 0.3f, -size.Y - 14f), Data.ThrowSpec?.Radius ?? 10f, liver);
        }
        if (AttackHitBox is { Active: true })
            foreach (var (shape, _) in _attackShapes)
                if (shape.GetParent() == AttackHitBox && shape.Shape is RectangleShape2D rect)
                    DrawRect(new Rect2(shape.Position - rect.Size * 0.5f, rect.Size), new Color(1f, 0.3f, 0.2f, 0.35f));
    }
}
