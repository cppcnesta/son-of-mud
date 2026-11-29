using Godot;
using SonOfMud.Core;

namespace SonOfMud.Save;

/// <summary>
/// 存档点：按交互键发 Events.SaveRequested。复活位置是同一房间里名为 Save 的出生点（生成器放在存档点脚下）。
/// 填了 StoryScript / StoryLabel 时，存完档接着播这段剧情，只播一次（看过 = 变量 seen.&lt;剧本&gt;.&lt;标签&gt;，和剧情触发器同一个）：
/// S3_03 的雕像存档点第一次存档后播 CG4「流星」。
/// </summary>
[GlobalClass]
public partial class SavePoint : Area2D, IInteractable
{
    [Export] public StringName SavePointId { get; set; } = "";
    [Export] public string PromptText { get; set; } = "存档";
    /// <summary>存完档接着播的剧情（只播一次）；不填就只存档。</summary>
    [Export] public string StoryScript { get; set; } = "";
    [Export] public string StoryLabel { get; set; } = "";

    /// <summary>剧情看过的变量，格式和 StoryTrigger.SeenKeyFor 一样。</summary>
    public string StorySeenKey => $"seen.{StoryScript}.{StoryLabel}";

    public string Prompt => PromptText;

    public override void _Ready()
    {
        CollisionLayer = Layers.Interact;
        CollisionMask = 0;
        Monitoring = false;
    }

    public bool CanInteract(Node2D actor) => !string.IsNullOrEmpty(SavePointId.ToString());

    public void Interact(Node2D actor)
    {
        if (!CanInteract(actor)) return;
        Events.Instance?.EmitSignal(Events.SignalName.SaveRequested, SavePointId);
        if (!string.IsNullOrEmpty(StoryScript) && !string.IsNullOrEmpty(StoryLabel) && !GameSession.Progress.Flag(StorySeenKey))
            Events.Instance?.EmitSignal(Events.SignalName.StoryRequested, StoryScript, StoryLabel);
    }
}
