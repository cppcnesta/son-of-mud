namespace SonOfMud.Narrative.Runtime;

/// <summary>
/// 要等播完的舞台效果里，播的时候需要把对话框收起来的（比如整屏的演出，不能让上一句台词挡着画面）。
/// [效果] 开始播之前问一次；返回 true 就先收起对话框，下一句台词出来时再照常打开。
/// </summary>
public interface IHidesDialogEffect
{
    bool HidesDialog(string[] args);
}
