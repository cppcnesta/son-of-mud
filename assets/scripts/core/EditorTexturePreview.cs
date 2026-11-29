using Godot;

namespace SonOfMud.Core;

/// <summary>
/// 界面模板里放图的 TextureRect（比如对话框的立绘 Portrait/Image）：游戏里由各自的界面脚本填图，这个脚本什么都不做；
/// 编辑器里（[Tool]）图是空的时候先显示 <see cref="PreviewTexture"/>（一张现成的美术），并藏起同一层名为 Placeholder 的色块，
/// 打开场景就能看到实际效果。只在编辑器里存在：保存场景前还原（图清空、色块照原样），不存进场景，保存后再显示。
/// </summary>
[Tool]
[GlobalClass]
public partial class EditorTexturePreview : TextureRect
{
    /// <summary>编辑器里拿来预览的图（存进场景的只是这个引用）。</summary>
    [Export] public Texture2D PreviewTexture { get; set; }

    public bool PreviewShown { get; private set; }

    private bool _placeholderWasVisible;

    public override void _Notification(int what)
    {
        if (what == NotificationEditorPreSave || what == NotificationExitTree) HidePreview();
        else if ((what == NotificationEditorPostSave || what == NotificationEnterTree) && Engine.IsEditorHint()) ShowPreview();
    }

    public void ShowPreview()
    {
        HidePreview();
        if (Texture != null || PreviewTexture == null) return;
        Texture = PreviewTexture;
        if (GetParent()?.GetNodeOrNull<CanvasItem>("Placeholder") is { } placeholder)
        {
            _placeholderWasVisible = placeholder.Visible;
            placeholder.Visible = false;
        }
        PreviewShown = true;
    }

    public void HidePreview()
    {
        if (!PreviewShown) return;
        PreviewShown = false;
        Texture = null;
        if (GetParent()?.GetNodeOrNull<CanvasItem>("Placeholder") is { } placeholder) placeholder.Visible = _placeholderWasVisible;
    }
}
