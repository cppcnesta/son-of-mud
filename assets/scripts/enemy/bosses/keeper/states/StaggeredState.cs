using Godot;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Keeper.States;

/// <summary>
/// 被反制僵直：StaggerWindow.Begin()——5 秒、受到 2 倍伤害、每受一次伤剩余时间减 1 秒（Combat 已有组件计时）。
/// 僵直结束时蝎尾冷却 EndCast（这时才开始重新充 20 秒），出招间隔重新计满 → 巡游。
/// </summary>
public partial class StaggeredState : KeeperState
{
    public override string DisplayName => "反制僵直";
    public override string AnimName => "staggered";

    public override void Enter(StateMsg msg)
    {
        K.Stop();
        K.Stagger.Begin();
        K.SetGemLit(true); // 宝石变红：只有这时脸才能挨打
        _tailFrom = K.TailTip;
        _tailLeft = K.TailShown ? TailRetract : 0f;
    }

    /// <summary>被挡住的长尾巴弹回背上用的时间（秒）。</summary>
    private const float TailRetract = 0.3f;
    private Vector2 _tailFrom;
    private float _tailLeft;

    public override void Exit()
    {
        K.Stagger.End();
        K.SetGemLit(false);
        K.HideTail();
    }

    public override void PhysicsUpdate(double delta)
    {
        K.Stop();
        K.ApplyGravity((float)delta);
        if (_tailLeft > 0f)
        {
            _tailLeft -= (float)delta;
            if (_tailLeft <= 0f) K.HideTail();
            else K.PoseTail(_tailFrom.Lerp(K.TailRestTip, 1f - _tailLeft / TailRetract));
        }
        if (K.Stagger.Active) return;
        K.Tail.EndCast();
        K.RestartAttackGap(); // 出招间隔从这里重新计满
        Machine.TransitionTo<ApproachState>();
    }
}
