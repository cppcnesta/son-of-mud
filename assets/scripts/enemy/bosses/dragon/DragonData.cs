using Godot;
using SonOfMud.Combat;

namespace SonOfMud.Enemy.Bosses.Dragon;

/// <summary>
/// 龙蛇泥人（屏幕名「母神之兽」，地图二 S2_04）的全部数值，对应战斗策划表 6.1（初稿，玩过再调）。
/// 血量、移速、身体尺寸用基类 EnemyData 的字段（MaxHealth 180、MoveSpeed 160）。
/// 距离都是「头尖往前多远」：图按 1:1 显示，头尖在身体中心（原点）前 HeadReach 像素，判断时加上它。
/// 伤害写在两个 HitSpec 里：横扫 25 / 击退 240，啃咬每口 15 / 击退 120。
/// </summary>
[GlobalClass]
public partial class DragonData : EnemyData
{
    [ExportGroup("站位（不出招时）")]
    /// <summary>头尖离身体中心多远（游戏像素，按图量的）。下面的距离都从头尖算。</summary>
    [Export] public float HeadReach { get; set; } = 340f;
    /// <summary>想停在头尖离主角这么远的地方（策划表：逼近到离主角 110 停下）。</summary>
    [Export] public float StopDistance { get; set; } = 110f;
    /// <summary>主角钻到身子底下（离身体中心不到它）时往后退开，重新拉出距离。</summary>
    [Export] public float TooClose { get; set; } = 220f;
    /// <summary>出招间隔：收招 / 眩晕结束后至少走位这么久才出下一招（秒）。开战第一招不受限制。</summary>
    [Export] public float AttackGap { get; set; } = 0.8f;
    /// <summary>转身死区：主角水平距离小于它时不转身。</summary>
    [Export] public float TurnDeadzone { get; set; } = 60f;
    /// <summary>身体两边离场地边至少留这么多。</summary>
    [Export] public float ArenaMargin { get; set; } = 40f;

    [ExportGroup("横扫（同守坑人：前摇 → 判定 → 收招易伤）")]
    [Export] public HitSpec SweepSpec { get; set; }
    /// <summary>主角在头尖前这么远以内才横扫。</summary>
    [Export] public float SweepRange { get; set; } = 140f;
    [Export] public float SweepWindup { get; set; } = 0.8f;
    [Export] public float SweepActive { get; set; } = 0.2f;
    [Export] public float SweepRecover { get; set; } = 0.5f;
    /// <summary>收招期间受伤倍率。</summary>
    [Export] public float SweepRecoverMultiplier { get; set; } = 2f;
    /// <summary>冷却 5 秒，开场就绪。</summary>
    [Export] public float SweepCooldown { get; set; } = 5f;
    /// <summary>横扫打中（被挡住也算）时啃咬剩余冷却减少的秒数。</summary>
    [Export] public float SweepReducesBite { get; set; } = 3f;

    [ExportGroup("啃咬（连咬几口，每口 = 缩头 → 扑咬 → 收口）")]
    [Export] public HitSpec BiteSpec { get; set; }
    /// <summary>主角在头尖前这么远以内才啃咬。</summary>
    [Export] public float BiteRange { get; set; } = 260f;
    /// <summary>一套咬几口（二阶段见 Phase2Bites）。</summary>
    [Export] public int Bites { get; set; } = 3;
    /// <summary>每口：缩头（前摇）。</summary>
    [Export] public float BiteWindup { get; set; } = 0.35f;
    /// <summary>每口：扑咬（判定）。</summary>
    [Export] public float BiteActive { get; set; } = 0.12f;
    /// <summary>每口之间的收口；三段加起来 0.7 秒，就是「每 0.7 秒开始一口」。</summary>
    [Export] public float BiteGap { get; set; } = 0.23f;
    /// <summary>咬完最后一口的收招。</summary>
    [Export] public float BiteRecover { get; set; } = 0.6f;
    /// <summary>扑咬时整个身体往前扑多远（游戏像素，判定期间匀速走完）。</summary>
    [Export] public float BiteLunge { get; set; } = 60f;
    /// <summary>冷却 8 秒，开场要先充满一轮。</summary>
    [Export] public float BiteCooldown { get; set; } = 8f;
    /// <summary>最后一口被挡住后的眩晕：2 秒、受伤 ×1.5、挨打不缩短。</summary>
    [Export] public StaggerConfig Stagger { get; set; }

    [ExportGroup("二阶段（血量降到一半以下）")]
    [Export(PropertyHint.Range, "0,1,0.01")] public float Phase2At { get; set; } = 0.5f;
    /// <summary>二阶段所有前摇（横扫前摇、每口缩头）乘它。</summary>
    [Export] public float Phase2WindupScale { get; set; } = 0.8f;
    [Export] public int Phase2Bites { get; set; } = 4;

    [ExportGroup("倒下与剧情")]
    /// <summary>血量归零后的闪白时长；闪白结束才写 boss_dragon、发 BossDefeated、接剧情。</summary>
    [Export] public float DefeatFlash { get; set; } = 1f;
    /// <summary>剧本文件和两段剧情：开战时的字幕、倒下后的对话。</summary>
    [Export] public string StoryScript { get; set; } = "t_site";
    [Export] public string FightLabel { get; set; } = "龙蛇·战斗";
    [Export] public string DefeatLabel { get; set; } = "龙蛇·倒下";
}
