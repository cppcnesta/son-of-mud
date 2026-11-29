using Godot;
using SonOfMud.Core;

namespace SonOfMud.Player;

/// <summary>
/// 主角场景里的显示节点（player_v2.tscn 的 AnimatedSprite2D）。游戏里由 <see cref="PlayerAnimator"/> 按状态播放，这个脚本什么都不做；
/// 编辑器里（只有这个节点是工具脚本）显示泥形态的待机图，摆主角、看场景时就能看到样子，尺寸和脚底对齐与游戏里一致
/// （源图 4 像素 = 游戏 1 像素，帧底边中点在身体碰撞框的底边）。
/// - 自动生成的显示只在编辑器里存在：保存场景前还原成原来的样子（不存进场景），保存后再显示。
/// - 节点上已经手动填了 SpriteFrames 时不动它。
/// </summary>
[Tool]
[GlobalClass]
public partial class PlayerSprite : AnimatedSprite2D
{
    /// <summary>编辑器里依次找的待机图（先找泥形态的，再找两形态共用的）。</summary>
    public static readonly string[] PreviewNames = { "spr_player_mud_idle", "spr_player_idle" };

    /// <summary>编辑器预览找图的文件夹（测试可以改）。</summary>
    public string ArtDirectory { get; set; } = PlayerAnimator.DefaultArtDirectory;
    /// <summary>预览按命名生成的那一份。</summary>
    public SpriteFrames PreviewFrames { get; private set; }
    public bool PreviewShown { get; private set; }

    private bool _hasSnapshot;
    private SpriteFrames _frames;
    private StringName _animation;
    private int _frame;
    private bool _centered;
    private Vector2 _scale, _offset, _position;

    public override void _Notification(int what)
    {
        // 切换场景标签页时编辑器会把场景移出 / 放回场景树，所以按进出场景树显示 / 还原
        if (what == NotificationEditorPreSave || what == NotificationExitTree) HidePreview();
        else if ((what == NotificationEditorPostSave || what == NotificationEnterTree) && Engine.IsEditorHint()) ShowPreview();
    }

    /// <summary>按命名切好待机图（一张都没有返回 null）。动画名就是 default（AnimatedSprite2D 的默认值），保存时没有要还原的动画名。</summary>
    public static SpriteFrames BuildPreview(string directory)
    {
        foreach (string name in PreviewNames)
        {
            Texture2D art = SpriteStrip.Find(directory, name, "主角美术图", out int cols, out int rows);
            if (art == null) continue;
            var frames = new SpriteFrames();
            if (frames.HasAnimation("default")) frames.RemoveAnimation("default");
            bool added = cols > 0
                ? SpriteStrip.AddEvenGrid(frames, "default", art, cols, rows, true, 6f)
                : SpriteStrip.AddStrip(frames, "default", art, true, 6f, "主角美术图");
            if (added && frames.GetFrameCount("default") > 0) return frames;
        }
        return null;
    }

    /// <summary>脚底（身体碰撞框底边）在主角节点里的高度；和 PlayerAnimator 一样算。</summary>
    public float FootY()
    {
        var body = GetParent()?.GetNodeOrNull<CollisionShape2D>("CollisionShape2D");
        return body?.Shape is RectangleShape2D rect ? body.Position.Y + rect.Size.Y * 0.5f : 24f;
    }

    /// <summary>在编辑器里显示待机图：先记下原来的属性，HidePreview 时原样还原。</summary>
    public void ShowPreview()
    {
        HidePreview();
        if (SpriteFrames != null) return;
        SpriteFrames frames = BuildPreview(ArtDirectory);
        if (frames == null) return;

        _frames = SpriteFrames;
        _animation = Animation;
        _frame = Frame;
        _centered = Centered;
        _scale = Scale;
        _offset = Offset;
        _position = Position;
        _hasSnapshot = true;

        int height = SpriteStrip.FrameHeight(frames, "default");
        float scale = 1f / SpriteStrip.SourceScale;
        PreviewFrames = frames;
        SpriteFrames = frames;
        if (Animation != "default") Animation = "default";
        Frame = 0;
        Centered = true;
        Scale = new Vector2(scale, scale);
        Offset = new Vector2(0f, -height * 0.5f);
        Position = new Vector2(0f, FootY());
        PreviewShown = true;
    }

    /// <summary>还原成显示预览之前的样子。</summary>
    public void HidePreview()
    {
        if (!_hasSnapshot) return;
        _hasSnapshot = false;
        PreviewShown = false;
        SpriteFrames = _frames;
        if (_frames != null && Animation != _animation && _frames.HasAnimation(_animation)) Animation = _animation;
        if (_frames != null) Frame = _frame;
        Centered = _centered;
        Scale = _scale;
        Offset = _offset;
        Position = _position;
        PreviewFrames = null;
    }
}
