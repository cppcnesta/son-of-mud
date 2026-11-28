using Godot;
using SonOfMud.Combat;

namespace SonOfMud.Enemy.Bosses.Final;

/// <summary>
/// 最终 Boss 两个阶段共用的数值（战斗策划表 6.2，数值初稿）：拥抱（抱住后连按挣脱）、挥开手、出招间隔。
/// 塔姆图（<see cref="TammuzData"/>）和伊姆杜（<see cref="ImdugudData"/>）各一份 .tres，在 assets/data/enemy/final/。
/// 血量、身体尺寸、美术显示倍数用基类 EnemyData 的字段。
/// </summary>
[GlobalClass]
public partial class FinalBossData : EnemyData
{
    [ExportGroup("出招")]
    /// <summary>收招以后至少站这么久才出下一招（秒）。</summary>
    [Export] public float AttackGap { get; set; } = 1f;
    /// <summary>转身死区：玩家水平距离小于它时不转身。</summary>
    [Export] public float TurnDeadzone { get; set; } = 60f;

    [ExportGroup("拥抱")]
    /// <summary>双臂合拢那一下：扣 10 血，不能格挡；打中就抱住。</summary>
    [Export] public HitSpec EmbraceSpec { get; set; }
    /// <summary>抱着期间每 HoldTick 秒再扣一次（不能格挡）。</summary>
    [Export] public HitSpec HoldSpec { get; set; }
    [Export] public float EmbraceCooldown { get; set; } = 6f;
    /// <summary>前摇：双臂张开到最大（预警）。</summary>
    [Export] public float EmbraceWindup { get; set; } = 1.2f;
    /// <summary>判定：双臂合拢。</summary>
    [Export] public float EmbraceActive { get; set; } = 0.3f;
    /// <summary>后摇：抱空（这时受伤 ×EmbraceWhiffMultiplier）或放开主角以后（不加倍）。</summary>
    [Export] public float EmbraceRecover { get; set; } = 1f;
    [Export] public float EmbraceWhiffMultiplier { get; set; } = 1.5f;
    /// <summary>最长抱多久（秒）。</summary>
    [Export] public float HoldMax { get; set; } = 3f;
    [Export] public float HoldTick { get; set; } = 1f;
    /// <summary>主角每按一下挣脱键，剩余时间减多少秒。</summary>
    [Export] public float MashReduce { get; set; } = 0.3f;
    /// <summary>放开时主角被弹开的击退。</summary>
    [Export] public float ReleaseKnockback { get; set; } = 240f;
    /// <summary>放开后主角的无敌时长（战斗策划表 G3）。</summary>
    [Export] public float ReleaseInvulnerable { get; set; } = 1f;

    [ExportGroup("挥开手")]
    /// <summary>伤害 20、击退 400，能格挡。</summary>
    [Export] public HitSpec SwipeSpec { get; set; }
    [Export] public float SwipeCooldown { get; set; } = 3f;
    [Export] public float SwipeWindup { get; set; } = 0.6f;
    [Export] public float SwipeActive { get; set; } = 0.25f;
    [Export] public float SwipeRecover { get; set; } = 0.5f;

    [ExportGroup("音效（SoundBank 的组名；还没有文件时不响）")]
    /// <summary>双臂合拢（拥抱发动）。</summary>
    [Export] public string EmbraceSound { get; set; } = "Tammuz_Skill_Hug_Activate";
    /// <summary>挥开手出手。</summary>
    [Export] public string SwipeSound { get; set; } = "Boss01_Skill_Sweep";
}
