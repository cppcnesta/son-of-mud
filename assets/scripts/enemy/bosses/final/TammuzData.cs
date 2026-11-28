using Godot;

namespace SonOfMud.Enemy.Bosses.Final;

/// <summary>
/// 第一阶段塔姆图（assets/data/enemy/final/tammuz.tres）：站在场地一侧不移动的人形。
/// 距离按游戏像素，美术放大后（ArtScale）跟着放大过（策划表的 120 / 400 是按 200 像素高的塔姆图写的）。
/// </summary>
[GlobalClass]
public partial class TammuzData : FinalBossData
{
    [ExportGroup("出招选择")]
    /// <summary>主角在这么近（水平距离）以内 → 挥开手。</summary>
    [Export] public float SwipeRange { get; set; } = 300f;
    /// <summary>主角在 SwipeRange 到它之间 → 拥抱。</summary>
    [Export] public float EmbraceRange { get; set; } = 900f;
    /// <summary>抱住时主角被拉到身前多远（水平，像素）。</summary>
    [Export] public float HoldForward { get; set; } = 260f;

    [ExportGroup("登场")]
    /// <summary>从心脏里升起（rise，8 帧按 12 帧/秒）。这段时间不受伤。</summary>
    [Export] public float RiseSeconds { get; set; } = 0.67f;

    [ExportGroup("换阶段（split）")]
    /// <summary>身体裂开的总时长（无敌，不出招）。</summary>
    [Export] public float SplitSeconds { get; set; } = 2f;
    /// <summary>场景开始崩坏、伊姆杜开始上场的时刻（split 第 5 格开始，闪光最亮的第 5～7 格）。</summary>
    [Export] public float SplitCollapseAt { get; set; } = 0.89f;
    /// <summary>塔姆图开始变淡的时刻。</summary>
    [Export] public float SplitFadeFrom { get; set; } = 1.33f;
    /// <summary>塔姆图完全隐藏的时刻（第 7 格结束；后面两格画的是小号的伊姆杜，不播）。</summary>
    [Export] public float SplitHideAt { get; set; } = 1.56f;
    /// <summary>换背景：发 Events.StoryEventRaised(BackgroundEvent, BackgroundId)，房间里的 BackgroundCollapse 接（旧场景崩坏）。</summary>
    [Export] public string BackgroundEvent { get; set; } = "换背景";
    [Export] public string BackgroundId { get; set; } = "imdugud";
}
