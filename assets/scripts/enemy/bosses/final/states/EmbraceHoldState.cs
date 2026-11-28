using Godot;
using SonOfMud.Core;

namespace SonOfMud.Enemy.Bosses.Final.States;

/// <summary>
/// 抱着主角（embrace_hold 循环；没画时停在 embrace 最后一帧）：最长 HoldMax 秒，每 HoldTick 秒扣一次血（HoldSpec，不能格挡），
/// 主角每按一下挣脱键剩余时间减 MashReduce。剩余时间到 0、主角挣脱或倒下 → 放开（弹开 + 无敌）→ 后摇（不加倍）。
/// 抱着的时候不出别的招。
/// </summary>
public partial class EmbraceHoldState : FinalState
{
    public float Remaining { get; private set; }
    public float Held { get; private set; }
    public int Ticks { get; private set; }
    private int _countedPresses;

    public override string DisplayName => "抱住";

    public override void Enter(StateMsg msg)
    {
        Pick("embrace_hold", "embrace", "embrace_windup", "idle");
        B.Stop();
        Remaining = D.HoldMax;
        Held = 0f;
        Ticks = 0;
        _countedPresses = 0;
        base.Enter(msg);
    }

    public override void PhysicsUpdate(double delta)
    {
        float dt = (float)delta;
        B.Stop();
        B.ApplyGravity(dt);
        if (!B.Holding)
        {
            Finish();
            return;
        }
        int presses = B.Grabbed.MashPresses;
        if (presses > _countedPresses)
        {
            Remaining -= (presses - _countedPresses) * D.MashReduce;
            _countedPresses = presses;
        }
        Remaining -= dt;
        Held += dt;
        // 每抱满 HoldTick 秒扣一次（抱满 3 秒：1、2、3 秒各一次）；先扣再看要不要放开
        int due = D.HoldTick > 0f ? Mathf.FloorToInt((Held + 0.0001f) / D.HoldTick) : 0;
        while (Ticks < due && B.Holding)
        {
            Ticks++;
            B.OpenAttack(B.EmbraceHitBox, D.HoldSpec, "hold");
            B.EmbraceHitBox?.Deactivate();
        }
        if (Remaining <= 0.000001f || !B.Holding) Finish();
    }

    private void Finish()
    {
        B.ReleaseGrab();
        Machine.TransitionTo<EmbraceRecoverState>(StateMsg.With(false));
    }

    public override void Exit()
    {
        B.EmbraceHitBox?.Deactivate();
        B.ReleaseGrab();
    }
}
