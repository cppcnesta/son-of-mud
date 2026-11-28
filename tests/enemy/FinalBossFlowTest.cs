using System.Linq;
using System.Threading.Tasks;
using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;
using SonOfMud.Enemy.Bosses.Final;
using SonOfMud.Enemy.Bosses.Final.States;
using SonOfMud.Player.States;
using SonOfMud.UI;
using SonOfMud.World;

/// <summary>
/// 最终 Boss（S4_11 终末之室）：从正式入口 main_game.tscn 开新游戏，真实玩家。只测这一个房间：
/// 走进竞技场 → 塔姆图升起（入口门关、血条「塔姆图 160」）→ 美术图按各自的行列切好、朝左不镜像 →
/// 出招选择（近 → 挥开手，远 → 拥抱）→ 拥抱抱住主角、连按 J 挣脱（弹开、无敌）→ 抱空后摇受伤 ×1.5 → 挥开手打中并击退 →
/// 挨打后 1 秒无敌（一闪一闪）→ 打到 0 血：裂开，第 5 格起旧场景崩坏成碎块掉下去、露出伊姆杜阶段的背景，伊姆杜跟着升上来，
/// 镜头移到固定取景（新背景的地面对着主角脚下）→
/// 对话框「我的儿子。」→ 血条换成「伊姆杜 200」→ 水闪避开头 0.15 秒无敌，卡准时机穿过伊姆杜的拥抱 → 受击部位（站着打手、拥抱时都打不到、抱空和召唤时打心脏 ×1.5）→
/// 召唤虔诚泥人 + 塔庙泥卫 → 50% / 20% 两句字幕 → 打败：召唤物消失、闪白后写 boss_final、BossDefeated 一次、入口门打开、镜头恢复 →
/// 接剧情「最终Boss」（改名、真相、泥板「名字」、结局选项）→ 再进房间：两个 Boss 都不在，背景是换过的。全程零报错。
/// </summary>
public partial class FinalBossFlowTest : EnemyFlowBase
{
    protected override string SuiteName => "final_boss_flow";

    private TammuzBoss _tammuz;
    private ImdugudBoss _imdugud;
    private ArenaLock _lock;
    private BackgroundCollapse _swap;
    private BossBar _bar;
    private int _hitSeq;

    protected override async Task RunChecks()
    {
        ListenEnemy();
        try
        {
            int errorBase = Errors.Count;
            await Run();
            Check(Errors.Count == errorBase, "全程零报错" + (Errors.Count > errorBase ? "：" + string.Join(" | ", Errors.Snapshot().Skip(errorBase).Take(5)) : ""));
        }
        finally
        {
            UnlistenEnemy();
        }
    }

    private void BindRoom()
    {
        _tammuz = InRoom<TammuzBoss>().FirstOrDefault();
        _imdugud = InRoom<ImdugudBoss>().FirstOrDefault();
        _lock = InRoom<ArenaLock>().FirstOrDefault();
        _swap = InRoom<BackgroundCollapse>().FirstOrDefault();
    }

    private Vector2 RoomOrigin => World.CurrentRoom.GlobalPosition;

    /// <summary>把主角放到房间里 x 处的地面上，停下来。</summary>
    private async Task PlacePlayer(float x)
    {
        BodyFeet.PlaceFeetAt(Player, RoomOrigin + new Vector2(x, 1279f));
        Player.Velocity = Vector2.Zero;
        await Frames(3);
    }

    private HitOutcome Damage(HurtBox box, float amount)
    {
        var hit = new Hit { AttackId = $"final_test_{++_hitSeq}", Damage = amount, SourcePosition = Player.GlobalPosition, Source = Player };
        return box?.Receive(hit) ?? HitOutcome.Ignored;
    }

    private async Task Run()
    {
        bool started = await EnterMainGame(StartMode.NewGame);
        BindNarrative();
        await WaitSettled();
        _bar = FindChild<BossBar>(MainGame);
        GameSession.Progress.SetVar(Player.Rules.LifeBreadFlag, true); // 地图四时主角多半吃过生命之面包：140 血
        Check(started && Player != null && _bar != null, "新游戏：从正式入口开局");

        await Teleport("S4_11", "From_S4_10");
        BindRoom();
        Check(_tammuz != null && _imdugud != null && _lock != null && _swap != null && World.CurrentRoom.GetNodeOrNull("Objects/Story_FinalBoss") == null,
            "S4_11：按 E 的占位不在了，房间里有塔姆图、伊姆杜、入口门、换背景");
        if (_tammuz == null || _imdugud == null || _lock == null || _swap == null) return;
        Check(_tammuz.State is HiddenState && !_tammuz.Visible && _imdugud.State is HiddenState && !_imdugud.Visible && !_lock.IsClosed && !_swap.Applied
              && Encounters.Count == 0,
            "进门：塔姆图还没升起、伊姆杜看不见，入口门开着，还没开战");

        // ---------- 第一段：塔姆图 ----------
        bool walked = await HoldKeyUntil(RealKeys.Right, () => _tammuz.State is not HiddenState, 400);
        Check(walked && _tammuz.State is SonOfMud.Enemy.Bosses.Final.States.RiseState && _tammuz.Visible && Encounters.SequenceEqual(new[] { "final|塔姆图|160" }) && _lock.IsClosed,
            $"走进竞技场：塔姆图从心脏里升起，BossEncounterStarted（{string.Join(",", Encounters)}），入口门关上");
        Check(_tammuz.Animator.CurrentAnimation == "rise" && _tammuz.Animator.CurrentIsArt && Damage(_tammuz.HurtBox, 10) == HitOutcome.Invulnerable,
            "升起：播 rise 图，这段时间打不动");
        Check(_bar.Showing && _bar.DisplayName == "塔姆图" && _bar.MaxHp == 160, "血条：塔姆图 160");
        await WaitUntil(() => _tammuz.State is StandState, 120);

        // 美术图
        var frames = _tammuz.Animator.Sprite.SpriteFrames;
        string[] tammuzArt = { "idle", "rise", "embrace_windup", "embrace", "swipe_windup", "swipe", "split" };
        int[] tammuzFrames = { 4, 8, 6, 3, 4, 4, 9 };
        bool allArt = tammuzArt.Select((a, i) => frames.HasAnimation(a) && frames.GetFrameCount(a) == tammuzFrames[i]).All(x => x);
        Check(allArt, "塔姆图的图：待机 4、升起 8、拥抱前摇 6、拥抱 3、挥开手前摇 4、挥开手 4、裂开 9 帧（split 16 格只取有内容的前 9 格）："
              + string.Join(" ", tammuzArt.Select(a => $"{a}={(frames.HasAnimation(a) ? frames.GetFrameCount(a) : 0)}")));
        int idleW = frames.GetFrameTexture("idle", 0).GetWidth(), embraceW = frames.GetFrameTexture("embrace", 0).GetWidth();
        Check(idleW == 1611 && embraceW == 1879, $"各张按自己的行列切：待机一格宽 {idleW}（6444÷4），拥抱一格宽 {embraceW}（5637÷3）");
        _tammuz.Facing = -1f;
        await Frames(2);
        Check(!_tammuz.Animator.Sprite.FlipH && Mathf.IsEqualApprox(_tammuz.Animator.Sprite.Scale.X, 0.4f),
            $"塔姆图朝左时不翻转（图本身朝左），显示比例 0.4（源图 2.5 像素 = 游戏 1 像素，实际 {_tammuz.Animator.Sprite.Scale.X:F2}）");

        // 出招选择
        float tx = _tammuz.Position.X;
        await PlacePlayer(tx - 200f);
        _tammuz.AttackGapRemaining = 0f;
        await WaitUntil(() => _tammuz.State is not StandState, 10);
        Check(_tammuz.State is SwipeWindupState, $"出招选择：主角贴近（200 以内）→ 挥开手前摇（实际 {_tammuz.State?.DisplayName}）");
        int hp = Player.Stats.Health;
        bool swiped = await WaitUntil(() => _tammuz.State is SwipeRecoverState, 120);
        Check(swiped && Player.Stats.Health == hp - 20 && _tammuz.Machine.Get<SwipeState>().LastOutcome == HitOutcome.Damaged,
            $"挥开手：前摇 0.6 秒后横扫，打中扣 20（{hp} → {Player.Stats.Health}）");
        Check(Player.HitInvulnerableRemaining > 0.6f && Player.HurtBox.IsInvulnerable && Player.Blinking
              && Damage(Player.HurtBox, 10) == HitOutcome.Invulnerable && Player.Stats.Health == hp - 20,
            $"挨打后 1 秒无敌（还剩 {Player.HitInvulnerableRemaining:F2} 秒），这时再打不掉血，主角一闪一闪");
        await WaitUntil(() => !Player.HurtBox.IsInvulnerable, 90);
        Check(Player.HitInvulnerableRemaining == 0f && Damage(Player.HurtBox, 1) == HitOutcome.Damaged, "1 秒后无敌解除，又能挨打");
        await WaitUntil(() => _tammuz.State is StandState, 120);

        await PlacePlayer(tx - 560f);
        await WaitUntil(() => Player.State is IdleState or RunState, 60);
        _tammuz.AttackGapRemaining = 0f;
        await WaitUntil(() => _tammuz.State is not StandState, 10);
        Check(_tammuz.State is EmbraceWindupState && _tammuz.Animator.CurrentAnimation == "embrace_windup",
            $"出招选择：主角在 300～800 → 拥抱前摇（播 embrace_windup，实际 {_tammuz.State?.DisplayName}）");

        // 拥抱：抱住、连按挣脱
        hp = Player.Stats.Health;
        bool caught = await WaitUntil(() => _tammuz.State is EmbraceHoldState, 120);
        Check(caught && Player.IsGrabbed && Player.State is GrabbedState && Player.Stats.Health == hp - 10 && Player.State.AnimName == "stunned",
            $"拥抱：双臂合拢抱住主角，扣 10（{hp} → {Player.Stats.Health}），主角播 stunned、不能动");
        Check(_tammuz.Animator.CurrentAnimation == "embrace" && _tammuz.Animator.Sprite.Frame == 2 && !_tammuz.Animator.Sprite.IsPlaying(),
            "抱着：没画 embrace_hold，停在 embrace 的最后一帧");
        await Frames(30);
        float pulled = Mathf.Abs(Player.GlobalPosition.X - _tammuz.HoldPoint.X);
        ulong grabbedAt = Engine.GetPhysicsFrames();
        for (int i = 0; i < 12 && Player.IsGrabbed; i++)
        {
            await KeyTap(RealKeys.Attack);
            await Frames(2);
        }
        float held = (Engine.GetPhysicsFrames() - grabbedAt) / 60f;
        Check(!Player.IsGrabbed && Player.State is HurtState && Player.GrabInvulnerableRemaining > 0f && Player.HurtBox.IsInvulnerable && pulled < 8f,
            $"连按 J 挣脱：被拉到 Boss 身前（差 {pulled:F1}），{held:F2} 秒后挣脱，被弹开、有 1 秒无敌");
        Check(_tammuz.State is EmbraceRecoverState { Whiff: false } && _tammuz.Stats.IncomingMultiplier == 1f,
            "放开后：塔姆图进后摇，不加倍");
        await WaitUntil(() => !Player.HurtBox.IsInvulnerable, 90);
        await WaitUntil(() => _tammuz.State is StandState, 120);

        // 抱空
        await PlacePlayer(tx - 560f);
        Player.HurtBox.SetInvulnerable("test", true);
        _tammuz.Embrace.EndCast();
        _tammuz.Machine.TransitionTo<EmbraceWindupState>();
        bool whiff = await WaitUntil(() => _tammuz.State is EmbraceRecoverState, 120);
        Player.HurtBox.SetInvulnerable("test", false);
        int before = _tammuz.Stats.Health;
        HitOutcome o = Damage(_tammuz.HurtBox, 10);
        Check(whiff && _tammuz.State is EmbraceRecoverState { Whiff: true } && o == HitOutcome.Damaged && before - _tammuz.Stats.Health == 15,
            $"抱空：后摇里塔姆图受伤 ×1.5（10 → {before - _tammuz.Stats.Health}）");

        // 打到 0 血 → 裂开
        Damage(_tammuz.HurtBox, 999);
        Check(_tammuz.State is SplitState && _tammuz.Animator.CurrentAnimation == "split" && Defeats.Count == 0 && !GameSession.Progress.Flag("boss_final"),
            "塔姆图 0 血：裂开（播 split），不写 boss_final、不发 BossDefeated");
        bool collapseAtFrame5 = false, imdugudWithCollapse = false;
        int splitFrames = 0, pieces = 0;
        float risingAlpha = -1f;
        while (_tammuz.State is SplitState && splitFrames < 240)
        {
            if (_swap.Collapsing && pieces == 0)
            {
                pieces = _swap.PieceCount;
                collapseAtFrame5 = _tammuz.Animator.Sprite.Frame == 4;
                imdugudWithCollapse = _imdugud.Visible && _imdugud.State is AppearState;
            }
            if (pieces > 0 && risingAlpha < 0f && _swap.Elapsed > 0.3f) risingAlpha = _imdugud.Modulate.A;
            await Frames(1);
            splitFrames++;
        }
        Check(collapseAtFrame5 && pieces == 4 * 9 * 6 && imdugudWithCollapse,
            $"裂开播到第 5 格：旧场景（4 层远景）碎成 {pieces} 块开始掉，伊姆杜同时上场");
        Check(risingAlpha is > 0f and < 1f, $"伊姆杜和崩坏一起慢慢显出来（崩了 0.3 秒时不透明度 {risingAlpha:F2}）");
        Check(_tammuz.Swapped && !_tammuz.Visible && _tammuz.State is GoneState, $"塔姆图播完第 7 格后淡出、隐藏（裂开共 {splitFrames} 帧）");
        var oldLayers = World.CurrentRoom.GetNode<CanvasItem>("Background/Far");
        var newBg = World.CurrentRoom.GetNode<Sprite2D>("Background/Imdugud");
        Check(_swap.Applied && !oldLayers.Visible && newBg.Visible && newBg.Texture.ResourcePath.EndsWith("tex_bg_s4_11_imdugud.png"),
            "换背景：旧的 4 层远景隐藏，换成伊姆杜阶段的背景图");
        bool settled = await WaitUntil(() => !_swap.Collapsing && Cam.FrameProgress >= 1f, 120);
        Check(settled && _swap.Rubble == null && Cam.Framed && Mathf.IsEqualApprox(Cam.Zoom.X, 1152f / 1728f)
              && Cam.GetScreenCenterPosition().DistanceTo(World.CurrentRoom.GlobalPosition + new Vector2(864f, 1033f)) < 2f,
            $"碎块掉完清掉；镜头平滑移到固定取景（缩放 {Cam.Zoom.X:F3}，中心 {Cam.GetScreenCenterPosition() - World.CurrentRoom.GlobalPosition}）");
        float floorInPicture = newBg.Position.Y + 814f * newBg.Scale.Y;
        Check(Mathf.Abs(floorInPicture - 1280f) < 1.5f && Mathf.IsEqualApprox(newBg.Scale.X * 1920f, 1728f),
            $"新背景铺满取景（1728 宽），图里地面的上沿对着主角脚下（{floorInPicture:F1}）");
        Check(!_imdugud.Animator.Sprite.FlipH && Mathf.IsEqualApprox(_imdugud.Animator.Sprite.Scale.X, 0.35f) && _imdugud.Animator.CurrentAnimation == "idle"
              && _imdugud.Modulate.A > 0.99f,
            "伊姆杜：一格 1920×2080，按 0.35 显示（约 672×728，站在地面上、头在画面里），播 idle，不翻转");

        // 对话框「我的儿子。」
        bool dialog = await WaitUntil(() => Narr.MainActive, 180);
        string line = Narr.Dialog.CurrentName + "：" + Narr.Dialog.CurrentText;
        await WaitUntil(ReadyForKey, 120);
        line = Narr.Dialog.CurrentName + "：" + Narr.Dialog.CurrentText;
        Check(dialog && Narr.MainLabel == "伊姆杜·现身" && line == "伊姆杜：我的儿子。" && GetTree().Paused, $"伊姆杜出现后弹对话框，游戏暂停（{line}）");
        await AdvanceUntil(() => !Narr.MainActive, 10);
        bool fight = await WaitUntil(() => _imdugud.FightActive, 60);
        Check(fight && Encounters.Count == 2 && Encounters[1] == "final|伊姆杜|200" && _bar.DisplayName == "伊姆杜" && _bar.MaxHp == 200 && _lock.IsClosed,
            "对话播完：血条换成伊姆杜 200，开打，入口门还关着");

        // 水闪避：开头 0.15 秒无敌，卡准手合拢的时机穿过去
        await WaitUntil(() => _imdugud.State is StandState, 30);
        await PlacePlayer(500f);
        Player.Forms.SetForm(0);
        Player.Timers.DodgeCooldown = 0f;
        _imdugud.AttackGapRemaining = 99f;
        _imdugud.Machine.TransitionTo<EmbraceWindupState>();
        await WaitUntil(() => _imdugud.Machine.Get<EmbraceWindupState>().Remaining < 0.06f, 90);
        await KeyTap(RealKeys.Dodge);
        bool dodged = await WaitUntil(() => _imdugud.State is EmbraceRecoverState or EmbraceHoldState, 60);
        Check(dodged && _imdugud.State is EmbraceRecoverState { Whiff: true } && !Player.IsGrabbed && _imdugud.Machine.Get<EmbraceState>().LastOutcome == HitOutcome.Invulnerable,
            "水闪避：开头 0.15 秒无敌，卡准时机从合拢的两只手中间穿过去（抱空）");
        Check(Player.Machine.Get<DodgeState>().InvulnerableRemaining == 0f && !Player.HurtBox.IsInvulnerable, "闪避的无敌 0.15 秒就结束");
        Player.Forms.SetForm(1);
        Check(Player.Forms.Current.DodgeInvulnerable == 0f, "泥闪避没有无敌");
        await WaitUntil(() => _imdugud.State is StandState, 120);

        // 受击部位
        _imdugud.AttackGapRemaining = 0f;
        Check(_imdugud.HandsOpen && !_imdugud.HeartOpen && Damage(_imdugud.HeartHurtBox, 5) == HitOutcome.Ignored && Damage(_imdugud.HandsHurtBox, 5) == HitOutcome.Damaged,
            "伊姆杜站着：只能打手，心脏打不到");
        await PlacePlayer(600f);
        Player.HurtBox.SetInvulnerable("test", true);
        _imdugud.AttackGapRemaining = 0f;
        _imdugud.Machine.TransitionTo<EmbraceWindupState>();
        await Frames(2);
        Check(!_imdugud.HandsOpen && !_imdugud.HeartOpen, "拥抱前摇：手和心脏都打不到");
        bool recover = await WaitUntil(() => _imdugud.State is EmbraceRecoverState, 120);
        Player.HurtBox.SetInvulnerable("test", false);
        before = _imdugud.Stats.Health;
        o = Damage(_imdugud.HeartHurtBox, 10);
        Check(recover && _imdugud.HeartOpen && !_imdugud.HandsOpen && o == HitOutcome.Damaged && before - _imdugud.Stats.Health == 15,
            $"抱空：双手撑地，心脏露出，受伤 ×1.5（10 → {before - _imdugud.Stats.Health}）");
        await WaitUntil(() => _imdugud.State is StandState, 120);

        // 抱住（覆盖整个地面）
        await PlacePlayer(300f);
        await WaitUntil(() => Player.State is IdleState or RunState, 90);
        _imdugud.Embrace.EndCast();
        _imdugud.Machine.TransitionTo<EmbraceWindupState>();
        caught = await WaitUntil(() => _imdugud.State is EmbraceHoldState, 120);
        Check(caught && Player.IsGrabbed, "伊姆杜的拥抱从两边合拢，场地边上也躲不开（只能靠闪避无敌）→ 抱住");
        hp = Player.Stats.Health;
        bool released = await WaitUntil(() => !Player.IsGrabbed, 240);
        Check(released && hp - Player.Stats.Health == 30 && Mathf.Abs(Player.GlobalPosition.X - _imdugud.GlobalPosition.X) < 300f,
            $"不按键：抱满 3 秒，第 1、2、3 秒各再扣 10（{hp - Player.Stats.Health}，连抱住那一下共 40），被拉到心脏前");
        await WaitUntil(() => _imdugud.State is StandState, 120);

        // 挥开手：打主角那半边
        await PlacePlayer(1400f);
        await WaitUntil(() => Player.State is IdleState or RunState && !Player.HurtBox.IsInvulnerable, 120);
        _imdugud.Swipe.EndCast();
        _imdugud.Machine.TransitionTo<SwipeWindupState>();
        await Frames(2);
        Check(_imdugud.Facing > 0f && !_imdugud.Animator.Sprite.FlipH && _imdugud.Animator.CurrentAnimation == "swipe_windup", "挥开手前摇：主角在右半边 → 挥右边，图不翻转");
        bool swing = await WaitUntil(() => _imdugud.State is SwipeState, 60);
        Check(swing && _imdugud.Animator.CurrentAnimation == "swipe_recover" && _imdugud.Machine.Get<SwipeState>().CombinedWithRecover,
            "挥开手：没画 swipe，挥和收手一起播 swipe_recover");
        await WaitUntil(() => _imdugud.State is SwipeRecoverState, 60);
        Check(_imdugud.Machine.Get<SwipeState>().LastOutcome == HitOutcome.Damaged && _imdugud.Animator.CurrentAnimation == "swipe_recover" && _imdugud.Animator.Sprite.Frame >= 1,
            "挥开手打中右半边的主角；收手时 swipe_recover 接着播，不从头来");
        await WaitUntil(() => _imdugud.State is StandState, 120);

        // 召唤（之后主角一直无敌，免得被召唤出来的泥人打死）
        Player.HurtBox.SetInvulnerable("test", true);
        _imdugud.Machine.TransitionTo<SummonState>();
        await Frames(2);
        Check(_imdugud.HeartOpen && !_imdugud.HandsOpen && _imdugud.Animator.CurrentAnimation == "summon", "召唤前摇（summon）：心脏搏动，能打心脏");
        bool summoned = await WaitUntil(() => _imdugud.MinionsSpawned == 2, 90);
        await Frames(3);
        var kinds = _imdugud.Minions.Select(m => m.Data.Kind.ToString()).OrderBy(k => k).ToArray();
        Check(summoned && _imdugud.AliveMinions == 2 && kinds.SequenceEqual(new[] { "devout", "temple_guard" }) && _imdugud.Minions.All(m => m.IsInsideTree() && m.Drops.Chance == 0f),
            $"召唤：场地两侧叫出虔诚泥人和塔庙泥卫（{string.Join(",", kinds)}），不掉东西");
        Check(_imdugud.AliveMinions >= _imdugud.Imdugud.SummonMax, "场上已有 2 个召唤物（上限）：冷却好了也不会再召唤");

        // 50% / 20% 字幕
        int max = _imdugud.Stats.MaxHealth;
        _imdugud.Stats.SetHealth(max / 2 + 2);
        _imdugud.AttackGapRemaining = 99f;
        _imdugud.Machine.TransitionTo<StandState>();
        Damage(_imdugud.HandsHurtBox, 5);
        bool half = await WaitUntil(() => Narr.Subtitle.IsShowing && Narr.Subtitle.CurrentText.Length > 0, 30);
        await WaitUntil(() => !Narr.Subtitle.IsTyping, 120);
        Check(half && Narr.Subtitle.CurrentText == "我的儿子，你做得很好。" && !GetTree().Paused, $"血量 50%：字幕「{Narr.Subtitle.CurrentText}」，不暂停");
        _imdugud.Stats.SetHealth(max / 5 + 2);
        _imdugud.AttackGapRemaining = 99f;
        _imdugud.Machine.TransitionTo<StandState>();
        Damage(_imdugud.HandsHurtBox, 5);
        bool low = await WaitUntil(() => Narr.Subtitle.CurrentText == "我的儿子，救救我。", 240);
        Check(low, $"血量 20%：字幕「{Narr.Subtitle.CurrentText}」");

        // 打败
        _imdugud.AttackGapRemaining = 99f;
        _imdugud.Machine.TransitionTo<StandState>();
        Damage(_imdugud.HandsHurtBox, 999);
        await Frames(2);
        Check(_imdugud.State is DefeatState && _imdugud.AliveMinions == 0 && !GameSession.Progress.Flag("boss_final") && Defeats.Count == 0,
            "伊姆杜 0 血：召唤物全部消失，开始碎裂（闪白），还没写 boss_final");
        bool beaten = await WaitUntil(() => Defeats.Count > 0, 120);
        await Frames(2);
        Player.HurtBox.SetInvulnerable("test", false);
        Check(beaten && Defeats.SequenceEqual(new[] { "final" }) && GameSession.Progress.Flag("boss_final") && !_lock.IsClosed && !_bar.Showing && !Cam.Framed && !_imdugud.Visible,
            "碎裂结束：写 boss_final，BossDefeated(final) 一次，入口门打开，血条收起，镜头恢复跟随主角");

        // 接剧情
        bool story = await WaitUntil(() => Narr.MainActive && Narr.MainLabel == "最终Boss", 60);
        var log = new System.Collections.Generic.List<string>();
        await AdvanceUntil(() => !Narr.MainActive, 120, () =>
        {
            string s = Narr.Tablet.IsOpen ? $"泥板「{Narr.Tablet.CurrentTitle}」" : (Narr.Dialog.NameVisible ? Narr.Dialog.CurrentName : "旁白") + "：" + Narr.Dialog.CurrentText;
            if (log.LastOrDefault() != s) log.Add(s);
        });
        Check(story && log.FirstOrDefault() == "穆尔图库尔：我的儿子……" && log.Contains("泥板「名字」") && Narr.Choice.IsOpen,
            $"打败后接剧情：？？？改名为穆尔图库尔，真相，泥板「名字」，停在结局选项（{log.Count} 句）");
        Narr.StopMain();
        await WaitUntil(() => !PauseService.IsPaused, 60);

        // 再进房间
        await Teleport("S4_10", SpawnPoint.DefaultId);
        await Teleport("S4_11", "From_S4_10");
        BindRoom();
        await Frames(5);
        Check(_tammuz.State is GoneState && !_tammuz.Visible && _imdugud.State is GoneState && !_imdugud.Visible && _swap.Applied && !_lock.IsClosed && Encounters.Count == 2,
            "再进房间（已打赢）：两个 Boss 都不在，背景是伊姆杜阶段的那套，不再开战");
        bool replay = await WaitUntil(() => Narr.MainActive && Narr.MainLabel == "最终Boss", 30);
        Check(replay, "上次结局剧情没播完就离开了：再进房间补播「最终Boss」");
        Narr.StopMain();
        await WaitUntil(() => !PauseService.IsPaused, 60);
    }
}
