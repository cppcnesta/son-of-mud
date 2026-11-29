using System.Linq;
using System.Threading.Tasks;
using Godot;
using SonOfMud.Core;
using SonOfMud.Narrative;
using SonOfMud.Narrative.World;
using SonOfMud.World;

/// <summary>
/// 打赢守坑人以后的地图一（从正式入口开新游戏，boss_keeper 直接设上，不打 Boss；打 Boss 本身见 keeper_flow）：
/// ① 打赢之前：S1_04 的条件图片 Front02、S1_05 的 Far01 都看不见，两间的条件地形都没出现，老人不在。
/// ② boss_keeper 变成 true：Far01 显示，条件地形出现（物理查询碰得到），瓦片本身不画；新手引导排上「新路」提示。
/// ③ 老人：祈祷泥人的待机动画，没有占位色块，房间里没有躺着的泥人；按 E 对话，说完播死亡动画，然后消失、不能再交谈。
/// ④ 回到 S1_04：Front02 显示，条件地形出现但看不见。
/// ⑤ 血：S1_02 血池、S1_07 血河各有一份只画血的「BloodFront」盖在主角前面（z 比主角高，S1_07 裁到地面以上半个身子），
///    原图层也在流动；主角站在血里时截图存到 tests/output/blood_S1_02.png、blood_S1_07.png（人看效果用）。
/// </summary>
public partial class KeeperAftermathTest : EnemyFlowBase
{
    protected override string SuiteName => "keeper_aftermath";

    private Node2D Room => World.CurrentRoom as Node2D;
    private CanvasItem Art(string path) => Room?.GetNodeOrNull<CanvasItem>(path);
    private ConditionalTerrain Terrain => Room?.GetNodeOrNull<ConditionalTerrain>(ConditionalTerrain.NodeName);
    private NpcTalk Npc => Room?.GetNodeOrNull<NpcTalk>("Objects/Npc_Keeper");

    private bool TerrainSolidButHidden()
    {
        ConditionalTerrain t = Terrain;
        if (t == null || !t.IsShown || t.Visible || !t.CollisionEnabled) return false;
        var cells = t.GetUsedCells();
        if (cells.Count == 0) return false;
        Vector2 at = t.ToGlobal(t.MapToLocal(cells[cells.Count / 2]));
        var query = new PhysicsPointQueryParameters2D { Position = at, CollideWithBodies = true, CollisionMask = uint.MaxValue };
        return t.GetWorld2D().DirectSpaceState.IntersectPoint(query).Any(hit => (GodotObject)hit["collider"] == t);
    }

    protected override async Task RunChecks()
    {
        bool started = await EnterMainGame(StartMode.NewGame);
        BindNarrative();
        await WaitSettled();
        Check(started && Player != null, "新游戏：从正式入口开局");
        if (Player == null) return;

        // ① 打赢之前
        await Teleport("S1_04", "From_S1_05");
        Check(Art("Background/Front/Front02") is { Visible: false } && Terrain is { IsShown: false, Visible: false },
            "打赢之前：S1_04 的 Front02 看不见，条件地形没出现");
        await Teleport("S1_05", SpawnPoint.DefaultId);
        Check(Art("Background/Far/Far01") is { Visible: false } && Terrain is { IsShown: false, Visible: false } && Npc is { Present: false },
            "打赢之前：S1_05 的 Far01 看不见，条件地形没出现，老人不在");
        Check(Room.GetNodeOrNull<CanvasItem>("Objects") is { Visible: true }, "S1_05 的 Objects 没被藏起来（守坑人、老人、小泥偶看得见）");

        // ② 打赢
        bool insideBefore = Terrain?.PlayerOverlaps() == true;
        GameSession.Progress.SetVar("boss_keeper", true);
        await Frames(4);
        Check(Art("Background/Far/Far01") is { Visible: true } && TerrainSolidButHidden() && Terrain.PlayerOverlaps() == false,
            $"boss_keeper 之后：Far01 显示，条件地形马上出现（碰得到），瓦片本身看不见（主角站在它里面 {insideBefore} 的话会被抬到上面）");
        await Frames(30);
        Check(Player.IsOnFloor() && !Terrain.PlayerOverlaps(), "主角站稳，没有卡在条件地形里");
        var toast = GetTree().Root.FindChild("Toast", true, false) as Label;
        GetViewport().GetTexture().GetImage()?.SavePng(ProjectSettings.GlobalizePath("res://tests/output/toast_unlock.png"));
        Check(toast is { Visible: true } && toast.Text == FormUnlockRule.UnlockText && toast.Modulate.A > 0.9f,
            $"boss_keeper 之后：提示条显示「{FormUnlockRule.UnlockText}」（实际「{toast?.Text}」，截图 tests/output/toast_unlock.png）");
        var pending = TutorialHints.PendingLabels();
        Check(pending.Contains("切换形态") && pending.Contains("新路") && pending.IndexOf("切换形态") < pending.IndexOf("新路"),
            "boss_keeper 之后：新手引导排上「切换形态」（按 Shift）和「新路」（回供桌那里往上爬）两条字幕提示，先说切换形态");

        // ③ 老人
        NpcTalk npc = Npc;
        var art = npc?.GetNodeOrNull<NpcArt>("Art");
        Check(npc is { Present: true, Visible: true } && art?.Sprite != null && art.Current == NpcArt.Idle
              && art.Sprite.SpriteFrames.GetFrameTexture(NpcArt.Idle, 0) is AtlasTexture idle && idle.Atlas.ResourcePath.Contains("spr_enemy_prayer_idle")
              && npc.GetNodeOrNull("Placeholder") == null,
            $"老人：祈祷泥人的待机动画（{art?.Current}），没有占位色块");
        Check(Room.GetChildren().Concat(Room.GetNodeOrNull("Objects")?.GetChildren() ?? new Godot.Collections.Array<Node>()).All(n => !n.Name.ToString().StartsWith("KeeperRemains")),
            "房间里没有躺着的泥人");
        if (npc == null || art?.Sprite == null) return;
        bool death = false;
        void Watch() { if (art.Current == NpcArt.Death) death = true; }
        art.Sprite.AnimationChanged += Watch;
        BodyFeet.PlaceFeetAt(Player, npc.GlobalPosition + new Vector2(-40f, -2f));
        Player.Velocity = Vector2.Zero;
        await Frames(10);
        await KeyTap(Key.E);
        await WaitUntil(() => Narr.MainActive, 30);
        bool talked = Narr.MainActive && Narr.MainLabel == "守坑人";
        bool done = await AdvanceUntil(() => !Narr.MainActive, 30);
        await WaitUntil(() => !PauseService.IsPaused, 120);
        art.Sprite.AnimationChanged -= Watch;
        Check(talked && done && death && GameSession.Progress.Flag("talked.keeper") && !npc.Present && !npc.Visible,
            $"按 E 和老人说话：说完播祈祷泥人的死亡动画（{death}），然后消失、不能再交谈");

        // 打赢以后从 S1_04 再进来：地面没有抬高，出生点、老人、小泥偶都在原来的地面上
        await Teleport("S1_04", "From_S1_05");
        await Teleport("S1_05", "From_S1_04");
        await Frames(20);
        Check(Terrain is { IsShown: true } && !Terrain.PlayerOverlaps() && Player.IsOnFloor(), "打赢以后从 S1_04 进 S1_05：站在原来的地面上，没有卡在条件地形里");
        var fig = Room.GetNodeOrNull<Node2D>("Objects/Collectible_clay_figurine");
        Check(fig != null && fig.Visible && !Terrain.GetUsedCells().Any(c => Terrain.ToGlobal(Terrain.MapToLocal(c)).DistanceTo(fig.GlobalPosition + new Vector2(0, -16)) < 16f),
            "小泥偶没有埋进条件地形");
        var spawnIn = Room.GetNodeOrNull<Node2D>("Spawns/From_S1_04");
        Check(spawnIn != null && Mathf.IsEqualApprox(spawnIn.Position.Y, 951f) && fig != null && Mathf.IsEqualApprox(fig.Position.Y, 952f) && Npc != null && Mathf.IsEqualApprox(Npc.Position.Y, 952f),
            $"S1_05 地面没有抬高：出生点、老人、小泥偶都在原来的地面上（{spawnIn?.Position.Y:0} / {Npc?.Position.Y:0} / {fig?.Position.Y:0}）");

        // ④ S1_04
        await Teleport("S1_04", "From_S1_05");
        // S1_04 的条件地形用的瓦片种类由场景决定（不一定是整块实心砖），这里只看它出现了、有碰撞、不画出来
        Check(Art("Background/Front/Front02") is { Visible: true } && Terrain is { IsShown: true, Visible: false, CollisionEnabled: true },
            "回到 S1_04：Front02 显示，条件地形出现（能往上爬到 S1_08），瓦片本身看不见");

        // S2_04：打赢龙蛇以后，右边往上通到 S2_05（掌心深处，CG4）的条件地形出现，看不见但能踩
        await Teleport("S2_04", "From_S2_03");
        Check(Terrain is { IsShown: false, Visible: false } && Room.GetNodeOrNull<CanvasItem>("Objects") is { Visible: true },
            "S2_04 打赢龙蛇之前：条件地形没出现；Objects 没被藏起来（龙蛇、雕像看得见）");
        GameSession.Progress.SetVar("boss_dragon", true);
        await Frames(4);
        Check(Terrain is { IsShown: true, Visible: false, CollisionEnabled: true },
            "S2_04 boss_dragon 之后：通往 S2_05 的条件地形出现（单向平台，能跳上去），瓦片本身看不见");

        // ⑤ 血
        await BloodRoom("S1_02", "Background/Far/Far01", new Vector2(1150f, 900f), false);
        await BloodRoom("S1_07", "Background/Front", new Vector2(900f, 560f), true);
    }

    private async Task BloodRoom(string room, string layer, Vector2 local, bool clipped)
    {
        await Teleport(room, SpawnPoint.DefaultId);
        var image = Art(layer + "/Image") as Sprite2D;
        var front = Art(layer + "/BloodFront") as Sprite2D;
        var frontMat = front?.Material as ShaderMaterial;
        bool flows = image?.Material is ShaderMaterial m && m.Shader?.ResourcePath.EndsWith("blood_flow.gdshader") == true;
        bool over = front != null && front.Texture == image?.Texture && front.Position == image.Position && front.Scale == image.Scale
                    && !front.ZAsRelative && front.ZIndex > Player.ZIndex && frontMat?.GetShaderParameter("blood_only").AsBool() == true;
        bool clip = !clipped || frontMat?.GetShaderParameter("clip_above_y").AsSingle() > 0f;
        Check(flows && over && clip, $"{room}：血层在流动，另有一份只画血的 BloodFront 盖在主角前面（z {front?.ZIndex} > 主角 {Player.ZIndex}）{(clipped ? "，裁到地面以上半个身子" : "")}");
        RealKeysRelease();
        BodyFeet.PlaceFeetAt(Player, Room.ToGlobal(local));
        Player.Velocity = Vector2.Zero;
        await Frames(60);
        Image shot = GetViewport().GetTexture().GetImage();
        string path = ProjectSettings.GlobalizePath($"res://tests/output/blood_{room}.png");
        shot?.SavePng(path);
        Check(shot != null && Player.IsOnFloor(), $"{room}：主角站在血里（截图 tests/output/blood_{room}.png）");
    }

    private static void RealKeysRelease() => RealKeys.ReleaseAll();
}
