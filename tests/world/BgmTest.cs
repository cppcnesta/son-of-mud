using System.Linq;
using System.Threading.Tasks;
using Godot;
using SonOfMud.Core;
using SonOfMud.Narrative;
using SonOfMud.Narrative.Data;
using SonOfMud.World;

/// <summary>
/// BGM（从正式入口 main_game.tscn 开新游戏），按作曲给的安排：
/// 主页面 maintheme；地图一 wandering alone；地图二 maintheme；地图三 tuning；地图四 wandering alone；最终 Boss lastfight；
/// CG1、CG3 用 cg1，CG2、CG4 用 cg2，CG5 用 cg5，CG6 用 cg6，CG7、CG8 共用 cg7&8。守坑人、龙蛇不换曲子。
/// ① 表和数据：地图曲子、Boss 战曲、主页面曲子都循环；每张 CG 的配乐对得上；cg6、cg7&8 按动画长度做的，不循环。
/// ② 地图：开局放地图一的曲子，同一地图里换房间不从头放；换地图交叉淡入淡出；地图一、四同一首。
/// ③ CG 配乐：显示 CG 时换成配乐，CG 期间换房间也不换回去；[CG 无] 关掉后回到地图曲子；CG7 → CG8 同一首接着放不从头；没配乐的 CG（黑屏）不换。
/// ④ Boss 战曲：最终 Boss 开战换 lastfight（第二阶段再开战不从头），打赢回到地图曲子；开战后换房间（死了重生）也回到地图曲子；守坑人开战不换。
/// </summary>
public partial class BgmTest : FlowTestBase
{
    protected override string SuiteName => "bgm";

    private const string Dir = "res://assets/audio/bgm/";
    private BgmPlayer Music => MainGame?.GetNodeOrNull<BgmPlayer>("Music");

    protected override async Task RunChecks()
    {
        DataChecks();

        bool started = await EnterMainGame(StartMode.NewGame);
        await WaitSettled();
        BgmPlayer music = Music;
        Check(started && music != null && music.Table != null, "main_game.tscn 里有 Music（BGM 播放器）和 BGM 表");
        if (music == null) return;
        BgmTable table = music.Table;
        AudioStream wander = table.StreamFor("S1"), theme = table.StreamFor("S2"), tuning = table.StreamFor("S3");

        // ② 地图
        await Frames(80);
        Check(music.CurrentRegion == "S1" && music.IsPlaying(wander), $"开局在地图一：放 wandering alone（{music.CurrentRegion}）");
        int starts = music.StartCount;
        World.LoadRoomImmediate("S1_02", "Default");
        await Frames(20);
        World.LoadRoomImmediate("S1_04", "Default");
        await Frames(20);
        Check(music.IsPlaying(wander) && music.StartCount == starts, $"地图一里换两个房间：没有从头放（开始次数 {starts} → {music.StartCount}）");

        World.LoadRoomImmediate("S2_01", "Default");
        await Frames(90);
        Check(music.CurrentRegion == "S2" && music.IsPlaying(theme) && music.StartCount == starts + 1 && PlayingCount(music) == 1,
            $"进地图二：换成 maintheme，淡出后只剩这一首在放（同时在放 {PlayingCount(music)} 首）");

        // ③ CG 配乐
        var narr = MainGame.GetNodeOrNull<NarrativeDirector>("NarrativeLayer");
        var rooms = new System.Collections.Generic.List<string>();
        void OnRoom(string id) => rooms.Add(id);
        Events.Instance.RoomEntered += OnRoom;
        Check(narr?.Cg != null, "剧情层有 CG 层");
        if (narr?.Cg != null)
        {
            CgData reshape = Cg("reshape"), black = Cg("black"), third = Cg("third_world"), slumber = Cg("slumber");
            narr.Cg.Show(reshape, 0.2f);
            await Frames(90);
            Check(music.CueKind == MusicCue.Cg && music.IsPlaying(reshape.Music) && PlayingCount(music) == 1,
                "显示 CG2「重塑」：地图曲子淡出，换成 cg2");
            World.LoadRoomImmediate("S2_01", "Default");
            await Frames(30);
            Check(music.IsPlaying(reshape.Music), "CG 还在时换房间（重进 S2_01）：还是 CG 配乐");
            narr.Cg.Hide(0.2f);
            await Frames(90);
            Check(music.CueKind == "" && music.IsPlaying(theme) && PlayingCount(music) == 1, "[CG 无] 关掉 CG：回到地图二的 maintheme");

            narr.Cg.Show(black, 0f);
            await Frames(30);
            Check(music.IsPlaying(theme) && music.CueKind == "", "没配乐的 CG（黑屏）：不换曲子");
            narr.Cg.Hide(0f);

            narr.Cg.ShowAnimated(third, 0f);
            await Frames(60);
            int before = music.StartCount;
            bool thirdOk = music.IsPlaying(third.Music);
            narr.Cg.ShowAnimated(slumber, 0f);
            await Frames(60);
            Check(thirdOk && music.IsPlaying(slumber.Music) && music.StartCount == before,
                $"动画 CG7 → CG8：cg7&8 接着放，没有从头（开始次数 {before} → {music.StartCount}）");
            narr.Cg.Hide(0f);
            await Frames(90);
            // 中途主角可能被 S2_01 的敌人打死、重生回地图一，所以按主角现在所在的地图核对
            Check(music.CueKind == "" && music.IsPlaying(table.StreamFor(music.Region)) && PlayingCount(music) == 1,
                $"CG8 关掉：回到主角所在地图的曲子（地图 {music.Region}，在放 {PlayingCount(music)} 首，CG 期间进过 {string.Join("、", rooms)}）");
            Events.Instance.RoomEntered -= OnRoom;
        }

        World.LoadRoomImmediate("S3_01", "Default");
        await Frames(90);
        Check(music.CurrentRegion == "S3" && music.IsPlaying(tuning) && PlayingCount(music) == 1, "进地图三：换成 tuning");
        World.LoadRoomImmediate("S4_01", "Default");
        await Frames(90);
        Check(music.CurrentRegion == "S4" && music.IsPlaying(wander) && PlayingCount(music) == 1, "进地图四：换回 wandering alone");

        // ④ Boss 战曲
        AudioStream fight = table.BossStreamFor("final");
        Events.Instance.EmitSignal(Events.SignalName.BossEncounterStarted, new StringName("keeper"), "守坑人", 100);
        await Frames(30);
        Check(music.IsPlaying(wander) && music.CueKind == "", "守坑人开战：不换曲子");
        Events.Instance.EmitSignal(Events.SignalName.BossEncounterStarted, new StringName("final"), "塔姆图", 100);
        await Frames(90);
        int fightStarts = music.StartCount;
        Check(music.CueKind == MusicCue.Boss && music.IsPlaying(fight) && PlayingCount(music) == 1, "最终 Boss 开战：换成 lastfight");
        Events.Instance.EmitSignal(Events.SignalName.BossEncounterStarted, new StringName("final"), "伊姆杜", 100);
        await Frames(30);
        Check(music.IsPlaying(fight) && music.StartCount == fightStarts, "第二阶段开战：lastfight 接着放，不从头");
        Events.Instance.EmitSignal(Events.SignalName.BossDefeated, new StringName("final"), Vector2.Zero);
        await Frames(90);
        Check(music.CueKind == "" && music.IsPlaying(wander) && PlayingCount(music) == 1, "打赢最终 Boss：回到地图四的曲子");
        Events.Instance.EmitSignal(Events.SignalName.BossEncounterStarted, new StringName("final"), "塔姆图", 100);
        await Frames(30);
        World.LoadRoomImmediate("S4_01", "Default");
        await Frames(90);
        Check(music.CueKind == "" && music.IsPlaying(wander) && PlayingCount(music) == 1, "开战后换房间（死了重生）：回到地图曲子");
    }

    // ① 表和数据
    private void DataChecks()
    {
        var table = GD.Load<BgmTable>(BgmTable.DefaultPath);
        bool tableOk = table != null && Is(table.StreamFor("S1"), "bgm_wandering_alone") && Is(table.StreamFor("S2"), "bgm_maintheme")
                       && Is(table.StreamFor("S3"), "bgm_tuning") && Is(table.StreamFor("S4"), "bgm_wandering_alone")
                       && Is(table.BossStreamFor("final"), "bgm_lastfight") && table.BossStreamFor("keeper") == null && table.BossStreamFor("dragon") == null;
        bool loops = table != null && new[] { "S1", "S2", "S3", "S4" }.Select(table.StreamFor).Append(table.BossStreamFor("final")).All(Loops);
        Check(tableOk && loops, "BGM 表：地图一 wandering alone、二 maintheme、三 tuning、四 wandering alone，最终 Boss lastfight，都循环；守坑人、龙蛇没有");

        var title = GD.Load<PackedScene>("res://assets/scenes/ui/title_menu.tscn")?.Instantiate();
        var player = title?.GetNodeOrNull<AudioStreamPlayer>("Music");
        Check(player != null && Is(player.Stream, "bgm_maintheme") && Loops(player.Stream) && player.Autoplay && player.Bus == AudioSettings.MusicBus,
            "主页面：Music 节点自动放 maintheme，循环，走音乐音量");
        title?.Free();

        (string cg, string track, bool loop)[] plan =
        {
            ("seven_nights", "bgm_cg1", true), ("reshape", "bgm_cg2", true), ("sea_war", "bgm_cg1", true), ("meteor", "bgm_cg2", true),
            ("clay", "bgm_cg5", true), ("patricide", "bgm_cg6", false), ("third_world", "bgm_cg7_8", false), ("slumber", "bgm_cg7_8", false),
        };
        var wrong = plan.Where(p => { CgData d = Cg(p.cg); return d == null || !Is(d.Music, p.track) || Loops(d.Music) != p.loop; })
            .Select(p => p.cg).ToList();
        Check(wrong.Count == 0 && Cg("black")?.Music == null,
            $"CG 配乐：CG1、3 cg1，CG2、4 cg2，CG5 cg5（这三首循环），CG6 cg6，CG7、8 cg7&8（不循环）；黑屏没有（不对的：{string.Join("、", wrong)}）");
    }

    private static CgData Cg(string id) => GD.Load<CgData>($"res://assets/data/narrative/cg/cg_{id}.tres");
    private static bool Is(AudioStream stream, string name) => stream?.ResourcePath == Dir + name + ".wav";
    private static bool Loops(AudioStream stream) => stream is AudioStreamWav { LoopMode: AudioStreamWav.LoopModeEnum.Forward };

    private static int PlayingCount(BgmPlayer music) =>
        music.GetChildren().OfType<AudioStreamPlayer>().Count(p => p.Playing);
}
