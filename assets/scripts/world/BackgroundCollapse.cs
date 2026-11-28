using System.Collections.Generic;
using Godot;
using SonOfMud.Core;

namespace SonOfMud.World;

/// <summary>
/// 场景崩坏、换成另一套背景（终末之室：塔姆图裂开时，旧场景碎成一块块掉下去，露出伊姆杜阶段的背景）。
/// 放在房间的 Background 下面，只听 Events，不认识 Enemy：
/// - 收到 Events.StoryEventRaised(EventName, SwapId)（Boss 发，剧本里也可以写 [事件 换背景 imdugud]）→ 崩坏；
/// - 进房间时 ShowWhenFlag 已经是 true（Boss 已经打赢）→ 直接是新背景，不播崩坏。
/// 崩坏：OldLayers 下每张 Sprite2D 按它此刻在屏幕上的样子（含视差位置）切成 PieceCols × PieceRows 块，旧层隐藏；
/// 碎块从 Origin（全局坐标，例如塔姆图的心脏）附近先裂开，越远越晚，先抖一下再带着旋转往下掉、慢慢变淡，Duration 秒后清掉。
/// 碎块画在 RubbleZ（在伊姆杜前面、地形和主角后面），所以新背景和伊姆杜是从碎块后面露出来的。
/// 同时显示 NewBackground，震屏一次。
/// </summary>
[GlobalClass]
public partial class BackgroundCollapse : Node
{
    [Export] public string EventName { get; set; } = "换背景";
    [Export] public string SwapId { get; set; } = "";
    /// <summary>这个变量为 true 时一进房间就是新背景（空表示不用）。</summary>
    [Export] public StringName ShowWhenFlag { get; set; } = "";
    /// <summary>要崩掉的旧背景（它下面所有的 Sprite2D）。</summary>
    [Export] public NodePath OldLayers { get; set; } = "";
    /// <summary>崩坏后露出来的新背景（平时隐藏）。</summary>
    [Export] public NodePath NewBackground { get; set; } = "";

    [ExportGroup("崩坏")]
    [Export] public int PieceCols { get; set; } = 9;
    [Export] public int PieceRows { get; set; } = 6;
    /// <summary>从开始到最后一块消失（秒）。</summary>
    [Export] public float Duration { get; set; } = 1.6f;
    /// <summary>最远的碎块比最近的晚多久开始掉（秒）。</summary>
    [Export] public float Spread { get; set; } = 0.55f;
    /// <summary>开始掉之前抖多久（秒）。</summary>
    [Export] public float ShakeSeconds { get; set; } = 0.18f;
    [Export] public float Gravity { get; set; } = 2200f;
    /// <summary>碎块画在哪一层（绝对 Z）：伊姆杜（-2）前面，地形和主角（0）后面。</summary>
    [Export] public int RubbleZ { get; set; } = -1;
    [Export] public float ShakeStrength { get; set; } = 10f;
    [Export] public float ShakeDuration { get; set; } = 0.9f;
    /// <summary>碎块从哪里开始裂（房间坐标，默认是塔姆图胸口的心脏附近）。</summary>
    [Export] public Vector2 Origin { get; set; } = new(1040f, 1000f);

    /// <summary>已经换成新背景（播过崩坏或进房间时就是新的）。</summary>
    public bool Applied { get; private set; }
    /// <summary>正在播崩坏。</summary>
    public bool Collapsing => _rubble != null;
    public int PieceCount { get; private set; }
    public float Elapsed { get; private set; }
    public Node2D Rubble => _rubble;

    private sealed class Piece
    {
        public Sprite2D Sprite;
        public Vector2 Start;
        public Vector2 Velocity;
        public float Spin;
        public float Delay;
    }

    private readonly List<Piece> _pieces = new();
    private Node2D _rubble;
    private RandomNumberGenerator _rng = new() { Seed = 4271 };

    public override void _EnterTree()
    {
        if (Events.Instance != null) Events.Instance.StoryEventRaised += OnStoryEvent;
    }

    public override void _ExitTree()
    {
        if (Events.Instance != null) Events.Instance.StoryEventRaised -= OnStoryEvent;
    }

    public override void _Ready()
    {
        if (GetNodeOrNull<CanvasItem>(NewBackground) is { } fresh && !Applied) fresh.Visible = false;
        if (!string.IsNullOrEmpty(ShowWhenFlag.ToString()) && GameSession.Progress.Flag(ShowWhenFlag)) ApplyInstant();
        SetProcess(false);
    }

    private void OnStoryEvent(string name, string arg)
    {
        if (name == EventName && arg == SwapId) Collapse();
    }

    /// <summary>不播动画，直接换成新背景。</summary>
    public void ApplyInstant()
    {
        Applied = true;
        if (GetNodeOrNull<CanvasItem>(OldLayers) is { } old) old.Visible = false;
        if (GetNodeOrNull<CanvasItem>(NewBackground) is { } fresh) fresh.Visible = true;
    }

    /// <summary>播崩坏（只播一次）。</summary>
    public void Collapse()
    {
        if (Applied) return;
        var old = GetNodeOrNull<CanvasItem>(OldLayers);
        Node parent = GetParent();
        if (old == null || parent == null)
        {
            ApplyInstant();
            return;
        }
        _rubble = new Node2D { Name = "Rubble", ZIndex = RubbleZ, ZAsRelative = false };
        parent.AddChild(_rubble);
        // Origin 是房间坐标（本节点在 房间/Background 下面）
        Vector2 origin = (parent.GetParent() is Node2D room ? room.GlobalPosition : Vector2.Zero) + Origin;
        // 后面的层先加，前面的层后加：碎块之间的前后关系和原来一样（同一个 Z 里按加入顺序画）
        var sprites = new List<Sprite2D>();
        Collect(old, sprites);
        sprites.Sort((a, b) => a.ZIndexOf().CompareTo(b.ZIndexOf()));
        float farthest = 1f;
        foreach (Sprite2D sprite in sprites) Shatter(sprite, origin, ref farthest);
        foreach (Piece piece in _pieces) piece.Delay = piece.Delay / farthest * Spread + _rng.RandfRange(0f, 0.08f);
        PieceCount = _pieces.Count;
        old.Visible = false;
        if (GetNodeOrNull<CanvasItem>(NewBackground) is { } fresh) fresh.Visible = true;
        Applied = true;
        Elapsed = 0f;
        Events.Instance?.EmitSignal(Events.SignalName.CameraShakeRequested, ShakeStrength, ShakeDuration);
        SetProcess(true);
    }

    private static void Collect(Node node, List<Sprite2D> list)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is CanvasItem { Visible: false }) continue;
            if (child is Sprite2D { Texture: not null } sprite) list.Add(sprite);
            Collect(child, list);
        }
    }

    /// <summary>把一张图按此刻屏幕上的位置切成碎块（Delay 先记距离，之后统一换算成秒）。</summary>
    private void Shatter(Sprite2D sprite, Vector2 origin, ref float farthest)
    {
        Texture2D texture = sprite.Texture;
        Vector2 size = sprite.RegionEnabled ? sprite.RegionRect.Size : texture.GetSize();
        Vector2 regionOrigin = sprite.RegionEnabled ? sprite.RegionRect.Position : Vector2.Zero;
        Vector2 topLeft = sprite.Centered ? -size * 0.5f : Vector2.Zero;
        topLeft += sprite.Offset;
        Transform2D xf = sprite.GlobalTransform;
        int cols = Mathf.Max(1, PieceCols), rows = Mathf.Max(1, PieceRows);
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                var cell = new Rect2(size.X * c / cols, size.Y * r / rows, size.X / cols, size.Y / rows);
                Vector2 centerLocal = topLeft + cell.Position + cell.Size * 0.5f;
                Vector2 center = xf * centerLocal;
                var piece = new Sprite2D
                {
                    Texture = new AtlasTexture { Atlas = texture, Region = new Rect2(regionOrigin + cell.Position, cell.Size) },
                    Centered = true,
                    GlobalPosition = center,
                    Rotation = xf.Rotation,
                    Scale = xf.Scale,
                    Modulate = sprite.Modulate * sprite.SelfModulate,
                };
                _rubble.AddChild(piece);
                piece.GlobalPosition = center;
                float distance = center.DistanceTo(origin);
                farthest = Mathf.Max(farthest, distance);
                float away = Mathf.Sign(center.X - origin.X);
                _pieces.Add(new Piece
                {
                    Sprite = piece,
                    Start = center,
                    Velocity = new Vector2(away * _rng.RandfRange(40f, 220f), _rng.RandfRange(-260f, -40f)),
                    Spin = _rng.RandfRange(-2.4f, 2.4f),
                    Delay = distance,
                });
            }
        }
    }

    public override void _Process(double delta)
    {
        if (_rubble == null) return;
        Elapsed += (float)delta;
        foreach (Piece piece in _pieces)
        {
            if (!IsInstanceValid(piece.Sprite)) continue;
            float t = Elapsed - piece.Delay;
            if (t < 0f)
            {
                // 裂开前抖一下
                float shake = Elapsed > piece.Delay - ShakeSeconds ? 3f : 0f;
                piece.Sprite.GlobalPosition = piece.Start + new Vector2(_rng.RandfRange(-shake, shake), _rng.RandfRange(-shake, shake));
                continue;
            }
            piece.Sprite.GlobalPosition = piece.Start + piece.Velocity * t + new Vector2(0f, 0.5f * Gravity * t * t);
            piece.Sprite.Rotation = piece.Spin * t;
            float life = Mathf.Max(0.05f, Duration - piece.Delay);
            float alpha = Mathf.Clamp(1f - (t - life * 0.45f) / (life * 0.55f), 0f, 1f);
            piece.Sprite.Modulate = new Color(piece.Sprite.Modulate, alpha);
        }
        if (Elapsed >= Duration) Finish();
    }

    private void Finish()
    {
        _pieces.Clear();
        if (_rubble != null && IsInstanceValid(_rubble)) _rubble.QueueFree();
        _rubble = null;
        SetProcess(false);
    }
}

internal static class CollapseZ
{
    /// <summary>这张图最终画在哪个 Z（沿着父节点往上加，遇到绝对 Z 为止）。</summary>
    public static int ZIndexOf(this CanvasItem item)
    {
        int z = 0;
        for (Node node = item; node is CanvasItem ci; node = node.GetParent())
        {
            z += ci.ZIndex;
            if (!ci.ZAsRelative) break;
        }
        return z;
    }
}
