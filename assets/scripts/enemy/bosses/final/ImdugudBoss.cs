using System.Collections.Generic;
using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;
using SonOfMud.Enemy.Bosses.Final.States;

namespace SonOfMud.Enemy.Bosses.Final;

/// <summary>
/// 最终 Boss 第二阶段：伊姆杜（战斗策划表 6.2，动画命名清单「最终 Boss 第二阶段」）。铺满画面、固定不动的巨人，图永远不翻转。
/// Hidden（等塔姆图裂开时叫 <see cref="Activate"/>）→ Appear（和场景崩坏一起升上来、显出来，镜头移到固定取景，然后弹对话框「我的儿子。」，
/// 之后发 BossEncounterStarted，血条换成伊姆杜的）→ Stand ⇄ 拥抱 / 挥开手 / 召唤（Summon）；血量归零 → Defeat（召唤物消失、闪白）→ Gone。
/// - 出招选择：召唤冷却好了、场上召唤物少于 SummonMax → 召唤；否则拥抱和挥开手轮流（没好的跳过）。
/// - 受击部位：手（HurtBox）和心脏（HeartHurtBox）两个受击框按状态开关：站着、挥开手 → 手 ×1；抱空后摇、召唤前摇 → 心脏 ×HeartMultiplier；
///   拥抱前摇 / 合拢 / 抱着、登场、倒下 → 都打不到。
/// - 拥抱判定覆盖整个地面（EmbraceHitBox），抱住时主角被拉到心脏前；挥开手打主角所在的那半边地面（前摇开始时定）。
/// - 血量第一次降到 HalfLine / LowLine 时各播一句字幕（不暂停）。
/// - 打败后写 boss_final、发 BossDefeated（入口门打开），镜头恢复跟随，接剧情「最终Boss」（改名、真相、结局）；
///   万一这段剧情没播完就离开了，下次进房间补播。
/// </summary>
[GlobalClass]
public partial class ImdugudBoss : FinalBossBody
{
    public static readonly StringName HeartSource = "imdugud_heart";

    /// <summary>
    /// 伊姆杜阶段镜头固定框住的范围（父节点坐标）。和新背景图一样大（1920×1080 缩到 0.9），
    /// 图里地面的上沿（第 814 行）正好对着主角脚下（y 1280），所以取景超出房间底边。
    /// </summary>
    [Export] public Rect2 CameraFrame { get; set; } = new(0f, 547f, 1728f, 972f);
    /// <summary>召唤物出现的位置（父节点坐标，脚的位置），按 SummonScenes 的顺序各用一个。</summary>
    [Export] public Godot.Collections.Array<Vector2> SummonPoints { get; set; } = new();

    public ImdugudData Imdugud => Data as ImdugudData;
    public HurtBox HandsHurtBox => HurtBox;
    public HurtBox HeartHurtBox { get; private set; }
    public SkillCooldown Summon { get; private set; }
    /// <summary>塔姆图已经叫过它登场。</summary>
    public bool Activated { get; private set; }
    public bool HandsOpen { get; private set; }
    public bool HeartOpen { get; private set; }
    /// <summary>下一次（召唤之外）出拥抱还是挥开手。</summary>
    public bool NextIsEmbrace { get; private set; } = true;
    public bool HalfLineSaid { get; private set; }
    public bool LowLineSaid { get; private set; }

    private readonly List<EnemyBody> _minions = new();
    public IReadOnlyList<EnemyBody> Minions => _minions;
    public int MinionsSpawned { get; private set; }

    /// <summary>图固定在背景里，永远不翻转（朝向只用来决定挥开手打哪半边）。</summary>
    public override float ArtFacing => -1f;

    public override void _Ready()
    {
        Data = Data as ImdugudData ?? new ImdugudData();
        foreach (Node child in GetChildren())
            if (child is HurtBox box && child.Name == "HeartHurtBox") HeartHurtBox = box;
        base._Ready();
        if (HeartHurtBox != null) RegisterHurtBox(HeartHurtBox);
        Stats.HealthChanged += OnHealth;
        SetParts(false, false);
    }

    protected override void ResetCooldowns()
    {
        base.ResetCooldowns();
        ImdugudData d = Imdugud ?? new ImdugudData();
        Summon = new SkillCooldown(d.SummonCooldown, false);
        if (d.SummonInitialCharge > 0f) Summon.Reduce(d.SummonInitialCharge);
    }

    protected override void TickCooldowns(float dt)
    {
        base.TickCooldowns(dt);
        Summon.Tick(dt);
    }

    /// <summary>塔姆图裂开、闪白最亮时调用：下一帧开始登场。</summary>
    public void Activate()
    {
        if (Finished) return;
        Activated = true;
    }

    public override void TryAppear()
    {
        if (Activated) Machine.TransitionTo<AppearState>();
    }

    public override bool TryStartAttack()
    {
        if (Summon.IsReady && AliveMinions < Imdugud.SummonMax && Imdugud.SummonScenes.Count > 0)
        {
            Machine.TransitionTo<SummonState>();
            return true;
        }
        bool embrace = NextIsEmbrace ? Embrace.IsReady : !Swipe.IsReady && Embrace.IsReady;
        if (embrace)
        {
            NextIsEmbrace = false;
            Machine.TransitionTo<EmbraceWindupState>();
            return true;
        }
        if (Swipe.IsReady)
        {
            NextIsEmbrace = true;
            Machine.TransitionTo<SwipeWindupState>();
            return true;
        }
        return false;
    }

    /// <summary>挥主角所在的那半边（主角正好在中间时挥左边）。</summary>
    public override void PrepareSwipe()
    {
        float dx = DxToTarget;
        Facing = Mathf.Abs(dx) > 0.5f ? Mathf.Sign(dx) : -1f;
        LockedDirection = Facing;
    }

    /// <summary>抱住时主角被拉到心脏前（自己脚下的正中间）。</summary>
    public override Vector2 HoldPoint => GlobalPosition;

    /// <summary>伊姆杜的抱空窗口在心脏上（由 OnStateEntered 开关），不用整个身体的倍率。</summary>
    public override void SetWhiffWindow(bool open) { }

    // ---------- 受击部位 ----------

    public override void OnStateEntered()
    {
        switch (State)
        {
            case StandState or SwipeWindupState or SwipeState or SwipeRecoverState:
                SetParts(true, false);
                break;
            case EmbraceRecoverState recover:
                SetParts(!recover.Whiff, recover.Whiff);
                break;
            case SummonState:
                SetParts(false, true);
                break;
            default:
                SetParts(false, false);
                break;
        }
    }

    /// <summary>开关手和心脏的受击框；心脏露出时受伤 ×HeartMultiplier。</summary>
    public void SetParts(bool hands, bool heart)
    {
        HandsOpen = hands;
        HeartOpen = heart;
        if (HandsHurtBox != null) HandsHurtBox.Receiving = hands;
        if (HeartHurtBox != null) HeartHurtBox.Receiving = heart;
        Stats?.SetIncomingMultiplier(HeartSource, heart ? (Imdugud?.HeartMultiplier ?? 1.5f) : 1f);
    }

    public override void SetPresent(bool on)
    {
        Visible = on;
        if (!on) SetParts(false, false);
    }

    // ---------- 台词 ----------

    private void OnHealth(int oldHealth, int newHealth)
    {
        if (!FightActive || newHealth <= 0 || Stats.MaxHealth <= 0) return;
        float ratio = (float)newHealth / Stats.MaxHealth;
        if (!LowLineSaid && ratio <= Imdugud.LowLine)
        {
            LowLineSaid = HalfLineSaid = true;
            RequestStory(Imdugud.LowLabel);
        }
        else if (!HalfLineSaid && ratio <= Imdugud.HalfLine)
        {
            HalfLineSaid = true;
            RequestStory(Imdugud.HalfLabel);
        }
    }

    public void RequestStory(string label)
    {
        if (string.IsNullOrEmpty(label)) return;
        Events.Instance?.EmitSignal(Events.SignalName.StoryRequested, Imdugud.StoryScript, label);
    }

    // ---------- 镜头 ----------

    public void FrameCamera(bool on, float seconds = 0f)
    {
        Vector2 origin = GetParent() is Node2D parent ? parent.GlobalPosition : Vector2.Zero;
        Rect2 frame = on ? new Rect2(CameraFrame.Position + origin, CameraFrame.Size) : new Rect2();
        Events.Instance?.EmitSignal(Events.SignalName.CameraFrameRequested, frame, seconds);
    }

    // ---------- 召唤 ----------

    public int AliveMinions
    {
        get
        {
            _minions.RemoveAll(m => m == null || !IsInstanceValid(m) || m.IsDead || m.IsQueuedForDeletion());
            return _minions.Count;
        }
    }

    /// <summary>在 SummonPoints 上各叫出一个（不超过 SummonMax），不掉落东西。放到本帧末尾加进房间。</summary>
    public void SpawnMinions()
    {
        if (GetParent() is not Node parent) return;
        Godot.Collections.Array<PackedScene> scenes = Imdugud.SummonScenes;
        for (int i = 0; i < scenes.Count && AliveMinions < Imdugud.SummonMax; i++)
        {
            if (scenes[i]?.Instantiate() is not EnemyBody minion) continue;
            minion.Position = SummonPoints.Count > 0 ? SummonPoints[i % SummonPoints.Count] : Position;
            minion.DropsOverride = new DropTable { ItemId = "", Chance = 0f };
            minion.Name = $"Summoned_{++MinionsSpawned}";
            _minions.Add(minion);
            parent.CallDeferred(Node.MethodName.AddChild, minion);
        }
        SoundBank.Play(Imdugud.SummonSound);
    }

    /// <summary>召唤物全部消失（伊姆杜倒下时）。</summary>
    public void ClearMinions()
    {
        foreach (EnemyBody minion in _minions)
            if (minion != null && IsInstanceValid(minion)) minion.QueueFree();
        _minions.Clear();
    }

    // ---------- 倒下 ----------

    protected override void OnKilled(Hit hit)
    {
        if (Resolving || Finished) return;
        Machine.TransitionTo<DefeatState>();
    }

    /// <summary>进房间时已经打败过：直接退场；「最终Boss」那段剧情还没播完的话补播。</summary>
    protected override void EnterDefeated()
    {
        base.EnterDefeated();
        ImdugudData d = Imdugud;
        if (d != null && !GameSession.Progress.Flag($"seen.{d.StoryScript}.{d.DefeatLabel}"))
            Callable.From(() => { if (IsInstanceValid(this) && IsInsideTree()) RequestStory(d.DefeatLabel); }).CallDeferred();
    }

    public override void _ExitTree()
    {
        ClearMinions();
        base._ExitTree();
    }
}
