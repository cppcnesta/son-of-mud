using System;
using Godot;

namespace SonOfMud.Narrative.World;

/// <summary>水闸演出的一层画布：自己不存数据，_Draw 时回调 <see cref="Painter"/>（由 <see cref="FloodSluice"/> 运行时建，不存进场景）。</summary>
public partial class FloodDrawLayer : Node2D
{
    public Action<FloodDrawLayer> Painter { get; set; }

    public override void _Draw() => Painter?.Invoke(this);

    /// <summary>画一个椭圆（DrawCircle 加缩放）。</summary>
    public void DrawEllipse(Vector2 center, Vector2 radius, Color color)
    {
        if (radius.X <= 0.1f || radius.Y <= 0.1f) return;
        DrawSetTransform(center, 0f, radius);
        DrawCircle(Vector2.Zero, 1f, color);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
