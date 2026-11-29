using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;
using SonOfMud.Enemy;
using SonOfMud.Enemy.Bosses.Dragon;
using SonOfMud.Enemy.Bosses.Dragon.States;
using SonOfMud.UI;
using SonOfMud.World;

/// <summary>
/// 龙蛇泥人「母神之兽」（S2_04，战斗策划表 6.1）：从正式入口 main_game.tscn 开新游戏，真实玩家。只测这一个房间：
/// 进门：按 E 的占位不在了，龙蛇趴着（dormant 图），入口门开着；编辑器预览也是趴着的图 →
/// 7 段图都载入、每段按「脚底行」贴地 → 走进竞技场开战（入口门关、血条「母神之兽 180」、字幕「守住祂的塔庙！」）→
/// 横扫（前摇 0.8 / 判定 0.2 / 收招 0.5，打中扣 25，啃咬冷却减 3，收招受伤 ×2）→
/// 啃咬（3 口、每 0.7 秒一口、每口 15、往前扑）→ 最后一口真实按 K 挡住 → 眩晕 2 秒、受伤 ×1.5 →
/// 不被打断、不被击退 → 一半血进二阶段（前摇 ×0.8、咬 4 口）→ 0 血：闪白，写 boss_dragon、BossDefeated 一次、
/// 两道门打开、血条收起、塔姆图雕像出现、接剧情「龙蛇·倒下」→ 再进房间：龙蛇不在、不再开战。全程零报错。
/// </summary>
public partial class DragonFlowTest : EnemyFlowBase
{
    protected override string SuiteName => "dragon_flow";

    private const float Floor = 1220f;
    private static readonly string[] ArtActions = { "dormant", "approach", "sweep_windup", "sweep_strike", "bite_windup", "bite_strike", "bite_recover" };

    private DragonBoss _dragon;
    private ArenaLock _lock;
    private BossBar _bar;
    private int _hitSeq;
    /// <summary>战斗中看到过的每段图 → 当时的 Sprite.Offset.Y（检查贴地用）。</summary>
    private readonly Dictionary<string, float> _offsets = new();
    private readonly List<string> _layoutProblems = new();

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
            Player?.HurtBox?.SetInvulnerable("test", false);
        }
    }

    private void BindRoom()
    {
        _dragon = InRoom<DragonBoss>().FirstOrDefault();
        _lock = InRoom<ArenaLock>().FirstOrDefault();
    }

    private Node2D Obj(string name) => World.CurrentRoom.GetNodeOrNull<Node2D>("Objects/" + name);
    private Vector2 RoomOrigin => World.CurrentRoom.GlobalPosition;
    private bool GateOpen => World.CurrentRoom.GetNodeOrNull<GateBarrier>("Objects/GateToS2_06")?.IsOpen == true;

    /// <summary>把主角放在龙蛇头前 headGap 像素（龙蛇朝左时在它左边），面朝龙蛇，停下来。</summary>
    private async Task PlaceInFront(float headGap)
    {
        float side = _dragon.Facing;
        float x = _dragon.GlobalPosition.X + side * (_dragon.Dragon.HeadReach + headGap);
        BodyFeet.PlaceFeetAt(Player, new Vector2(x, RoomOrigin.Y + Floor));
        Player.Velocity = Vector2.Zero;
        Player.Facing = -side;
        await Frames(3);
    }

    private HitOutcome Damage(HurtBox box, float amount, float knockback = 0f)
    {
        var hit = new Hit { AttackId = $"dragon_test_{++_hitSeq}", Damage = amount, KnockbackForce = knockback, SourcePosition = Player.GlobalPosition, Source = Player };
        return box?.Receive(hit) ?? HitOutcome.Ignored;
    }

    /// <summary>等主角挨打后的无敌结束、回到能动的状态，补满血。</summary>
    private async Task Recover()
    {
        await WaitUntil(() => !Player.HurtBox.IsInvulnerable && PlayerFree, 180);
        Player.Stats.Refill();
    }

    /// <summary>每帧记下正在播的图和它的贴地偏移。</summary>
    private void NoteLayout()
    {
        if (_dragon == null || !IsInstanceValid(_dragon) || !_dragon.Animator.CurrentIsArt) return;
        string anim = _dragon.Animator.CurrentAnimation;
        if (_offsets.ContainsKey(anim)) return;
        var sprite = _dragon.Animator.Sprite;
        float line = _dragon.Data.ArtGroundLines.TryGetValue(anim, out float l) ? l : 0f;
        int height = EnemyAnimator.FrameHeight(sprite.SpriteFrames, anim);
        float expected = height * 0.5f - line;
        _offsets[anim] = sprite.Offset.Y;
        if (line <= 0f || Mathf.Abs(sprite.Offset.Y - expected) > 0.01f || sprite.Position != Vector2.Zero)
            _layoutProblems.Add($"{anim}：脚底行 {line}，帧高 {height}，偏移 {sprite.Offset.Y}（应为 {expected}）");
    }

    private async Task<bool> WaitFor(System.Func<bool> condition, int maxFrames)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            NoteLayout();
            if (condition()) return true;
            await Frames(1);
        }
        NoteLayout();
        return condition();
    }

    /// <summary>从现在起数到 condition 成立用了几帧（60 帧 = 1 秒）。</summary>
    private async Task<int> FramesUntil(System.Func<bool> condition, int maxFrames)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            NoteLayout();
            if (condition()) return i;
            await Frames(1);
        }
        return -1;
    }

    private async Task Run()
    {
        bool started = await EnterMainGame(StartMode.NewGame);
        BindNarrative();
        await WaitSettled();
        _bar = FindChild<BossBar>(MainGame);
        GameSession.Progress.SetVar(Player.Rules.LifeBreadFlag, true); // 地图二时主角多半吃过生命之面包：140 血
        GameSession.Progress.SetVar("flood_done", true);
        Check(started && Player != null && _bar != null, "新游戏：从正式入口开局");

        await Teleport("S2_04", "From_S2_03");
        BindRoom();
        Check(_dragon != null && _lock != null && Obj("Story_DragonFall") == null && World.CurrentRoom.GetNodeOrNull("Objects/Story_DragonFall/Placeholder") == null,
            "S2_04：按 E 的占位「（占位）打倒龙蛇」和它的色块不在了，房间里有龙蛇泥人和入口门");
        if (_dragon == null || _lock == null) return;
        await Frames(3);
        Check(_dragon.State is DormantState && _dragon.Visible && _dragon.Animator.CurrentAnimation == "dormant" && _dragon.Animator.CurrentIsArt
              && !_lock.IsClosed && Encounters.Count == 0 && !Obj("Story_Tamtu").Visible && !GateOpen && _dragon.Stats.Health == 180,
            "进门：龙蛇趴着（播 dormant 图）、满血 180，入口门开着，还没开战；塔姆图雕像没出现，通往 S2_06 的门关着");
        Check(Mathf.Abs(_dragon.Position.X - 1852f) < 1f && Mathf.Abs(_dragon.Position.Y - Floor) < 1f,
            $"龙蛇放在原来占位色块那里（{_dragon.Position}），脚踩地面 y = {Floor}");

        // ---------- 美术 ----------
        var frames = _dragon.Animator.Sprite.SpriteFrames;
        bool allArt = ArtActions.All(a => frames.HasAnimation(a) && frames.GetFrameCount(a) > 0);
        Check(allArt, "7 段图都载入（按文件名的行列切，空格子跳过）：" + string.Join(" ", ArtActions.Select(a => $"{a}={(frames.HasAnimation(a) ? frames.GetFrameCount(a) : 0)}")));
        Check(Mathf.IsEqualApprox(_dragon.Animator.Sprite.Scale.X, 1f) && !_dragon.Animator.Sprite.FlipH,
            $"按原图 1:1 显示（{_dragon.Animator.Sprite.Scale.X:F2}），朝左时不翻转（图本身朝左）");
        int dormantH = EnemyAnimator.FrameHeight(frames, "dormant"), biteH = EnemyAnimator.FrameHeight(frames, "bite_windup");
        Check(dormantH != biteH, $"两种格子高度（dormant 帧高 {dormantH}、bite_windup 帧高 {biteH}）都按各自的脚底行贴地");

        // 编辑器预览：打开场景就能看到趴着的图，贴地方式和游戏里一样
        Node preview = GD.Load<PackedScene>("res://assets/scenes/enemy/dragon.tscn").Instantiate();
        var sprite = preview.GetNode<EnemySprite>("Sprite");
        sprite.ShowPreview();
        int previewH = EnemyAnimator.FrameHeight(sprite.SpriteFrames, "default");
        Check(sprite.PreviewShown && sprite.PreviewAction == "dormant" && previewH == dormantH && Mathf.IsEqualApprox(sprite.Scale.X, 1f)
              && Mathf.Abs(sprite.Offset.Y - (previewH * 0.5f - 477f)) < 0.01f && !sprite.FlipH,
            $"编辑器预览：显示 dormant 第 1 帧，1:1、脚底行 477 对准原点（偏移 {sprite.Offset.Y}）");
        sprite.HidePreview();
        Check(sprite.SpriteFrames == null, "编辑器预览不存进场景（还原后没有帧）");
        preview.Free();

        // ---------- 开战 ----------
        Player.HurtBox.SetInvulnerable("test", true);
        bool walked = await HoldKeyUntil(RealKeys.Right, () => _dragon.State is not DormantState, 400);
        _dragon.AttackGapRemaining = 99f; // 下面一招一招地测：先不让它自己出招
        Check(walked && _dragon.FightActive && Encounters.SequenceEqual(new[] { "dragon|母神之兽|180" }) && _lock.IsClosed,
            $"走进竞技场（x {Player.GlobalPosition.X - RoomOrigin.X:F0}）：开战，BossEncounterStarted（{string.Join(",", Encounters)}），入口门关上");
        Check(_bar.Showing && _bar.DisplayName == "母神之兽" && _bar.MaxHp == 180, $"血条：{_bar.DisplayName} {_bar.MaxHp}");
        bool shout = await WaitUntil(() => Narr.Subtitle.IsShowing && Narr.Subtitle.CurrentText.Length > 0, 60);
        await WaitUntil(() => !Narr.Subtitle.IsTyping, 120);
        Check(shout && Narr.Subtitle.CurrentText.Contains("守住祂的塔庙！") && !GetTree().Paused,
            $"开战字幕「{Narr.Subtitle.CurrentText}」（剧本「龙蛇·战斗」），不暂停");
        Check(_dragon.Sweep.IsReady && _dragon.Bite.IsRecharging && Mathf.Abs(_dragon.Bite.Remaining - 8f) < 0.5f,
            $"开战时横扫就绪、啃咬从 0 开始充（还剩 {_dragon.Bite.Remaining:F2} 秒）");

        // ---------- 横扫 ----------
        await WaitFor(() => _dragon.State is ApproachState, 60);
        await PlaceInFront(100f);
        Player.HurtBox.SetInvulnerable("test", false);
        Player.Stats.Refill();
        _dragon.FaceTargetOutsideDeadzone();
        _dragon.AttackGapRemaining = 0f;
        bool windup = await WaitFor(() => _dragon.State is SweepWindupState, 10);
        float biteBefore = _dragon.Bite.Remaining;
        int hp = Player.Stats.Health;
        int windupFrames = await FramesUntil(() => _dragon.State is SweepStrikeState, 120);
        int activeFrames = await FramesUntil(() => _dragon.State is SweepRecoverState, 60);
        var sweep = _dragon.Machine.Get<SweepStrikeState>();
        float biteDrop = biteBefore - _dragon.Bite.Remaining - activeFrames / 60f - windupFrames / 60f;
        Check(windup && Mathf.Abs(windupFrames - 48) <= 2 && Mathf.Abs(activeFrames - 12) <= 2,
            $"横扫：主角在头前 100 → 前摇 {windupFrames} 帧（0.8 秒）、判定 {activeFrames} 帧（0.2 秒）");
        Check(sweep.LastOutcome == HitOutcome.Damaged && Player.Stats.Health == hp - 25,
            $"横扫打中扣 25（{hp} → {Player.Stats.Health}）");
        Check(_dragon.BiteReductions == 1 && Mathf.Abs(biteDrop - 3f) < 0.1f, $"横扫打中：啃咬剩余冷却减 3 秒（实际 {biteDrop:F2}）");
        int dragonHp = _dragon.Stats.Health;
        Damage(_dragon.HurtBox, 10);
        Check(_dragon.State is SweepRecoverState && _dragon.Stats.Health == dragonHp - 20 && _dragon.Animator.CurrentAnimation == "sweep_strike" && !_dragon.Animator.Sprite.IsPlaying(),
            $"横扫收招：受伤 ×2（打 10 掉 {dragonHp - _dragon.Stats.Health}），停在 sweep_strike 最后一帧");
        int recoverFrames = await FramesUntil(() => _dragon.State is ApproachState, 60);
        Check(Mathf.Abs(recoverFrames - 30) <= 2 && _dragon.Sweep.IsRecharging, $"收招 {recoverFrames} 帧（0.5 秒）后回去走位，横扫开始充 5 秒");
        await Recover();

        // ---------- 啃咬 ----------
        Player.HurtBox.SetInvulnerable("test", false);
        _dragon.Bite.Reduce(99f);
        _dragon.AttackGapRemaining = 99f;
        await PlaceInFront(160f);
        _dragon.FaceTargetOutsideDeadzone();
        _dragon.AttackGapRemaining = 0f;
        hp = Player.Stats.Health;
        bool biting = await WaitFor(() => _dragon.State is BiteWindupState, 10);
        var strikeStarts = new List<int>();
        var outcomes = new List<string>();
        float startX = _dragon.GlobalPosition.X;
        bool wasStrike = false;
        int frame = 0;
        for (; frame < 300 && _dragon.State is BiteWindupState or BiteStrikeState or BiteGapState; frame++)
        {
            NoteLayout();
            bool strike = _dragon.State is BiteStrikeState;
            if (strike && !wasStrike) strikeStarts.Add(frame);
            if (!strike && wasStrike) outcomes.Add(_dragon.Machine.Get<BiteStrikeState>().LastOutcome?.ToString() ?? "没打中");
            wasStrike = strike;
            await Frames(1);
        }
        var gaps = strikeStarts.Zip(strikeStarts.Skip(1), (a, b) => b - a).ToList();
        Check(biting && _dragon.BiteCount == 3 && strikeStarts.Count == 3 && gaps.All(g => Mathf.Abs(g - 42) <= 2) && Mathf.Abs(strikeStarts[0] - 21) <= 2,
            $"啃咬：主角在头前 160 → 连咬 3 口，第 1 口缩头 {(strikeStarts.Count > 0 ? strikeStarts[0] : -1)} 帧（0.35 秒），每口间隔 {string.Join("/", gaps)} 帧（0.7 秒）");
        Check(outcomes.FirstOrDefault() == "Damaged" && Player.Stats.Health < hp && (hp - Player.Stats.Health) % 15 == 0,
            $"每口 15（各口结果 {string.Join(",", outcomes)}；挨打后 1 秒无敌会吃掉紧跟着的那一口），主角 {hp} → {Player.Stats.Health}");
        float lunge = Mathf.Abs(_dragon.GlobalPosition.X - startX);
        Check(lunge > 100f && _dragon.State is BiteRecoverState && _dragon.Animator.CurrentAnimation == "bite_recover",
            $"每口往前扑（3 口一共扑了 {lunge:F0} 像素），咬完收招播 bite_recover");
        await WaitFor(() => _dragon.State is ApproachState, 60);
        Check(_dragon.Bite.IsRecharging && Mathf.Abs(_dragon.Bite.Remaining - 8f) < 0.1f, "收招结束：啃咬冷却从 8 秒开始充");
        await Recover();

        // ---------- 弹反：最后一口真实按 K 挡住 ----------
        Player.HurtBox.SetInvulnerable("test", true); // 前两口不让主角被打退
        _dragon.Bite.Reduce(99f);
        _dragon.AttackGapRemaining = 99f;
        await PlaceInFront(160f); // 横扫范围（140）外、啃咬范围（260）内：只会咬
        _dragon.FaceTargetOutsideDeadzone();
        _dragon.AttackGapRemaining = 0f;
        await WaitFor(() => _dragon.State is BiteWindupState && _dragon.BiteIndex == 3, 200);
        Player.HurtBox.SetInvulnerable("test", false);
        Player.Facing = _dragon.GlobalPosition.X > Player.GlobalPosition.X ? 1f : -1f;
        hp = Player.Stats.Health;
        RealKeys.Down(RealKeys.Block);
        bool countered = await WaitFor(() => _dragon.State is StaggeredState or BiteRecoverState, 60);
        RealKeys.Up(RealKeys.Block);
        Check(countered && _dragon.State is StaggeredState && _dragon.Counters == 1 && Player.Stats.Health == hp
              && _dragon.Machine.Get<BiteStrikeState>().LastOutcome == HitOutcome.Blocked,
            $"最后一口真实按 K 挡住（结果 {_dragon.Machine.Get<BiteStrikeState>().LastOutcome}）：主角不掉血，龙蛇眩晕");
        dragonHp = _dragon.Stats.Health;
        Damage(_dragon.HurtBox, 10);
        Check(_dragon.Stats.Health == dragonHp - 15 && _dragon.Animator.CurrentAnimation == "bite_recover" && _dragon.Modulate == Colors.White
              && _dragon.Animator.Sprite.Modulate == new Color("ffd166"),
            $"眩晕：受伤 ×1.5（打 10 掉 {dragonHp - _dragon.Stats.Health}），停在 bite_recover 最后一帧、染黄");
        int stagger = await FramesUntil(() => _dragon.State is ApproachState, 200);
        Check(Mathf.Abs(stagger - 120) <= 3 && _dragon.Bite.IsRecharging, $"眩晕 {stagger} 帧（2 秒，挨打不缩短）后回去走位，啃咬重新充");
        await Recover();

        // ---------- 不被打断、不被击退 ----------
        Player.HurtBox.SetInvulnerable("test", true);
        _dragon.Machine.TransitionTo<SweepWindupState>();
        await Frames(2);
        Damage(_dragon.HurtBox, 1, knockback: 400f);
        await Frames(2);
        Check(_dragon.State is SweepWindupState && _dragon.KnockbackVelocity == 0f, "挨打不被打断（前摇照样进行）、不被击退");
        await WaitFor(() => _dragon.State is ApproachState, 120);

        // ---------- 二阶段 ----------
        _dragon.Stats.SetHealth(92);
        Damage(_dragon.HurtBox, 2);
        Check(_dragon.Phase == 2 && Mathf.IsEqualApprox(_dragon.WindupScale, 0.8f) && _dragon.BitesThisPhase == 4,
            $"血量降到一半（{_dragon.Stats.Health}/180）：进二阶段，前摇 ×0.8，一套咬 4 口");
        _dragon.AttackGapRemaining = 99f;
        _dragon.Machine.TransitionTo<SweepWindupState>();
        await Frames(1);
        float sweepWindup = _dragon.Machine.Get<SweepWindupState>().Duration;
        await WaitFor(() => _dragon.State is ApproachState, 120);
        _dragon.Bite.Reduce(99f);
        await PlaceInFront(160f);
        _dragon.FaceTargetOutsideDeadzone();
        _dragon.AttackGapRemaining = 0f;
        await WaitFor(() => _dragon.State is BiteWindupState, 10);
        float biteWindup = _dragon.Machine.Get<BiteWindupState>().Duration;
        int bites = 0;
        for (int i = 0; i < 400 && _dragon.State is BiteWindupState or BiteStrikeState or BiteGapState; i++)
        {
            NoteLayout();
            bites = Mathf.Max(bites, _dragon.BiteIndex);
            await Frames(1);
        }
        Check(Mathf.IsEqualApprox(sweepWindup, 0.64f) && Mathf.IsEqualApprox(biteWindup, 0.28f) && bites == 4 && _dragon.BiteCount == 4,
            $"二阶段：横扫前摇 {sweepWindup:F2} 秒、缩头 {biteWindup:F2} 秒，一套咬了 {bites} 口");
        await WaitFor(() => _dragon.State is ApproachState, 120);

        // 贴地：战斗里播过的每段图，脚底行都对准原点
        Check(_layoutProblems.Count == 0 && ArtActions.All(_offsets.ContainsKey),
            "每段图按自己的脚底行贴地（尾巴可以低过地面，爪子踩在地上）：" + string.Join(" ", _offsets.Select(kv => $"{kv.Key}={kv.Value:F1}"))
            + (_layoutProblems.Count > 0 ? "；问题：" + string.Join("；", _layoutProblems) : "")
            + (ArtActions.All(_offsets.ContainsKey) ? "" : "；没播到：" + string.Join(",", ArtActions.Where(a => !_offsets.ContainsKey(a)))));

        // ---------- 倒下 ----------
        _dragon.AttackGapRemaining = 99f;
        Damage(_dragon.HurtBox, 999);
        await Frames(2);
        Check(_dragon.State is DefeatState && _dragon.Visible && !GameSession.Progress.Flag("boss_dragon") && Defeats.Count == 0 && _dragon.FlashAmount >= 0f
              && Damage(_dragon.HurtBox, 5) == HitOutcome.Ignored,
            "0 血：开始闪白，打不动了，还没写 boss_dragon");
        bool beaten = await WaitUntil(() => Defeats.Count > 0, 120);
        await Frames(2);
        Check(beaten && Defeats.SequenceEqual(new[] { "dragon" }) && GameSession.Progress.Flag("boss_dragon") && !_lock.IsClosed && !_bar.Showing
              && !_dragon.Visible && _dragon.State is GoneState,
            "闪白结束：写 boss_dragon，BossDefeated(dragon) 一次，入口门打开，血条收起，龙蛇消失");
        Check(GateOpen && Obj("Story_Tamtu").Visible, "通往 S2_06 的门打开，塔姆图雕像出现");
        bool story = await WaitUntil(() => Narr.MainActive && Narr.MainLabel == "龙蛇·倒下", 60);
        var log = new List<string>();
        await AdvanceUntil(() => !Narr.MainActive, 40, () =>
        {
            string s = (Narr.Dialog.NameVisible ? Narr.Dialog.CurrentName : "旁白") + "：" + Narr.Dialog.CurrentText;
            if (Narr.Dialog.CurrentText.Length > 0 && log.LastOrDefault() != s) log.Add(s);
        });
        Check(story && log.FirstOrDefault() == "泥人：祂……爱过我们……" && log.LastOrDefault() == "穆尔图库尔：……是。",
            $"接剧情「龙蛇·倒下」：{string.Join(" / ", log)}");
        await WaitUntil(() => !PauseService.IsPaused, 60);
        Player.HurtBox.SetInvulnerable("test", false);

        // ---------- 再进房间 ----------
        await Teleport("S2_03", "From_S2_04");
        await Teleport("S2_04", "From_S2_03");
        BindRoom();
        await HoldKeyUntil(RealKeys.Right, () => Player.GlobalPosition.X - RoomOrigin.X > 900f, 300);
        await Frames(5);
        Check(_dragon != null && _dragon.State is GoneState && !_dragon.Visible && !_lock.IsClosed && Encounters.Count == 1 && Obj("Story_Tamtu").Visible && GateOpen,
            "再进房间（已打赢）：龙蛇不在，走进竞技场也不再开战，雕像和门照旧");
    }
}
