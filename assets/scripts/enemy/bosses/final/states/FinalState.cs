using SonOfMud.Core;
using SonOfMud.Enemy.States;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 最终 Boss 状态基类：B 是拥有者（塔姆图或伊姆杜），D 是共用数值。
/// 缺图时按战斗策划表「动画的凑法」替补：<see cref="Pick"/> 有图就播，没有就停在替补动画的最后一帧。
/// </summary>
public partial class FinalState : EnemyState
{
    protected FinalBossBody B => (FinalBossBody)E;
    protected FinalBossData D => B.Final;

    private string _anim = "";
    private bool _freeze;

    public override string AnimName => _anim;
    public override bool AnimFreezeLast => _freeze;

    /// <summary>进入状态时选动画：primary 有图就播它，否则依次找 fallbacks，用替补时停在它的最后一帧。</summary>
    protected void Pick(string primary, params string[] fallbacks)
    {
        _freeze = false;
        _anim = primary;
        if (B.HasArt(primary)) return;
        foreach (string fallback in fallbacks)
        {
            if (!B.HasArt(fallback)) continue;
            _anim = fallback;
            _freeze = true;
            return;
        }
    }

    /// <summary>直接指定动画（不替补、不停帧）。</summary>
    protected void Play(string anim)
    {
        _anim = anim;
        _freeze = false;
    }

    public override void Enter(StateMsg msg) => B.OnStateEntered();
}
