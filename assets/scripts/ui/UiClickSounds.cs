using Godot;
using SonOfMud.Core;

namespace SonOfMud.UI;

/// <summary>
/// 界面按键音（自动加载 UiSounds）：全工程所有按钮按下时随机播一个 UI_Click（SoundBank 组，不连着两次一样）。
/// - 不用每个界面自己接：盯着场景树，任何按钮（BaseButton：主页面、暂停菜单、收集页、对话选项……）一进树就接上 Pressed。
///   鼠标点、键盘 / 手柄确认都走 Pressed；被禁用的按钮不会发 Pressed，所以不响。
/// - 暂停中也响（打击感服务一直运行，声音挂在它下面，换场景也不会被切断）。
/// - 个别按钮不想响：给它加元数据 ui_silent（任意值）。
/// </summary>
public partial class UiClickSounds : Node
{
    /// <summary>按钮上有这个元数据就不响。</summary>
    public static readonly StringName SilentMeta = "ui_silent";
    private static readonly StringName Hooked = "_ui_click_hooked";

    public static UiClickSounds Instance { get; private set; }

    /// <summary>接上按键音的按钮次数（测试用）。</summary>
    public int Hooks { get; private set; }

    public override void _EnterTree()
    {
        if (Instance != null && Instance != this)
        {
            QueueFree();
            return;
        }
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        GetTree().NodeAdded += OnNodeAdded;
        HookAll(GetTree().Root);
    }

    public override void _ExitTree()
    {
        if (Instance != this) return;
        GetTree().NodeAdded -= OnNodeAdded;
        Instance = null;
    }

    private void HookAll(Node node)
    {
        OnNodeAdded(node);
        foreach (Node child in node.GetChildren()) HookAll(child);
    }

    private void OnNodeAdded(Node node)
    {
        // 同一个按钮离开再进树（换父节点）时不重复接
        if (node is not BaseButton button || button.HasMeta(Hooked)) return;
        button.SetMeta(Hooked, true);
        button.Pressed += () => OnPressed(button);
        Hooks++;
    }

    private static void OnPressed(BaseButton button)
    {
        if (!IsInstanceValid(button) || button.HasMeta(SilentMeta)) return;
        SoundBank.Play(SoundBank.UiClick);
    }
}
