using Godot;

namespace SonOfMud.Enemy.Bosses.Final;

/// <summary>
/// 第二阶段伊姆杜（assets/data/enemy/final/imdugud.tres）：铺满画面、固定不动的巨人。
/// 受击部位在手和心脏之间切换（战斗策划表 6.2 的表）；召唤虔诚泥人 + 塔庙泥卫；血量 50%、20% 各说一句字幕。
/// </summary>
[GlobalClass]
public partial class ImdugudData : FinalBossData
{
    [ExportGroup("受击部位")]
    /// <summary>心脏露出来时（抱空后摇、召唤前摇）受伤的倍率。</summary>
    [Export] public float HeartMultiplier { get; set; } = 1.5f;

    [ExportGroup("召唤泥人")]
    /// <summary>召唤出来的敌人（各一个，放在 ImdugudBoss.SummonPoints 上）。</summary>
    [Export] public Godot.Collections.Array<PackedScene> SummonScenes { get; set; } = new();
    [Export] public float SummonCooldown { get; set; } = 15f;
    /// <summary>开打时召唤已经充了多少秒（0 = 要等满 15 秒才第一次召唤）。</summary>
    [Export] public float SummonInitialCharge { get; set; }
    /// <summary>前摇：心脏收紧、重重搏动一次（这段时间心脏能打）。</summary>
    [Export] public float SummonWindup { get; set; } = 1f;
    /// <summary>场上同时最多几个召唤物。</summary>
    [Export] public int SummonMax { get; set; } = 2;
    /// <summary>召唤物出现时的音效（SoundBank 组名；还没有文件时不响）。</summary>
    [Export] public string SummonSound { get; set; } = "Tammuz_Skill_SummonMinion_Spawn";

    [ExportGroup("登场和台词（剧本 h_tower.orph）")]
    /// <summary>上场：和场景崩坏一起，从下面升上来、慢慢显出来，用这么久（秒）。</summary>
    [Export] public float AppearRise { get; set; } = 1.2f;
    /// <summary>上场时从多低的地方升上来（像素）。</summary>
    [Export] public float AppearRiseDistance { get; set; } = 120f;
    /// <summary>镜头移到固定取景用多久（秒）。</summary>
    [Export] public float CameraMoveSeconds { get; set; } = 1f;
    /// <summary>上场以后多久弹出对话框（等场景崩完、镜头到位）。</summary>
    [Export] public float AppearDelay { get; set; } = 1.7f;
    [Export] public string StoryScript { get; set; } = "h_tower";
    /// <summary>出现时的对话框（游戏暂停）：「我的儿子。」</summary>
    [Export] public string AppearLabel { get; set; } = "伊姆杜·现身";
    /// <summary>血量降到 HalfLine 时的字幕：「我的儿子，你做得很好。」</summary>
    [Export] public string HalfLabel { get; set; } = "伊姆杜·半血";
    [Export] public float HalfLine { get; set; } = 0.5f;
    /// <summary>血量降到 LowLine 时的字幕：「我的儿子，救救我。」</summary>
    [Export] public string LowLabel { get; set; } = "伊姆杜·将死";
    [Export] public float LowLine { get; set; } = 0.2f;
    /// <summary>打败后接的剧情（改名、真相、结局）。</summary>
    [Export] public string DefeatLabel { get; set; } = "最终Boss";

    [ExportGroup("被打败")]
    /// <summary>身体碎裂：闪白这么久后隐藏（没画 defeat 时停在 idle）。</summary>
    [Export] public float DefeatFlash { get; set; } = 1f;
}
