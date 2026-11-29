using Godot;
using Godot.Collections;
using SonOfMud.Core;

namespace SonOfMud.World;

/// <summary>
/// 每个地图（区域）放哪首 BGM，以及哪个 Boss 战换哪首（assets/data/audio/bgm_table.tres，编辑器里直接改）。
/// CG 配乐不在这里，填在每张 CG 的数据里（CgData.Music）；主页面的曲子在 title_menu.tscn 的 Music 节点上。
/// 区域就是房间编号下划线前面那段（S1_03 → S1）。表里没有的区域不放音乐（进去后淡出变安静）。
/// 音乐文件放在 assets/audio/bgm/，导入设置要勾循环（.import 里 edit/loop_mode=2）。
/// </summary>
[GlobalClass]
public partial class BgmTable : KeptResource
{
    public const string DefaultPath = "res://assets/data/audio/bgm_table.tres";

    [Export] public Array<BgmTrack> Tracks { get; set; } = new();
    /// <summary>Boss 战曲：Region 填 Boss 编号（BossId，比如最终 Boss 是 final）。开战时换过去，打赢或换房间时回到地图曲子；表里没有的 Boss 不换曲子。</summary>
    [Export] public Array<BgmTrack> BossTracks { get; set; } = new();
    /// <summary>BGM 音量（分贝，0 = 原音量）。</summary>
    [Export] public float VolumeDb { get; set; } = -6f;
    /// <summary>换地图时旧曲淡出、新曲淡入各用的秒数。</summary>
    [Export] public float FadeSeconds { get; set; } = 1f;

    public AudioStream StreamFor(string region) => Find(Tracks, region);

    public AudioStream BossStreamFor(string bossId) => Find(BossTracks, bossId);

    private static AudioStream Find(Array<BgmTrack> tracks, string key)
    {
        if (tracks == null) return null;
        foreach (BgmTrack track in tracks)
            if (track != null && track.Region == key) return track.Stream;
        return null;
    }
}
