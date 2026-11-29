using Godot;
using Godot.Collections;
using SonOfMud.Core;

namespace SonOfMud.World;

/// <summary>
/// 条件图片：条件（Requirement）成立之前把 Targets 里的节点藏起来，成立后显示（比如打赢守坑人后才出现的背景图）。
/// 收到 VariableChanged / AbilityUnlocked 时重新判断；进房间、读档时按当时的进度直接定。
/// 只在游戏里起作用：编辑器里打开场景照常看得到这些图，方便摆位置。
/// 常和条件地形（ConditionalTerrain，ShowTiles 关掉）一起用：图片画出新路，地形只管能踩能爬、自己不显示。
/// </summary>
[GlobalClass]
public partial class ConditionalVisibility : Node
{
    [Export] public GateRequirement Requirement { get; set; }
    /// <summary>要跟着条件显示 / 隐藏的节点（一般是背景里的 Parallax2D）。</summary>
    [Export] public Array<NodePath> Targets { get; set; } = new();

    public bool Shown { get; private set; }

    public override void _EnterTree()
    {
        if (Events.Instance == null) return;
        Events.Instance.VariableChanged += OnVariableChanged;
        Events.Instance.AbilityUnlocked += OnAbilityUnlocked;
    }

    public override void _ExitTree()
    {
        if (Events.Instance == null) return;
        Events.Instance.VariableChanged -= OnVariableChanged;
        Events.Instance.AbilityUnlocked -= OnAbilityUnlocked;
    }

    public override void _Ready() => Refresh();

    private void OnVariableChanged(StringName key, Variant value) => Refresh();
    private void OnAbilityUnlocked(StringName abilityId) => Refresh();

    public void Refresh()
    {
        Shown = GameSession.Progress.Meets(Requirement, out _);
        foreach (NodePath path in Targets)
            if (GetNodeOrNull(path) is CanvasItem item) item.Visible = Shown;
    }
}
