using Godot;
using SonOfMud.Core;

namespace SonOfMud.Combat;

/// <summary>
/// 投掷物的飞行参数（assets/data/combat/*.tres）。伤害不在这里，沿用 HitSpec / Hit。
/// 敌人扔泥肝和玩家扔泥肝可以共用同一份。
/// </summary>
[GlobalClass]
public partial class ProjectileSpec : KeptResource
{
    /// <summary>向下的重力加速度（像素 / 秒²）；0 表示直线飞行。</summary>
    [Export] public float Gravity { get; set; } = 1200f;
    /// <summary>判定半径（圆形），同时用来撞世界碰撞。</summary>
    [Export] public float Radius { get; set; } = 10f;
    /// <summary>最长飞行时间（秒），到了自己消失。</summary>
    [Export] public float MaxLifetime { get; set; } = 4f;
    [Export] public Color Tint { get; set; } = new(0.55f, 0.2f, 0.16f);
    /// <summary>
    /// 飞行时显示的图（可选）。为空时画 Tint 色的圆（占位）。图画朝左，飞行时按速度方向转；
    /// 和角色同一个比例：源图 4 像素 = 游戏里 1 像素（判定仍是 Radius 的圆）。
    /// </summary>
    [Export] public Texture2D Texture { get; set; }
    /// <summary>图是横排几帧（比如 spr_item_mud_liver_fly_4x1 是 4 帧）：飞行时按 <see cref="TextureFps"/> 循环播。1 = 单张图。</summary>
    [Export(PropertyHint.Range, "1,32,1")] public int TextureFrames { get; set; } = 1;
    [Export] public float TextureFps { get; set; } = 12f;
    /// <summary>源图像素 ÷ 游戏像素。角色美术是 4；小图（比如 32 像素一帧的泥肝）可以设小一点，显示得大些。</summary>
    [Export] public float TextureSourceScale { get; set; } = Projectile.TextureSourceScale;
    /// <summary>图朝飞行方向转（图画朝左）。翻滚类的图（帧里自己在转）关掉。</summary>
    [Export] public bool FaceVelocity { get; set; } = true;
}
