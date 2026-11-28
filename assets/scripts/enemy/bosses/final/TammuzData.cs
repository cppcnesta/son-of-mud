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
    /// <summary>全屏闪白开始变亮的时刻（split 第 5 格开始）。</summary>
    [Export] public float SplitFlashIn { get; set; } = 0.89f;
    /// <summary>换成伊姆杜、换背景的时刻（闪白最亮的第 6 格中间）。</summary>
    [Export] public float SplitSwapAt { get; set; } = 1.22f;
    /// <summary>闪白开始变暗的时刻（第 7 格结束）。</summary>
    [Export] public float SplitFlashOut { get; set; } = 1.56f;
    /// <summary>闪白从最亮退到没有用多久。</summary>
    [Export] public float SplitFlashFade { get; set; } = 0.5f;
    /// <summary>换背景：发 Events.StoryEventRaised(BackgroundEvent, BackgroundId)，房间里的 BackgroundSwap 接。</summary>
    [Export] public string BackgroundEvent { get; set; } = "换背景";
    [Export] public string BackgroundId { get; set; } = "imdugud";
}
