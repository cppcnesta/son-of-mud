using Godot;
using SonOfMud.Core;

namespace SonOfMud.World;

/// <summary>
/// 换背景（终末之室：塔姆图裂开时换成伊姆杜阶段的一套远景）。放在房间的 Background 下面，只听 Events，不认识 Enemy：
/// - 收到 Events.StoryEventRaised(EventName, SwapId)（Boss 发，剧本里也可以写 [事件 换背景 imdugud]）→ 换；
/// - 进房间时 ShowWhenFlag 已经是 true（Boss 已经打赢）→ 一进来就是换过的。
/// 换法：Targets 里每个 Sprite2D 换成 TexturePaths 里同一位置的图，显示出来的大小和位置不变（按新旧图的像素比例改缩放）；
/// 某张图还没交（文件不存在）就保留原来那张。图交来以后放进对应的路径就能用，不用改场景。
/// </summary>
[GlobalClass]
public partial class BackgroundSwap : Node
{
    [Export] public string EventName { get; set; } = "换背景";
    [Export] public string SwapId { get; set; } = "";
    /// <summary>这个变量为 true 时一进房间就换好（空表示不用）。</summary>
    [Export] public StringName ShowWhenFlag { get; set; } = "";
    /// <summary>要换图的 Sprite2D（相对本节点的路径）。</summary>
    [Export] public Godot.Collections.Array<NodePath> Targets { get; set; } = new();
    /// <summary>每个 Sprite2D 换成的图（res:// 路径，和 Targets 一一对应）。</summary>
    [Export] public string[] TexturePaths { get; set; } = System.Array.Empty<string>();

    /// <summary>已经换过。</summary>
    public bool Applied { get; private set; }
    /// <summary>真的换了几张（缺图的不算）。</summary>
    public int Swapped { get; private set; }
    /// <summary>缺图、保留原图的几张。</summary>
    public int Missing { get; private set; }

    public override void _EnterTree()
    {
        if (Events.Instance != null) Events.Instance.StoryEventRaised += OnStoryEvent;
    }

    public override void _ExitTree()
    {
        if (Events.Instance != null) Events.Instance.StoryEventRaised -= OnStoryEvent;
    }

    public override void _Ready()
    {
        if (!string.IsNullOrEmpty(ShowWhenFlag.ToString()) && GameSession.Progress.Flag(ShowWhenFlag)) Apply();
    }

    private void OnStoryEvent(string name, string arg)
    {
        if (name == EventName && arg == SwapId) Apply();
    }

    /// <summary>换图（只换一次）。</summary>
    public void Apply()
    {
        if (Applied) return;
        Applied = true;
        for (int i = 0; i < Targets.Count; i++)
        {
            var sprite = GetNodeOrNull<Sprite2D>(Targets[i]);
            string path = i < TexturePaths.Length ? TexturePaths[i] : "";
            if (sprite == null) continue;
            if (string.IsNullOrEmpty(path) || !ResourceLoader.Exists(path) || GD.Load<Texture2D>(path) is not { } texture)
            {
                Missing++;
                continue;
            }
            Vector2 oldSize = sprite.Texture?.GetSize() ?? texture.GetSize();
            Vector2 shown = oldSize * sprite.Scale;
            Vector2 newSize = texture.GetSize();
            sprite.Texture = texture;
            if (newSize.X > 0f && newSize.Y > 0f) sprite.Scale = shown / newSize;
            Swapped++;
        }
    }
}
