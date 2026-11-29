using Godot;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>
/// 走位：想停在「头尖离主角 StopDistance」的地方（主角在哪边就停在哪边），走路只移动不改朝向，头始终朝主角。
/// - 主角钻到身子底下（离身体中心不到 TooClose）时往后退开；这一边场地不够站，就从主角身下走到另一边去。
/// - 出招：出招间隔走完、主角不在身子底下时，冷却好的招里：头尖前 SweepRange 以内且横扫好了 → 横扫；
///   BiteRange 以内且啃咬好了 → 啃咬；都不满足就继续走位。
/// 动画：走的时候播 approach，到位停下播 dormant。
/// </summary>
public partial class ApproachState : DragonState
{
    private const float ArriveDistance = 8f;

    /// <summary>当前想去的位置（全局 X）。</summary>
    public float TargetX { get; private set; }
    public bool Moving { get; private set; }
    /// <summary>从主角身下走到另一边的次数。</summary>
    public int Crossings { get; private set; }
    private float _crossSide;

    public override string DisplayName => Moving ? "走位" : "走位（停）";
    public override string AnimName => Moving ? "approach" : "dormant";

    public override void Enter(StateMsg msg)
    {
        Moving = false;
        _crossSide = 0f;
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.ApplyGravity(dt);
        if (!B.HasTarget)
        {
            B.Stop();
            return;
        }
        float dx = B.DxToTarget;
        bool underBody = Mathf.Abs(dx) < D.TooClose;
        if (B.AttackGapRemaining <= 0f && !underBody)
        {
            float head = B.HeadDistance;
            if (B.Sweep.IsReady && head <= D.SweepRange)
            {
                Machine.TransitionTo<SweepWindupState>();
                return;
            }
            if (B.Bite.IsReady && head <= D.BiteRange)
            {
                Machine.TransitionTo<BiteWindupState>();
                return;
            }
        }
        B.FaceTargetOutsideDeadzone();

        float player = B.Target.GlobalPosition.X;
        // 自己在主角哪一边：1 右边，-1 左边（几乎重合时按「头朝主角」反推）
        float side = _crossSide != 0f ? _crossSide : Mathf.Abs(dx) > 0.5f ? -Mathf.Sign(dx) : -B.Facing;
        float reach = D.HeadReach + D.StopDistance;
        float target = Mathf.Clamp(player + side * reach, B.MinX, B.MaxX);
        // 这一边的场地不够站（退到边上主角还在身子底下）：换到主角另一边去
        if (_crossSide == 0f && Mathf.Abs(target - player) < D.TooClose)
        {
            _crossSide = -side;
            Crossings++;
            target = Mathf.Clamp(player - side * reach, B.MinX, B.MaxX);
        }
        if (_crossSide != 0f && Mathf.Abs(B.GlobalPosition.X - target) <= ArriveDistance) _crossSide = 0f;
        TargetX = target;

        float move = target - B.GlobalPosition.X;
        bool moving = Mathf.Abs(move) > ArriveDistance && B.Move(Mathf.Sign(move), D.MoveSpeed);
        if (!moving) B.Stop();
        if (moving != Moving)
        {
            Moving = moving;
            B.Animator?.Refresh();
        }
    }
}
