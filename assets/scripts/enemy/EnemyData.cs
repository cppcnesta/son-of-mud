using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;

namespace SonOfMud.Enemy;

/// <summary>
/// 一种敌人的全部数值（assets/data/enemy/*.tres）。普通敌人没有接触伤害（Q8）：碰到身体不掉血，只有攻击判定伤人。
/// </summary>
[GlobalClass]
public partial class EnemyData : KeptResource
{
    [ExportGroup("基本")]
    /// <summary>种类编号，EnemyKilled 事件带的就是它。</summary>
    [Export] public StringName Kind { get; set; } = "";
    /// <summary>屏幕上显示的名字（「祈祷泥人」「塔庙泥卫」等）。</summary>
    [Export] public string DisplayName { get; set; } = "";
    [Export] public int MaxHealth { get; set; } = 30;
    [Export] public EnemyBehaviour Behaviour { get; set; } = EnemyBehaviour.Passive;
    [Export] public float MoveSpeed { get; set; } = 120f;
    [Export] public float Gravity { get; set; } = 1600f;
    /// <summary>身体碰撞框尺寸（脚底中心为原点）。</summary>
    [Export] public Vector2 BodySize { get; set; } = new(48f, 64f);
    [Export] public Color Tint { get; set; } = new("8a6a4a");
    /// <summary>
    /// 文件名没写行列数的美术图按标准格子切：格子边长 = 它 × 4（普通敌人 128 → 512，守坑人 256 → 1024）。
    /// 显示一律固定比例（源图 4 像素 = 游戏里 1 像素），标准格子显示出来就是这个边长；写了行列数的图不看它。
    /// </summary>
    [Export] public float ArtCanvas { get; set; } = 128f;
    /// <summary>
    /// 美术图的显示倍数：在固定比例（源图 4 像素 = 游戏 1 像素）之上再乘它。默认 1。
    /// 美术按小一号的分辨率导出时用它放大回设计尺寸（守坑人的图按 1/4 分辨率导出，填 4，源图 1 像素 = 游戏 1 像素）。
    /// </summary>
    [Export] public float ArtScale { get; set; } = 1f;
    /// <summary>
    /// 在 ArtScale 之上再分别拉横向 / 纵向（默认 1, 1 不变形）。纵向小于 1 就把身体压扁贴地（守坑人这样）；脚底仍对准地面。
    /// </summary>
    [Export] public Vector2 ArtStretch { get; set; } = Vector2.One;
    /// <summary>
    /// 贴地方式。false（默认）：每格底边中点就是脚底。true：每段动画里，所有帧中最低的那个不透明像素对准地面
    /// （美术每格底下留的空白不一样时用，守坑人这样）。
    /// </summary>
    [Export] public bool GroundToContent { get; set; }
    /// <summary>
    /// 每段动画的脚底行（动作名 → 源图像素，从帧顶往下数）：这一行对准地面，优先于 GroundToContent。
    /// 美术各张图的格子高度不一样、尾巴比爪子低（按最低像素贴地会浮空）时用，例如龙蛇泥人。没写的动作照旧。
    /// </summary>
    [Export] public Godot.Collections.Dictionary<string, float> ArtGroundLines { get; set; } = new();
    /// <summary>美术图画朝右（默认敌人的图画朝左）。守坑人的图画朝右。</summary>
    [Export] public bool ArtFacesRight { get; set; }
    /// <summary>
    /// 动作名 → 美术名：文件名先按美术名找 spr_enemy_&lt;Kind&gt;_&lt;美术名&gt;.png，没有再按动作名找。
    /// 动作名：idle / patrol / chase / attack_windup / attack_active / attack_recover / hurt / flee / dead（守坑人另有自己的）。
    /// 例：祈祷泥人 idle → pray、attack_active → counter；所有敌人 dead → death；走路的 patrol、chase → walk。
    /// </summary>
    [Export] public Godot.Collections.Dictionary<string, string> ArtNames { get; set; } = new();

    [ExportGroup("感知与巡逻")]
    /// <summary>水平方向看得见玩家的距离。</summary>
    [Export] public float VisionRange { get; set; } = 320f;
    /// <summary>竖直方向的容差：玩家脚底和自己脚底的高度差超过它就当作看不见（站在别的平台上）。</summary>
    [Export] public float VisionHeight { get; set; } = 128f;
    /// <summary>没看见玩家时，在出生点左右来回走动的距离；0 表示原地不动。</summary>
    [Export] public float PatrolDistance { get; set; }

    [ExportGroup("攻击")]
    [Export] public HitSpec AttackSpec { get; set; }
    /// <summary>水平距离小于等于它时开始前摇。</summary>
    [Export] public float AttackRange { get; set; } = 96f;
    [Export] public float AttackWindup { get; set; } = 0.5f;
    [Export] public float AttackActive { get; set; } = 0.15f;
    [Export] public float AttackRecover { get; set; } = 0.6f;
    /// <summary>冲锋型：判定期间的冲刺速度（方向在前摇开始时锁定）。</summary>
    [Export] public float ChargeSpeed { get; set; } = 600f;

    [ExportGroup("远程")]
    /// <summary>远程型：投掷物的飞行参数（重力、半径、寿命）；伤害仍是 AttackSpec。</summary>
    [Export] public ProjectileSpec ThrowSpec { get; set; }
    /// <summary>远程型：抛物线的水平速度（像素 / 秒），飞行时间 = 水平距离 / 它。</summary>
    [Export] public float ThrowSpeed { get; set; } = 420f;
    /// <summary>远程型：出手点相对脚底的位置（按朝右摆，朝左时左右翻转）。</summary>
    [Export] public Vector2 ThrowOrigin { get; set; } = new(20f, -56f);

    [ExportGroup("受击")]
    /// <summary>被打（没死）后的硬直时长。</summary>
    [Export] public float HurtStun { get; set; } = 0.3f;
    /// <summary>受到没打死它的攻击后逃跑的概率；被动型没逃跑就起身反击，攻击型没逃跑就进受击硬直。</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float FleeChance { get; set; }
    [Export] public float FleeSpeed { get; set; } = 220f;
    [Export] public float FleeDuration { get; set; } = 1.5f;

    [ExportGroup("音效（SoundBank 的组名，见 assets/audio/sfx）")]
    /// <summary>被打中没死时。</summary>
    [Export] public string HitSound { get; set; } = SoundBank.MinionHit;
    /// <summary>被打死时；这一组还没有文件就用 HitSound。</summary>
    [Export] public string DeathSound { get; set; } = SoundBank.MinionDeath;

    [ExportGroup("掉落")]
    [Export] public DropTable Drops { get; set; }
}
