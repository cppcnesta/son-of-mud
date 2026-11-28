using Godot;

namespace SonOfMud.Combat;

/// <summary>
/// 能被敌人抓住的一方（最终 Boss 的拥抱，战斗策划表 6.2「拥抱的挣脱规则」）。敌人只通过这个接口抓人，不认识玩家类：
/// - <see cref="TryGrab"/>：被抓住（不能移动、不能出招，播 stunned），身体被拉到 holdPoint（脚的位置，全局坐标）；
/// - 抓着期间玩家每按一下挣脱键（攻击 J / 跳跃 空格）<see cref="MashPresses"/> 加 1，由抓人的一方决定什么时候放开；
/// - 抓着期间照样能挨打（扣血、受击声），但不会被打出抓取状态；
/// - <see cref="Release"/>：放开，沿「from → 自己」方向弹开 knockback，之后 invulnerableSeconds 秒内不受伤。
/// </summary>
public interface IGrabbable
{
    bool IsGrabbed { get; }
    /// <summary>这一次被抓住以后按了几下挣脱键。</summary>
    int MashPresses { get; }
    /// <summary>抓住；已经倒下等抓不了时返回 false。</summary>
    bool TryGrab(Node grabber, Vector2 holdPoint);
    /// <summary>放开（只有抓住它的那一方放开才算数）。</summary>
    void Release(Node grabber, Vector2 from, float knockback, float invulnerableSeconds);
}
