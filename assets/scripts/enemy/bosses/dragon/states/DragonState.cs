using SonOfMud.Enemy.States;

namespace SonOfMud.Enemy.Bosses.Dragon.States;

/// <summary>龙蛇泥人状态基类：B 是拥有者 DragonBoss，D 是它的数值。</summary>
public partial class DragonState : EnemyState
{
    protected DragonBoss B => (DragonBoss)E;
    protected DragonData D => B.Dragon;
}
