using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using SonOfMud.Core;
using SonOfMud.Narrative.Runtime;
using SonOfMud.Player;
using SonOfMud.World;

/// <summary>
/// 地图二～四的剧情触发（计划_剧本按新版更新）：正式入口开新游戏，真实按键。
/// 每个房间放到默认出生点：走进去自动触发的剧情当场播；按 E 的雕像、壁画、伊吉、泥板、占位触发走过去按 E 播；
/// 占位的“水闸之后”“龙蛇·倒下”“裂痕”设好开门变量（门真的打开）；打败最终 Boss（boss_final）接真相、泥板「名字」、结局选项；
/// “醒来”显示泥板「星」，“回去睡”重开。全程零报错。
/// </summary>
public partial class NarrativeStoryTest : NarrativeFlowBase
{
    protected override string SuiteName => "narrative_story";

    protected override async Task RunChecks()
    {
        Listen();
        // 这里只测剧情：每进一个房间就让里面的小怪停下来，免得打到人（死了会被送回存档点）
        Events.Instance.RoomEntered += OnRoomEntered;
        try
        {
            int errorBase = Errors.Count;
            int narrativeErrors = NarrativeLog.ErrorCount;
            bool started = await EnterMainGame(StartMode.NewGame);
            BindNarrative();
            await WaitSettled();
            Check(started && Narr != null && Interactor != null, "正式入口开新游戏");
            if (Narr == null || Interactor == null) return;

            await MapTwo();
            await MapThree();
            await MapFour();

            Check(Errors.Count == errorBase && NarrativeLog.ErrorCount == narrativeErrors,
                "全程零报错" + (Errors.Count > errorBase ? "：" + string.Join(" | ", Errors.Snapshot().Skip(errorBase).Take(5)) : ""));
        }
        finally
        {
            Events.Instance.RoomEntered -= OnRoomEntered;
            Unlisten();
        }
    }

    // ---------- 工具 ----------

    private string Snap()
    {
        if (Narr.Tablet.IsOpen) return $"泥板「{Narr.Tablet.CurrentTitle}」";
        if (Narr.Choice.IsOpen) return "选项";
        string cg = Narr.Cg.IsShowing ? $"[{Narr.Cg.CurrentId}]" : "";
        var anim = Narr.Cg.Animated;
        if (anim != null && GodotObject.IsInstanceValid(anim) && anim.Playing)   // 动画 CG：记它的字幕（没有字幕的时候不记）
            return anim.ShownIndex < 0 ? null : $"{cg}{(anim.Who.Text == "" ? "旁白" : anim.Who.Text)}：{anim.Line.Text}";
        return $"{cg}{(Narr.Dialog.NameVisible ? Narr.Dialog.CurrentName : "旁白")}：{Narr.Dialog.CurrentText}";
    }

    private bool AnimatedCgPlaying => Narr.Cg.Animated != null && GodotObject.IsInstanceValid(Narr.Cg.Animated) && Narr.Cg.Animated.Playing;

    /// <summary>按 E 看完正在播的剧情，记下每一句（选项打开时停下）。动画 CG 播的时候不按键，一帧一帧记它的字幕，播完再接着按。</summary>
    private async Task<List<string>> Play(int maxTaps = 80, System.Action observe = null)
    {
        var log = new List<string>();
        void Note() { observe?.Invoke(); string s = Snap(); if (s != null && log.LastOrDefault() != s) log.Add(s); }
        int taps = 0;
        for (int guard = 0; guard < 20000 && Narr.MainActive; guard++)
        {
            if (AnimatedCgPlaying) { Note(); await Frames(1); continue; }
            if (Narr.Choice.IsOpen || taps >= maxTaps) break;
            await WaitUntil(() => ReadyForKey() || AnimatedCgPlaying, 300);
            if (!Narr.MainActive || Narr.Choice.IsOpen) break;
            if (AnimatedCgPlaying) continue;
            Note();
            await KeyTap(Key.E);
            await Frames(2);
            taps++;
        }
        if (!Narr.MainActive)
        {
            await WaitUntil(() => !PauseService.IsPaused, 60);
            await Frames(3);
        }
        return log;
    }

    private static string Show(List<string> log) => string.Join(" / ", log.Select(l => l.Length > 24 ? l[..24] + "…" : l));

    /// <summary>放到房间默认出生点；有自动触发的剧情就等它开始（字幕剧情等字幕出现）。</summary>
    private async Task Enter(string room)
    {
        await Teleport(room, SpawnPoint.DefaultId);
        FreezeEnemies(World.CurrentRoom);
        await WaitUntil(() => Narr.MainActive || Narr.Subtitle.IsShowing, 30);
    }

    private void OnRoomEntered(string roomId) { Callable.From(() => { if (World?.CurrentRoom != null) FreezeEnemies(World.CurrentRoom); }).CallDeferred(); }

    private static void FreezeEnemies(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is SonOfMud.Enemy.EnemyBody enemy) enemy.ProcessMode = ProcessModeEnum.Disabled;
            FreezeEnemies(child);
        }
    }

    private Node2D Obj(string name) => World.CurrentRoom.GetNodeOrNull<Node2D>("Objects/" + name);
    /// <summary>S2_03 的泥人都放在 Objects/Enemy 下面。</summary>
    private int EnemiesLeft() => World.CurrentRoom.GetNodeOrNull("Objects/Enemy")?.GetChildren().Count(n => !n.IsQueuedForDeletion()) ?? -1;

    /// <summary>站到闸门右边、面朝闸门，砍一刀。</summary>
    private async Task StrikeGate(SonOfMud.Narrative.World.FloodSluice flood)
    {
        ReleaseInputs();
        BodyFeet.PlaceFeetAt(Player, flood.ToGlobal(new Vector2(flood.GateRight + 40f, flood.GateBottom - 2f)));
        Player.Velocity = Vector2.Zero;
        Player.Facing = -1f;
        await Frames(10);
        await Tap(PlayerActions.Left);
        await Frames(4);
        await Tap(PlayerActions.Attack);
        await Frames(30);
    }

    /// <summary>走到物件旁边出现 prompt 提示，按 E，等剧情或泥板开始。走过头（超过物件 64 像素）就停，不会走出房间。</summary>
    private async Task<bool> Use(string node, string prompt)
    {
        Node2D target = Obj(node);
        if (target == null) return false;
        float x = target.GlobalPosition.X;
        bool right = x >= Player.GlobalPosition.X;
        StringName dir = right ? PlayerActions.Right : PlayerActions.Left;
        bool Passed() => right ? Player.GlobalPosition.X > x + 64f : Player.GlobalPosition.X < x - 64f;
        if (Interactor.CurrentPrompt != prompt) await HoldUntil(dir, () => Interactor.CurrentPrompt == prompt || Passed(), 400);
        await WaitUntil(() => Mathf.Abs(Player.Velocity.X) < 1f, 60);
        if (Interactor.CurrentPrompt != prompt) await HoldUntil(right ? PlayerActions.Left : PlayerActions.Right, () => Interactor.CurrentPrompt == prompt, 60);
        await Frames(2);
        if (Interactor.CurrentPrompt != prompt)
        {
            GD.Print($"    走不到 {node}：提示“{Interactor.CurrentPrompt}”，玩家 {Player.GlobalPosition}，物件 {target.GlobalPosition}，可见 {target.Visible}");
            return false;
        }
        await KeyTap(Key.E);
        return await WaitUntil(() => Narr.MainActive || Narr.Tablet.IsOpen, 60);
    }

    private static bool Flag(string key) => GameSession.Progress.Flag(key);
    private bool GateOpen(string target) => World.CurrentRoom.GetNodeOrNull<GateBarrier>("Objects/GateTo" + target)?.IsOpen == true;

    // ---------- 地图二 ----------

    private async Task MapTwo()
    {
        await Enter("S2_01");
        string label = Narr.MainLabel;
        List<string> worksite = await Play();
        Check(label == "工地入口" && worksite.FirstOrDefault() == "泥人：祂睡在泥里。祂会醒来。祂会来看我们。" && worksite.LastOrDefault() == "穆尔图库尔：……是，太吵了。",
            $"S2_01 走进工地入口自动播（{Show(worksite)}）");

        await Enter("S2_02");
        bool mural = await Use("Story_Mural", "查看壁画");
        List<string> muralLog = await Play();
        Check(mural && muralLog.FirstOrDefault()?.StartsWith("泥板「") == true && muralLog.LastOrDefault() == "穆尔图库尔：是父亲。是父亲劈开了她。",
            $"S2_02 按 E 查看壁画：先显示铭文，再“是父亲。是父亲劈开了她。”（{Show(muralLog)}）");
        bool smile = await Use("Tablet_smile", "拾取泥板");
        Check(smile && Narr.Tablet.CurrentTitle == "笑容" && Narr.Tablet.CurrentText.Contains("那是祂第一次为我笑"), $"S2_02 泥板「笑容」（{Narr.Tablet.CurrentText}）");
        await Play(5);

        await Enter("S2_03");
        bool bark = await WaitUntil(() => Narr.Subtitle.IsShowing, 60);
        Check(bark && Narr.Subtitle.CurrentText == "打开它！他们太吵了。" && !PauseService.IsPaused, $"S2_03 走进水闸：字幕“打开它！他们太吵了。”，不暂停（{Narr.Subtitle.CurrentText}）");
        await WaitUntil(() => !Narr.Bark.IsPlaying && !Narr.Subtitle.IsShowing, 400);
        Check(!GateOpen("S2_04") && !Obj("Tablet_after_flood").Visible, "S2_03 水闸没开：通往 S2_04 的门关着，泥板「洪水之后」还没出现");
        var flood = Obj("FloodSluice") as SonOfMud.Narrative.World.FloodSluice;
        int enemies = EnemiesLeft();
        Check(flood != null && flood.State == "Idle" && enemies > 3 && flood.VictimsStanding == enemies && Obj("Story_SluiceOpen") == null,
            $"S2_03 水闸演出就位：还没开闸，Objects/Enemy 下面的 {enemies} 个泥人都算会被淹（{flood?.State}，{flood?.VictimsStanding}），没有按 E 钻闸缝的点");
        // 水闸在右上平台：从 S2_04 那边的出生点过去
        await Teleport("S2_03", "From_S2_04");
        FreezeEnemies(World.CurrentRoom);
        flood = Obj("FloodSluice") as SonOfMud.Narrative.World.FloodSluice;
        // 切形态要先学会（打赢守坑人）；这里直接给上
        GameSession.Progress.Unlock(FormUnlockRule.Ability);
        if (Player.Forms.Form != SonOfMud.Player.FormController.Mud) { await Tap(PlayerActions.SwitchForm); await Frames(10); }
        int toasts = 0;
        void OnToast(string text) { if (text == flood?.WrongFormText) toasts++; }
        Events.Instance.MessageRequested += OnToast;
        await StrikeGate(flood);
        Check(flood != null && flood.Strikes >= 1 && toasts == 1 && flood.State == "Idle" && !Narr.MainActive,
            $"S2_03 泥形态砍闸门：砍中了（{flood?.Strikes} 次）但打不开，提示条提醒换水形态（{toasts} 次）");
        await Tap(PlayerActions.SwitchForm);
        await Frames(20);
        bool water = Player.Forms.Form == SonOfMud.Player.FormController.Water;
        await StrikeGate(flood);
        Events.Instance.MessageRequested -= OnToast;
        bool sluice = water && Narr.MainActive && Narr.MainLabel == "水闸之后";
        bool playing = sluice && flood != null && await WaitUntil(() => flood.Playing, 30);
        bool visible = playing && Player.Animator?.Sprite?.Visible == true;
        bool flooded = playing && await WaitUntil(() => flood.State == "Flooded", 1200);
        float level = flood?.Level ?? 0f;
        bool drowned = flooded && flood.VictimsStanding == 0 && await WaitUntil(() => EnemiesLeft() == 0, 10);
        Check(flooded && visible && Mathf.Abs(level - flood.SurfaceY) < 1f && drowned && !Flag("flood_done"),
            $"S2_03 按 Shift 换水形态再砍闸门：闸门抬起放水，主角原地不动（没换替身），水涨到 {flood?.SurfaceY}（实际 {level}），{enemies} 个泥人都散成土、不在了，还没设 flood_done");
        List<string> quiet = new();
        bool receding = flood != null && await AdvanceUntil(() => flood.State == "Receding", 30, () => { string s = Snap(); if (quiet.LastOrDefault() != s) quiet.Add(s); });
        bool boxHidden = receding && !Narr.Dialog.IsOpen && !Narr.Dialog.PortraitVisible;
        Check(receding && boxHidden && flood.Level < flood.LowY - 100f,
            $"S2_03 “……安静了。”之后退水：对话框和立绘收起来，不挡画面（{flood?.State}，对话框开着 {Narr.Dialog.IsOpen}）");
        quiet.AddRange(await Play(200));
        bool done = flood != null && await WaitUntil(() => flood.State == "Done" && !Narr.MainActive, 600);
        Check(sluice && done && quiet.Contains("穆尔图库尔：……安静了。") && Flag("flood_done") && GateOpen("S2_04") && Obj("Tablet_after_flood").Visible
              && flood.Level >= flood.LowY - 1f && flood.DoorOpen01 >= 1f && Player.Animator?.Sprite?.Visible == true && Player.GetViewport().GetCamera2D() is SonOfMud.Camera.RoomCamera,
            $"S2_03 开闸后“……安静了。”，退水：flood_done 成立，门打开，泥板「洪水之后」出现，主角露出来、镜头交还房间镜头（{Show(quiet)}）");
        await Teleport("S2_03", "From_S2_04");
        await Frames(3);
        var again = Obj("FloodSluice") as SonOfMud.Narrative.World.FloodSluice;
        Check(again != null && again.State == "Done" && again.GateOpen01 >= 1f && again.DoorOpen01 >= 1f && again.Level >= again.LowY - 1f
              && EnemiesLeft() == 0 && again.StrikeBox?.Receiving == false && GateOpen("S2_04"),
            $"S2_03 再进房间：直接是退水后的样子（闸开着、没有水、泥人不在、闸门不再受击、门开着）（{again?.State}）");

        await Enter("S2_04");
        Check(!Obj("Story_Tamtu").Visible && !GateOpen("S2_06"), "S2_04 龙蛇倒下之前：塔姆图雕像还没出现，通往 S2_06 的门关着");
        // 龙蛇泥人是真的 Boss 了（战斗细节见 tests/enemy/DragonFlowTest）：这里直接把它打到 0 血，看倒下后的剧情
        var boss = Obj("Dragon") as SonOfMud.Enemy.Bosses.Dragon.DragonBoss;
        bool dragon = boss != null && Obj("Story_DragonFall") == null;
        if (boss != null)
        {
            boss.ProcessMode = ProcessModeEnum.Inherit;
            boss.HurtBox.Receive(new SonOfMud.Combat.Hit { AttackId = "story_test_dragon", Damage = 9999f, SourcePosition = Player.GlobalPosition, Source = Player });
            dragon &= await WaitUntil(() => Narr.MainActive && Narr.MainLabel == "龙蛇·倒下", 180);
        }
        List<string> fall = await Play();
        Check(dragon && fall.FirstOrDefault() == "泥人：祂……爱过我们……" && fall.Count == 4 && Flag("boss_dragon") && GateOpen("S2_06") && Obj("Story_Tamtu").Visible && !boss.Visible,
            $"S2_04 打倒龙蛇泥人（按 E 的占位已去掉）：龙蛇消失，四句对话，boss_dragon 成立，门打开，塔姆图雕像出现（{Show(fall)}）");
        bool tamtu = await Use("Story_Tamtu", "触碰雕像");
        List<string> sea = await Play();
        // CG3「海中之战」是动画 CG：台词在动画字幕里（第一句旁白拆成三条，共 7 条）
        Check(tamtu && sea.Count(l => l.StartsWith("[sea_war]")) == 7 && sea.Contains("[sea_war]旁白：她从很远的地方一直一直凝视着他。")
              && sea.Contains("[sea_war]塔姆图：这血，很久以前，是从我身上流出去的；这泥，不久之前，是从我的地底取出来的。")
              && !Narr.Cg.IsShowing && Obj("Tablet_destiny").Visible,
            $"S2_04 触碰塔姆图雕像：CG3「海中之战」动画（7 条字幕），播完 CG 关掉，泥板「命运石板」出现（{Show(sea)}）");

        await Enter("S2_05");
        bool meteor = await Use("Story_Meteor", "触碰雕像");
        // CG4「流星」是动画 CG：台词在动画字幕里，从头播到尾、不用按键（细节见 AnimatedCgTest）
        bool animated = await WaitUntil(() => Narr.Cg.Animated != null, 120);
        double length = Narr.Cg.Animated?.Duration ?? 0;
        bool dialog = false;
        bool ended = await WaitUntil(() => { dialog |= Narr.Dialog.IsOpen; return !Narr.MainActive; }, (int)((length + 10) * 60));
        await WaitUntil(() => !PauseService.IsPaused, 60);
        await Frames(3);
        Check(meteor && animated && length > 30 && ended && !dialog,
            $"S2_05 触碰流星雕像：CG4「流星」动画从头播到尾（{length:0.0} 秒），不出对话框，播完自动结束");
    }

    // ---------- 地图三 ----------

    private async Task MapThree()
    {
        await Enter("S3_01");
        List<string> gate = await Play();
        Check(gate.SequenceEqual(new[] { "？？？：母神的守卫。杀了他们！", "穆尔图库尔：……是，父亲。" }), $"S3_01 走进城门自动播（{Show(gate)}）");

        await Enter("S3_02");
        bool relief = await Use("Story_Relief", "查看浮雕");
        List<string> reliefLog = await Play();
        Check(relief && reliefLog.SequenceEqual(new[] { "泥板「浮雕铭文」" }), $"S3_02 按 E 查看浮雕铭文（{Show(reliefLog)}）");

        await Enter("S3_03");
        var igiArt = Obj("Npc_Igi")?.GetNodeOrNull<SonOfMud.Narrative.World.NpcArt>("Art");
        Check(igiArt?.Sprite != null && igiArt.Current == "idle" && igiArt.FacingLeft && Obj("Npc_Igi").GetNodeOrNull<CanvasItem>("Placeholder")?.Visible == false &&
              igiArt.Sprite.SpriteFrames.HasAnimation("walk") && igiArt.Sprite.SpriteFrames.HasAnimation("show_liver"),
            "S3_03 伊吉换成序列帧：待机、朝左，占位色块藏起来；走路、出示泥肝的动画都在");
        bool igi = await Use("Npc_Igi", "交谈");
        // 第一次对话写下 talked.igi 时，跟着主角的伊吉（main_game 的 Igi）接替房间里的伊吉，「出示泥肝」由它播
        var follower = GetTree().CurrentScene.GetNodeOrNull<SonOfMud.Narrative.World.Companion>("Igi");
        string liverAnim = "";
        List<string> meet = await Play(observe: () => { if (Narr.Dialog.CurrentText.StartsWith("神的心意") && liverAnim == "") liverAnim = follower?.Art?.Current ?? "没有跟随的伊吉"; });
        Check(liverAnim == "show_liver", $"S3_03 肝占卜时伊吉出示泥肝（跟随的伊吉播 {liverAnim}）");
        Check(igi && meet.Contains("伊吉：我是伊吉，祂的伽拉。") && meet.LastOrDefault() == "穆尔图库尔：塔姆图？" && Flag("talked.igi"),
            $"S3_03 和伊吉对话：神殿相遇接肝占卜，talked.igi 成立（{meet.Count} 句）");
        // 跟随期间房间里的伊吉藏起、不能再按 E（再和他说话播肝占卜，要等裂痕读完、他回到神殿以后，见 narrative_companion）
        Check(!Obj("Npc_Igi").Visible && follower != null && follower.Current == SonOfMud.Narrative.World.Companion.Mode.Following && Interactor.CurrentPrompt != "交谈",
            $"S3_03 说完话以后：伊吉跟着主角，房间里的伊吉藏起，不再有“交谈”提示（提示“{Interactor.CurrentPrompt}”）");

        // 肝占卜：三个街区各一个征兆，伊吉提问；先答错一次（再问一次），再答对
        Check(Obj("Tablet_hoped_world") == null, "S3_04 地上没有泥板「期望的世界」（答对肝占卜后由剧情显示）");
        await Enter("S3_04");
        List<string> world = await Divine("Story_Omen1", wrong: 0, right: 1, "S3_04 第一街区", "神看见的是什么？");
        Check(world.Contains("泥板「期望的世界」") && world.LastOrDefault() == "？？？：我的神子，我的冠军。" && Flag("liver.1") && !Obj("Story_Omen1").Visible,
            $"S3_04 第一街区答对“两条河”：泥板「期望的世界」→ 穆尔图库尔两句 → “我的神子，我的冠军。”，征兆消失（{Show(world)}）");

        await Enter("S3_06");
        Check(!GateOpen("S3_07") && !Obj("Story_Crack").Visible, "S3_06 三块没读完：“让伊吉读泥肝”还没出现，通往 S3_07 的门关着");

        await Enter("S3_05");
        Check(Obj("Tablet_too_soft") == null, "S3_05 地上没有泥板「他们太软了」");
        List<string> mud = await Divine("Story_Omen2", wrong: 0, right: 2, "S3_05 第二街区", "手里捧着的是什么？");
        Check(mud.Contains("[clay]齐：……齐。") && mud.Contains("泥板「他们太软了」") && Flag("liver.2") && !Narr.Cg.IsShowing,
            $"S3_05 第二街区答对“泥”：CG5「泥」→ 泥板「他们太软了」（{mud.Count} 段）");

        await Enter("S3_06");
        List<string> curse = await Divine("Story_Omen3", wrong: 2, right: 1, "S3_06 第三街区", "七道痕，说的是什么？");
        Check(curse.Contains("泥板「诅咒」") && Flag("liver.3") && Obj("Story_Crack").Visible, $"S3_06 第三街区答对“七个夜晚”：泥板「诅咒」，“让伊吉读泥肝”出现（{Show(curse)}）");
        bool crack = await Use("Story_Crack", "让伊吉读泥肝");
        List<string> found = await Play();
        Check(crack && found.LastOrDefault() == "穆尔图库尔：父亲在找我！我就在这里。" && Flag("districts_done") && GateOpen("S3_07"),
            "S3_06 三块都读出后“让伊吉读泥肝”：伊吉读出裂痕，districts_done 成立，门打开");

        await Enter("S3_08");
        List<string> ascend = await Play();
        Check(ascend.FirstOrDefault() == "伊吉：祂在跟谁说话？" && ascend.LastOrDefault() == "？？？：我的儿子！上来。我在上面等你。", $"S3_08 走到登塔入口自动播（{Show(ascend)}）");
    }

    /// <summary>选第 index 个选项（从 0 数，真实按键：按下 index 次再按 E）。</summary>
    private async Task Choose(int index)
    {
        await WaitUntil(() => Narr.Choice.IsOpen, 300);
        for (int i = 0; i < index; i++) await Tap(PlayerActions.Down);
        await KeyTap(Key.E);
        await Frames(2);
    }

    /// <summary>按 E 查看征兆：伊吉提问 → 先选错（伊吉说“……不是这样读的。”再问一次）→ 再选对 → 播完。返回选对之后播的内容。</summary>
    private async Task<List<string>> Divine(string omen, int wrong, int right, string where, string question)
    {
        bool used = await Use(omen, "查看征兆");
        List<string> asked = await Play();
        Check(used && Narr.Choice.IsOpen && Narr.Dialog.CurrentName == "伊吉" && Narr.Dialog.CurrentText.EndsWith(question),
            $"{where}：按 E 查看征兆，伊吉问“{question}”，出现选项（{Narr.Dialog.CurrentText}）");
        await Choose(wrong);
        List<string> retry = await Play();
        Check(retry.FirstOrDefault() == "伊吉：……不是这样读的。" && Narr.Choice.IsOpen, $"{where}：选错 → 伊吉“……不是这样读的。”，再问一次（{Show(retry)}）");
        await Choose(right);
        return await Play(120);
    }

    // ---------- 地图四 ----------

    private async Task MapFour()
    {
        await Enter("S4_02");
        string label = Narr.MainLabel;
        List<string> gates = await Play();
        Check(label == "七道门" && gates.LastOrDefault() == "旁白：第一道门前，他摘下了头上的角冠。", $"S4_02 落进七道门自动播（{Show(gates)}）");
        await Teleport("S4_02", SpawnPoint.DefaultId);
        Check(!Narr.MainActive, "S4_02 再进来不重播（只播一次）");

        await Enter("S4_11");
        List<string> summit = await Play();
        Check(summit.LastOrDefault() == "？？？：你来拯救我了，又一次，我的儿子。", $"S4_11 走进终末之室自动播（{Show(summit)}）");
        Check(Obj("Tablet_name") == null && Obj("Tablet_star") == null, "S4_11 地上没有泥板「名字」「星」（改由结局剧情显示）");
        // 最终 Boss 的战斗由 enemy 套件的 final_boss_flow 真打；这里只测剧情：写 boss_final（Boss 认的「设变量代替打 Boss」），
        // 伊姆杜退场并接上「最终Boss」这段剧情。
        Check(Obj("Story_FinalBoss") == null && Obj("Tammuz") != null && Obj("Imdugud") != null, "S4_11 按 E 的占位已经换成真正的 Boss（塔姆图、伊姆杜）");
        GameSession.Progress.SetVar("boss_final", true);
        bool boss = await WaitUntil(() => Narr.MainActive && Narr.MainLabel == "最终Boss", 60);
        List<string> truth = await Play(120);
        // CG6–8 是动画 CG：台词是动画里的字幕（5 + 5 + 3 句），一张接一张从头播到尾
        int Lines(string id) => truth.Count(l => l.StartsWith($"[{id}]"));
        Check(boss && truth.FirstOrDefault() == "穆尔图库尔：我的儿子……"
              && truth.Contains("[patricide]旁白：他的刀刺进父亲的心脏。父亲反抗了，但命运已经从祂手里滑落。") && truth.Contains("[patricide]伊姆杜：我的儿子。")
              && Lines("patricide") == 5 && Lines("third_world") == 5 && truth.Contains("[third_world]穆尔图库尔：我创造了第三个世界。")
              && Lines("slumber") == 3 && truth.Contains("[slumber]穆尔图库尔：我以为，又是他的手。") && truth.Contains("泥板「名字」") && Narr.Choice.IsOpen,
            $"S4_11 打败最终 Boss（boss_final）：接上剧情，？？？改名为穆尔图库尔，CG6–8 动画字幕（{Lines("patricide")}/{Lines("third_world")}/{Lines("slumber")} 句），泥板「名字」，停在结局选项（{Show(truth)}）");
        await KeyTap(Key.E);
        List<string> wake = await Play();
        Check(wake.FirstOrDefault() == "穆尔图库尔：父亲？" && wake.Contains("泥板「星𒀭」") && !Narr.MainActive, $"结局选“醒来”：“父亲？”……，泥板「星」（{Show(wake)}）");

        int restarts = Restarts;
        Request("h_tower", "结局");
        await WaitUntil(() => Narr.Choice.IsOpen, 60);
        await Tap(PlayerActions.Down);
        await KeyTap(Key.E);
        await AdvanceUntil(() => Restarts > restarts || !Narr.MainActive, 20);
        Check(Restarts == restarts + 1, "结局选“回去睡”：“——我的儿子，醒来。”之后重开");
    }
}
