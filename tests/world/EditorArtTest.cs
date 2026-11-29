using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using SonOfMud.Core;
using SonOfMud.Narrative.World;
using SonOfMud.Player;
using SonOfMud.World;

/// <summary>
/// 占位换成现有美术、编辑器里看得到：
/// ① 地图四七块门泥板（gate_1～7）场景里有 Art（残泥板·塔顶的图），高 48，摆在按 E 拾取的范围下面的地上（金色雕像脚边）；
/// ② S1_04 供桌上摆着生命之面包（Story_Offering 的 Art），吃下后跟着触发点一起藏起；
/// ③ 收集品（小泥偶）编辑器里挂上图，挂上的节点不存进场景；
/// ④ 主角编辑器里显示待机图（比例、脚底和游戏里一样），保存前还原，不存进场景；
/// ⑤ 对话框立绘编辑器里先显示穆尔图库尔的立绘、藏起色块，保存前还原，不存进场景。
/// 编辑器预览的方法在这里直接调用（测试里不是编辑器）。
/// </summary>
public partial class EditorArtTest : LabSuiteBase
{
    private const string SummitTablet = "res://assets/art/collectible/spr_collectible_tablet_summit_1x1.png";
    private const string Bread = "res://assets/art/item/spr_item_life_bread_1x1.png";

    protected override string ReportName => "world_editor_art_results";

    protected override async Task RunChecks()
    {
        GateTablets();
        OfferingBread();
        CollectiblePreview();
        PlayerPreview();
        PortraitPreview();
        await Frames(1);
    }

    /// <summary>Art 的高度（游戏像素）和底边（相对物件原点）。</summary>
    private static (float height, float bottom) Measure(Sprite2D art)
    {
        float h = art.Texture.GetHeight() * art.Scale.Y;
        float bottom = art.Position.Y + (art.Offset.Y + art.Texture.GetHeight() * 0.5f) * art.Scale.Y;
        return (h, bottom);
    }

    private void GateTablets()
    {
        var rooms = new Dictionary<string, string[]>
        {
            ["s4/S4_02"] = new[] { "gate_1" }, ["s4/S4_0304"] = new[] { "gate_2", "gate_3" }, ["s4/S4_05"] = new[] { "gate_4" },
            ["s4/S4_06"] = new[] { "gate_5" }, ["s4/S4_07"] = new[] { "gate_6" }, ["s4/S4_08"] = new[] { "gate_7" },
        };
        var wrong = new List<string>();
        int found = 0;
        foreach (var (room, ids) in rooms)
        {
            Node scene = GD.Load<PackedScene>($"res://assets/scenes/world/{room}.tscn").Instantiate();
            foreach (string id in ids)
            {
                var art = scene.GetNodeOrNull<Sprite2D>($"Objects/Tablet_{id}/Art");
                if (art?.Texture?.ResourcePath != SummitTablet) { wrong.Add($"{id} 没有图"); continue; }
                var (h, bottom) = Measure(art);
                // 泥板摆在按 E 的范围（Shape）正下方的地面上：横向在范围里，底边离范围下沿不远
                var shape = scene.GetNode<CollisionShape2D>($"Objects/Tablet_{id}/Shape");
                var rect = (RectangleShape2D)shape.Shape;
                bool inside = Mathf.Abs(art.Position.X - shape.Position.X) <= rect.Size.X * 0.5f
                              && Mathf.Abs(bottom - (shape.Position.Y + rect.Size.Y * 0.5f)) < 80f;
                if (Mathf.Abs(h - 48f) > 0.5f || Mathf.Abs(bottom - art.Position.Y) > 0.01f || !inside)
                    wrong.Add($"{id} 高 {h:F1} 底边 {bottom:F1} 在拾取范围下{(inside ? "" : "（不在）")}");
                else found++;
            }
            scene.Free();
        }
        Check(found == 7 && wrong.Count == 0, $"七块门泥板都摆上「残泥板·塔顶」的图，高 48，摆在按 E 拾取的范围下面（{found}/7）" + (wrong.Count > 0 ? "：" + string.Join("，", wrong) : ""));
    }

    private void OfferingBread()
    {
        Node scene = GD.Load<PackedScene>("res://assets/scenes/world/s1/S1_04.tscn").Instantiate();
        var trigger = scene.GetNodeOrNull<StoryTrigger>("Objects/Story_Offering");
        var art = trigger?.GetNodeOrNull<Sprite2D>("Art");
        bool ok = art?.Texture?.ResourcePath == Bread;
        float width = ok ? art.Texture.GetWidth() * art.Scale.X : 0f;
        Check(ok && width > 16f && width < 48f && trigger.HideFlag == "item.生命之面包",
            $"S1_04 供桌上摆着生命之面包的图（宽 {width:F1}），是触发点的子节点，吃下（item.生命之面包）后和触发点一起藏起");
        scene.Free();
    }

    private void CollectiblePreview()
    {
        var def = GD.Load<CollectibleDef>("res://assets/data/world/collectibles/clay_figurine.tres");
        var pickup = new CollectiblePickup { Def = def };
        pickup.ShowEditorArt();
        var art = pickup.GetNodeOrNull<Sprite2D>(ArtSprite.NodeName);
        bool shown = art != null && art.Texture == def.Art && art.Owner == null;
        var (h, bottom) = shown ? Measure(art) : (0f, 0f);
        Check(shown && Mathf.Abs(h - CollectiblePickup.ArtHeight) < 0.5f && Mathf.Abs(bottom) < 0.5f,
            $"小泥偶编辑器预览：挂上 Def 的图，高 {h:F1}、底边在原点，这个节点没有 owner（不存进场景）");
        pickup.ShowEditorArt();
        Check(pickup.GetChildren().OfType<Sprite2D>().Count() == 1, "再刷新一次不会多挂一张");
        pickup.Free();

        Node room = GD.Load<PackedScene>("res://assets/scenes/world/s1/S1_05.tscn").Instantiate();
        var placed = room.GetNode<CollectiblePickup>("Objects/Collectible_clay_figurine");
        placed.ShowEditorArt();
        var packed = new PackedScene();
        Error error = packed.Pack(room);
        bool stored = false;
        SceneState state = packed.GetState();
        for (int i = 0; i < state.GetNodeCount(); i++)
            if (state.GetNodePath(i).ToString().Contains("Collectible_clay_figurine/Art")) stored = true;
        Check(placed.GetNodeOrNull(ArtSprite.NodeName) != null && error == Error.Ok && !stored, "S1_05 里的小泥偶挂上预览图后保存房间：预览图没有存进去");
        room.Free();
    }

    private static HashSet<string> StoredProperties(PackedScene packed, string nodeName)
    {
        SceneState state = packed.GetState();
        for (int i = 0; i < state.GetNodeCount(); i++)
        {
            if (state.GetNodeName(i) != nodeName) continue;
            var names = new HashSet<string>();
            for (int p = 0; p < state.GetNodePropertyCount(i); p++) names.Add(state.GetNodePropertyName(i, p));
            return names;
        }
        return null;
    }

    private void PlayerPreview()
    {
        Node2D player = GD.Load<PackedScene>("res://assets/scenes/player/player_v2.tscn").Instantiate<Node2D>();
        var sprite = player.GetNodeOrNull<PlayerSprite>("AnimatedSprite2D");
        Check(sprite != null && sprite.SpriteFrames == null, "主角场景的显示节点是 PlayerSprite，场景里没有存帧");
        if (sprite == null) { player.Free(); return; }
        sprite.ShowPreview();
        int h = sprite.PreviewShown ? SpriteStrip.FrameHeight(sprite.SpriteFrames, "default") : 0;
        Texture2D first = sprite.PreviewShown ? sprite.SpriteFrames.GetFrameTexture("default", 0) : null;
        Texture2D source = first is AtlasTexture atlas ? atlas.Atlas : first;
        float bottom = sprite.Position.Y + (sprite.Offset.Y + h * 0.5f) * sprite.Scale.Y;
        Check(sprite.PreviewShown && source?.ResourcePath == "res://assets/art/player/spr_player_idle.png"
              && Mathf.IsEqualApprox(sprite.Scale.X, 1f / SpriteStrip.SourceScale) && Mathf.Abs(bottom - sprite.FootY()) < 0.01f,
            $"主角编辑器预览：显示 spr_player_idle，比例 1/4，脚底在身体碰撞框底边（{bottom:F2} / {sprite.FootY():F2}）");
        sprite.Notification((int)Node.NotificationEditorPreSave);
        var packed = new PackedScene();
        Error error = packed.Pack(player);
        HashSet<string> stored = StoredProperties(packed, "AnimatedSprite2D");
        Check(!sprite.PreviewShown && sprite.SpriteFrames == null && sprite.Scale == Vector2.One && sprite.Position == Vector2.Zero
              && error == Error.Ok && stored != null && !stored.Contains("sprite_frames") && !stored.Contains("scale") && !stored.Contains("offset") && !stored.Contains("position"),
            $"保存前还原：帧、缩放、位置都拿掉，场景里只存了 {(stored == null ? "（没找到）" : string.Join(", ", stored))}");
        player.Free();
    }

    private void PortraitPreview()
    {
        Node box = GD.Load<PackedScene>("res://assets/scenes/narrative/views/dialog_box.tscn").Instantiate();
        var image = box.GetNodeOrNull<EditorTexturePreview>("Portrait/Image");
        var placeholder = box.GetNodeOrNull<ColorRect>("Portrait/Placeholder");
        Check(image != null && image.Texture == null && image.PreviewTexture?.ResourcePath == "res://assets/data/narrative/portrait/por_mul_tukul.png",
            "对话框立绘节点带编辑器预览，预览图是穆尔图库尔的立绘，场景里没有存图");
        if (image == null || placeholder == null) { box.Free(); return; }
        bool wasVisible = placeholder.Visible;
        image.ShowPreview();
        Check(image.PreviewShown && image.Texture == image.PreviewTexture && !placeholder.Visible, "编辑器里显示立绘、藏起色块");
        image.Notification((int)Node.NotificationEditorPreSave);
        var packed = new PackedScene();
        Error error = packed.Pack(box);
        HashSet<string> stored = StoredProperties(packed, "Image");
        Check(!image.PreviewShown && image.Texture == null && placeholder.Visible == wasVisible && error == Error.Ok && stored != null && !stored.Contains("texture"),
            "保存前还原：图清空、色块照原样，场景里没有存图");
        box.Free();
    }
}
