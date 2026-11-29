using System;
using System.Collections.Generic;
using Godot;
using SonOfMud.Camera;
using SonOfMud.Combat;
using SonOfMud.Core;
using SonOfMud.Narrative.Runtime;
using SonOfMud.Player;

namespace SonOfMud.Narrative.World;

/// <summary>
/// S2_03 水闸的放水演出，同时是舞台效果 <c>[效果 水闸 劈开]</c> / <c>[效果 水闸 开闸]</c> / <c>[效果 水闸 退水]</c>（剧本 t_site.orph「水闸之后」）。
/// 怎么打开：主角切成水形态（Shift）朝闸门劈一刀 → 播剧本「水闸之后」（<see cref="StrikeScript"/> / <see cref="StrikeLabel"/>）；
///   泥形态劈上去打不开，提示条说一句 <see cref="WrongFormText"/>。闸门的受击框在运行时按闸门位置建（不存进场景）。
/// 劈开（播完剧本才继续）：主角原地不动，闸门被劈得抖两下后抬起，后面和开闸一样放水、淹泥人。
/// 会被淹的泥人：<see cref="VictimsRoot"/> 下面所有的节点（S2_03 是 Objects/Enemy），加上 <see cref="Victims"/> 里单独列的。
/// 开闸（播完剧本才继续）：主角切换成水形态 → 塌成一滩水 → 滑到闸边、从闸门下面的缝钻进去 → 闸门被顶得抖两下后抬起（镜头轻震、拉远到全房间）
///   → 水沿平台流到左端翻下去，落点有水花 → 主角被第一股水冲出来、落回平台长回水形态 → 水位从下往上涨到 <see cref="SurfaceY"/>，水面一直轻轻起伏
///   → 泥人被淹，泡软、塌下去、散成土沉到地上。
/// 退水（播完剧本才继续）：水位退回地面以下，泥板慢慢显出来 → 右上的门板升起 → 镜头回到主角 → 主角切回原来的形态，交还控制。
/// 两段播的时候对话框都收起来（<see cref="IHidesDialogEffect"/>），上一句台词不挡画面。
/// 水用背景层 far_02 的图（<see cref="WaterSource"/>，运行时把原来那层藏起来）；闸门、门板、水流、水花、主角化水都是临时画法，等美术。
/// 读档或再进房间时，变量 <see cref="DoneFlag"/> 已经为真就直接是退水后的样子：闸门开着、门板没了、泥人只剩几堆土。
/// 坐标都是房间坐标（本节点放在房间原点）。编辑器里也会画出闸门和门板（[Tool]），方便摆位置。
/// </summary>
[Tool]
[GlobalClass]
public partial class FloodSluice : Node2D, IStageEffect, IBlockingStageEffect, IHidesDialogEffect
{
    public const string OpenAction = "开闸";
    public const string SlashAction = "劈开";
    public const string RecedeAction = "退水";
    private const string PlayerArtDirectory = "res://assets/art/player";

    [ExportGroup("剧本")]
    /// <summary>舞台效果的名字（剧本里写 [效果 水闸 开闸]）。</summary>
    [Export] public string EffectId { get; set; } = "水闸";
    /// <summary>这个变量为真时，进房间直接是退水后的样子。</summary>
    [Export] public StringName DoneFlag { get; set; } = "flood_done";
    /// <summary>整段演出的速度倍数（1 = 正常）。</summary>
    [Export(PropertyHint.Range, "0.25,3,0.05")] public float TimeScale { get; set; } = 1f;

    [ExportGroup("场景里的东西")]
    /// <summary>当水用的背景图（far_02 的 Sprite2D）；运行时藏起来，演出时拿它的图做洪水。</summary>
    [Export] public NodePath WaterSource { get; set; } = "";
    /// <summary>水退后显出来的泥板（淡入）。</summary>
    [Export] public NodePath Tablet { get; set; } = "";
    /// <summary>会被淹的泥人。</summary>
    [Export] public Godot.Collections.Array<NodePath> Victims { get; set; } = new();
    /// <summary>这个节点下面的所有泥人（敌人）都会被淹（S2_03：Objects/Enemy，往里加敌人就行）。</summary>
    [Export] public NodePath VictimsRoot { get; set; } = "";

    [ExportGroup("劈开闸门")]
    /// <summary>水形态劈中闸门时播的剧本和标签。</summary>
    [Export] public string StrikeScript { get; set; } = "t_site";
    [Export] public string StrikeLabel { get; set; } = "水闸之后";
    /// <summary>泥形态劈中闸门时提示条说的话。</summary>
    [Export] public string WrongFormText { get; set; } = "泥劈不开闸门。按 Shift 换成水形态再劈。";

    [ExportGroup("闸门")]
    [Export] public float GateLeft { get; set; } = 1482f;
    [Export] public float GateRight { get; set; } = 1538f;
    /// <summary>闸门底边（平台面）。</summary>
    [Export] public float GateBottom { get; set; } = 312f;
    /// <summary>关着时闸门板的顶边。</summary>
    [Export] public float GateTop { get; set; } = 170f;
    /// <summary>闸门框顶梁的高度。</summary>
    [Export] public float FrameTop { get; set; } = 88f;
    /// <summary>抬起多高。</summary>
    [Export] public float GateLift { get; set; } = 118f;
    /// <summary>关着时底下留的缝有多高（主角从这里钻进去）。</summary>
    [Export] public float SlitHeight { get; set; } = 10f;
    /// <summary>主角被冲出来后落在哪里（横坐标）。</summary>
    [Export] public float PlayerSpotX { get; set; } = 1608f;

    [ExportGroup("水流")]
    /// <summary>水沿平台流到哪里翻下去（平台左端）。</summary>
    [Export] public float LipX { get; set; } = 1434f;
    /// <summary>水在平台上流的高度。</summary>
    [Export] public float FlowY { get; set; } = 300f;
    /// <summary>下层地面。</summary>
    [Export] public float FloorY { get; set; } = 888f;
    [Export] public float FlowSpeed { get; set; } = 260f;
    /// <summary>翻下去时的横向速度（负数往左）。</summary>
    [Export] public float FallSpeedX { get; set; } = -190f;
    [Export] public float FallGravity { get; set; } = 1500f;

    [ExportGroup("水位")]
    /// <summary>水涨到的高度（水面）。</summary>
    [Export] public float SurfaceY { get; set; } = 420f;
    /// <summary>水图 far_02 在原来位置时水面的高度（用来对齐）。</summary>
    [Export] public float ImageSurfaceY { get; set; } = 420f;
    /// <summary>水退到哪里（在画面外）。</summary>
    [Export] public float LowY { get; set; } = 1090f;
    [Export] public float RiseSeconds { get; set; } = 3f;
    [Export] public float FallSeconds { get; set; } = 1.8f;
    /// <summary>水面平时起伏的幅度（像素）。</summary>
    [Export] public float WaveAmplitude { get; set; } = 2.6f;
    /// <summary>涨水时多出来的起伏。</summary>
    [Export] public float RiseWaveExtra { get; set; } = 4f;

    [ExportGroup("门板")]
    /// <summary>右上去下一个房间的门（临时门板），水退后升起。</summary>
    [Export] public Rect2 DoorRect { get; set; } = new(1666f, -64f, 60f, 312f);

    [ExportGroup("镜头")]
    /// <summary>开闸时镜头轻震的幅度（像素）。</summary>
    [Export] public float ShakeStrength { get; set; } = 4.5f;

    // ---------- 颜色（临时） ----------
    private static readonly Color WaterTint = new(0.392f, 0.847f, 0.937f);
    private static readonly Color SlabColor = new(0.357f, 0.29f, 0.227f);
    private static readonly Color SlabLine = new(0.235f, 0.188f, 0.153f);
    private static readonly Color FrameColor = new(0.263f, 0.224f, 0.184f);
    private static readonly Color HoleColor = new(0.047f, 0.078f, 0.094f);
    private static readonly Color DoorColor = new(0.31f, 0.267f, 0.22f);
    private static readonly Color DoorFrameColor = new(0.227f, 0.196f, 0.165f);
    private static readonly Color[] MudColors = { new(0.38f, 0.28f, 0.2f), new(0.47f, 0.33f, 0.22f), new(0.3f, 0.22f, 0.16f), new(0.55f, 0.38f, 0.25f) };

    private enum Phase { Idle, Opening, Flooded, Receding, Done }

    /// <summary>当前阶段（测试读）。</summary>
    public string State => _phase.ToString();
    /// <summary>正在播开闸或退水。</summary>
    public bool Playing => _phase is Phase.Opening or Phase.Receding;
    /// <summary>当前水面高度。</summary>
    public float Level { get; private set; }
    /// <summary>闸门抬起了多少（0 关、1 开）。</summary>
    public float GateOpen01 { get; private set; }
    /// <summary>门板升起了多少（0 关、1 开）。</summary>
    public float DoorOpen01 { get; private set; }
    /// <summary>还站着（没散成土）的泥人数。</summary>
    public int VictimsStanding { get; private set; }
    public string Id => EffectId;

    private Phase _phase = Phase.Idle;
    private float _t;
    private float _clock;
    private Action _done;
    private RandomNumberGenerator _rng = new();

    private FloodDrawLayer _gateLayer, _actorLayer, _jetLayer, _frontLayer;
    private Sprite2D _water;
    private ShaderMaterial _waterMat;
    private Sprite2D _waterSource;
    private Node2D _tablet;
    private GradientTexture2D _soft;

    // 主角
    private PlayerCharacter _player;
    private AnimatedSprite2D _playerSprite;
    private Sprite2D _mudDouble, _waterDouble;
    private ShaderMaterial _mudMat, _waterMatDouble;
    private bool _startedAsWater;
    private Vector2 _feet;      // 主角脚底（本节点坐标）
    private Vector2 _baseScale = new(0.25f, 0.25f);
    private bool _playerMoved;
    private bool _startFlip;    // 开始时主角的朝向（切换、化水时不转身）

    // 镜头
    private Camera2D _roomCam, _cam;
    private Vector2 _camFrom, _camFull;
    private float _zoomFrom = 1f, _zoomFull = 1f;

    // 时间点（开闸）
    private float _sw1, _melt0, _melt1, _slide1, _under1, _jolt0, _jolt1, _gate0, _gate1, _jet0, _jetStop, _eject0, _eject1, _reform1, _rise0, _rise1, _openEnd;
    // 时间点（退水）
    private float _fall0, _fall1, _door0, _door1, _cam0, _cam1, _back0, _back1, _recedeEnd;
    private float _slideFromX;

    private readonly List<Victim> _victims = new();
    private readonly List<Crumb> _crumbs = new();
    private readonly List<Cloud> _clouds = new();
    private readonly List<Drop> _drops = new();

    private sealed class Victim
    {
        public Node2D Node;
        public Vector2 Feet;
        public Vector2 Size;
        public Vector2 BaseScale;
        public float WetAt = -1f, SagAt = -1f;
        public bool Crumbled;
    }

    private struct Crumb
    {
        public Vector2 Pos;
        public float TargetX, Vy, Delay, Rest, Size, Born;
        public Color Color;
        public bool Settled;
    }

    private struct Cloud { public Vector2 Pos; public float Radius, Born; }

    private struct Drop { public Vector2 Pos, Vel; public float Age, Life, Radius; }

    // ---------- 生命周期 ----------

    public override void _EnterTree()
    {
        if (!Engine.IsEditorHint()) VNRegistry.Register((IStageEffect)this);
    }

    public override void _ExitTree()
    {
        if (Engine.IsEditorHint()) return;
        VNRegistry.Unregister((IStageEffect)this);
        RestorePlayerAndCamera();
        Action done = _done;
        _done = null;
        done?.Invoke();
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _rng.Seed = 20261128;
        _soft = new GradientTexture2D
        {
            Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f),
            Gradient = new Gradient { Colors = new[] { Colors.White, new Color(1, 1, 1, 0) }, Offsets = new[] { 0f, 1f } },
        };
        foreach (Node old in GetChildren()) if (old is FloodDrawLayer || old.Name == "FloodWater") old.Free();
        _gateLayer = AddLayer("GateLayer", -40, PaintGate);
        _actorLayer = AddLayer("ActorLayer", 1, PaintActors);
        _jetLayer = AddLayer("JetLayer", 2, PaintJet);
        _frontLayer = AddLayer("FrontLayer", 4, PaintFront);
        Level = LowY;
        if (Engine.IsEditorHint()) return;

        _waterSource = GetNodeOrNull<Sprite2D>(WaterSource);
        if (_waterSource != null)
        {
            _waterSource.Visible = false;
            BuildWater();
        }
        _tablet = GetNodeOrNull<Node2D>(Tablet);
        BuildStrikeBox();
        if (GameSession.Progress.Flag(DoneFlag))
        {
            _phase = Phase.Done;
            GateOpen01 = 1f;
            DoorOpen01 = 1f;
            CallDeferred(MethodName.SettleVictims);
        }
        else CallDeferred(MethodName.CollectVictims);
    }

    // ---------- 劈开闸门 ----------

    /// <summary>闸门的受击框（玩家的攻击打得到）；开过闸以后不再受击。</summary>
    public HurtBox StrikeBox { get; private set; }
    /// <summary>劈中闸门的次数（测试读）。</summary>
    public int Strikes { get; private set; }
    private double _lastWrongForm = -10.0;

    private void BuildStrikeBox()
    {
        StrikeBox = new HurtBox { Name = "GateHurtBox", EntityRoot = this, CollisionLayer = Layers.EnemyHurt, CollisionMask = 0 };
        float w = GateRight - GateLeft, h = GateBottom - GateTop;
        StrikeBox.AddChild(new CollisionShape2D { Shape = new RectangleShape2D { Size = new Vector2(w + 16f, h) }, Position = new Vector2((GateLeft + GateRight) * 0.5f, GateTop + h * 0.5f) });
        StrikeBox.Damaged += OnStruck;
        AddChild(StrikeBox);
        RefreshStrikeBox();
    }

    private void RefreshStrikeBox()
    {
        if (StrikeBox == null) return;
        bool open = _phase == Phase.Idle && !GameSession.Progress.Flag(DoneFlag);
        StrikeBox.Receiving = open;
        StrikeBox.CollisionLayer = open ? Layers.EnemyHurt : 0u;
    }

    private void OnStruck(Hit hit, int dealt)
    {
        if (_phase != Phase.Idle || GameSession.Progress.Flag(DoneFlag)) return;
        Strikes++;
        var player = (hit?.Source as PlayerCharacter) ?? GetTree().GetFirstNodeInGroup("player") as PlayerCharacter;
        if (player?.Forms == null || player.Forms.Form != FormController.Water)
        {
            // 泥形态：提示换水形态（别连着刷）
            double now = Time.GetTicksMsec() / 1000.0;
            if (now - _lastWrongForm > 1.5) Events.Instance?.EmitSignal(Events.SignalName.MessageRequested, WrongFormText);
            _lastWrongForm = now;
            return;
        }
        if (!string.IsNullOrEmpty(StrikeScript) && !string.IsNullOrEmpty(StrikeLabel))
            Events.Instance?.EmitSignal(Events.SignalName.StoryRequested, StrikeScript, StrikeLabel);
    }

    private FloodDrawLayer AddLayer(string name, int z, Action<FloodDrawLayer> painter)
    {
        var layer = new FloodDrawLayer { Name = name, ZIndex = z, Painter = painter };
        AddChild(layer);
        return layer;
    }

    private void BuildWater()
    {
        Texture2D tex = _waterSource.Texture;
        if (tex == null) return;
        Vector2 size = tex.GetSize(), scale = _waterSource.Scale;
        // 精灵往下补长，水涨满时也能一直铺到房间底部以下
        float top = _waterSource.Position.Y + (SurfaceY - ImageSurfaceY);
        float height = Mathf.Max(size.Y, (1200f - top) / scale.Y);
        _waterMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/flood_water.gdshader") };
        _waterMat.SetShaderParameter("tex_size", size);
        _waterMat.SetShaderParameter("world_left", _waterSource.Position.X);
        _waterMat.SetShaderParameter("sprite_scale", scale);
        // 水体从房间里 y≈540 开始补、y≈630 补满（和水图本身的水体接上）
        _waterMat.SetShaderParameter("fill_from", (SurfaceY + 120f - top) / scale.Y);
        _waterMat.SetShaderParameter("fill_ramp", 90f / scale.Y);
        _water = new Sprite2D
        {
            Name = "FloodWater", Texture = tex, Centered = false, Scale = scale, ZIndex = 3,
            RegionEnabled = true, RegionRect = new Rect2(0, 0, size.X, height), Material = _waterMat, Visible = false,
        };
        AddChild(_water);
    }

    /// <summary>记下泥人（房间里的敌人都 Ready 之后）。</summary>
    private void CollectVictims()
    {
        _victims.Clear();
        var nodes = new List<Node2D>();
        if (!VictimsRoot.IsEmpty && GetNodeOrNull(VictimsRoot) is { } root)
            foreach (Node child in root.GetChildren())
                if (child is Node2D n) nodes.Add(n);
        foreach (NodePath path in Victims)
            if (GetNodeOrNull<Node2D>(path) is { } n && !nodes.Contains(n)) nodes.Add(n);
        foreach (Node2D node in nodes)
        {
            Vector2 size = new(48f, 116f);
            if (node.GetNodeOrNull<CollisionShape2D>("CollisionShape2D")?.Shape is RectangleShape2D rect) size = rect.Size;
            _victims.Add(new Victim { Node = node, Feet = ToLocal(node.GlobalPosition), Size = size, BaseScale = node.Scale });
        }
        VictimsStanding = _victims.Count;
    }

    /// <summary>退水后的房间：泥人不在了，原地留几堆土。</summary>
    private void SettleVictims()
    {
        CollectVictims();
        foreach (Victim v in _victims)
        {
            SpawnCrumbs(v, 0f);
            v.Crumbled = true;
            v.Node.QueueFree();
        }
        for (int i = 0; i < _crumbs.Count; i++)
        {
            Crumb c = _crumbs[i];
            c.Pos = new Vector2(c.TargetX, c.Rest);
            c.Settled = true;
            _crumbs[i] = c;
        }
        _victims.Clear();
        VictimsStanding = 0;
        QueueRedrawAll();
    }

    // ---------- 舞台效果入口 ----------

    public void Play(string[] args) => Play(args, null);

    /// <summary>开闸、退水都是整屏演出：播的时候收起对话框（退水前那句“……安静了。”不挡画面）。</summary>
    public bool HidesDialog(string[] args) => true;

    public void Play(string[] args, Action done)
    {
        string action = args != null && args.Length > 0 ? args[0] : "";
        // 上一段还没播完（比如自动推进时不等）：先直接跳到它的结尾
        if (Playing) FinishNow();
        switch (action)
        {
            case OpenAction:
            case "open":
                StartOpen(done, false);
                return;
            case SlashAction:
            case "slash":
                StartOpen(done, true);
                return;
            case RecedeAction:
            case "recede":
                StartRecede(done);
                return;
            default:
                NarrativeLog.Warn($"[剧情] 舞台效果「{EffectId}」不认识动作「{action}」（可用：{SlashAction}、{OpenAction}、{RecedeAction}）。");
                done?.Invoke();
                return;
        }
    }

    /// <summary>劈开的：主角原地站着（不化水、不钻缝、不被冲出来），只演闸门抬起和放水。</summary>
    private bool _slash;

    private void StartOpen(Action done, bool slash)
    {
        if (_phase is Phase.Flooded or Phase.Done)
        {
            done?.Invoke();
            return;
        }
        _done = done;
        _slash = slash;
        _phase = Phase.Opening;
        _t = 0f;
        RefreshStrikeBox();
        BindPlayer();
        BeginCamera();
        if (slash)
        {
            _startedAsWater = _player != null && _player.Forms != null && _player.Forms.Form == FormController.Water;
            _sw1 = _melt0 = _melt1 = _slide1 = _under1 = 0f;
            _jolt0 = 0.05f;
            _jolt1 = _jolt0 + 0.35f;
            _gate0 = _jolt1;
            _gate1 = _gate0 + 1f;
            _jet0 = _gate0 + 0.5f;
            _eject0 = _eject1 = _reform1 = -1f;   // 没有被冲出来这一段
            _playerMoved = true;
            _rise0 = _jet0 + 1f;
            _rise1 = _rise0 + RiseSeconds;
            _jetStop = _rise1 - 0.3f;
            _openEnd = _rise1 + 0.4f;
            return;
        }

        _startedAsWater = _player != null && _player.Forms != null && _player.Forms.Form == FormController.Water;
        float sw = _startedAsWater ? 0f : 0.5f;
        _sw1 = sw;
        _melt0 = sw + (_startedAsWater ? 0.1f : 0.15f);
        _melt1 = _melt0 + 0.4f;
        _slideFromX = _player != null ? _feet.X : GateRight + 70f;
        float slide = Mathf.Clamp(Mathf.Abs(_slideFromX - (GateRight + 12f)) / 220f, 0.3f, 1.2f);
        _slide1 = _melt1 + slide;
        _under1 = _slide1 + 0.35f;
        _jolt0 = _under1 + 0.1f;
        _jolt1 = _jolt0 + 0.35f;
        _gate0 = _jolt1;
        _gate1 = _gate0 + 1f;
        _jet0 = _gate0 + 0.5f;
        _eject0 = _gate0 + 0.65f;
        _eject1 = _eject0 + 0.35f;
        _reform1 = _eject1 + 0.45f;
        _rise0 = _jet0 + 1f;
        _rise1 = _rise0 + RiseSeconds;
        _jetStop = _rise1 - 0.3f;
        _openEnd = _rise1 + 0.4f;
        if (_player == null) { _sw1 = _melt0 = _melt1 = _slide1 = _under1 = 0f; }
    }

    private void StartRecede(Action done)
    {
        if (_phase == Phase.Done)
        {
            done?.Invoke();
            return;
        }
        if (_phase != Phase.Flooded) SnapFlooded();
        _done = done;
        _phase = Phase.Receding;
        _t = 0f;
        _fall0 = 0.3f;
        _fall1 = _fall0 + FallSeconds;
        _door0 = _fall1 - 0.3f;
        _door1 = _door0 + 1f;
        _cam0 = _fall1 - 0.2f;
        _cam1 = _cam0 + 1.2f;
        _back0 = _cam1;
        _back1 = _back0 + (_startedAsWater || _player == null ? 0f : 0.5f);
        _recedeEnd = Mathf.Max(_back1, _door1) + 0.1f;
        if (_tablet != null) _tablet.Modulate = new Color(1, 1, 1, 0);
        if (_cam == null) BeginCamera();
        _camFrom = _cam != null ? _cam.GlobalPosition : Vector2.Zero;
        _zoomFrom = _cam != null ? _cam.Zoom.X : 1f;
    }

    /// <summary>直接跳到正在播的这段的结尾（自动推进、或者下一段提前来了）。</summary>
    public void FinishNow()
    {
        if (_phase == Phase.Opening) FinishOpen();
        else if (_phase == Phase.Receding) FinishRecede();
    }

    private void SnapFlooded()
    {
        BindPlayer();
        foreach (Victim v in _victims)
        {
            if (!v.Crumbled) Crumble(v);
            if (IsInstanceValid(v.Node)) v.Node.QueueFree();
        }
        _victims.Clear();
        VictimsStanding = 0;
        _t = Mathf.Max(_t, _openEnd);
        Level = SurfaceY;
        GateOpen01 = 1f;
        _phase = Phase.Flooded;
        bool moved = _playerMoved;
        _playerMoved = true;
        if (_player != null && !_slash && !moved) PlacePlayer();
    }

    private void FinishOpen()
    {
        SnapFlooded();
        _drops.Clear();
        UpdateWater();
        UpdateDoubles();
        Complete();
    }

    private void FinishRecede()
    {
        Level = LowY;
        DoorOpen01 = 1f;
        GateOpen01 = 1f;
        _phase = Phase.Done;
        _drops.Clear();
        if (_tablet != null) _tablet.Modulate = Colors.White;
        UpdateWater();
        RestorePlayerAndCamera();
        Complete();
    }

    private void Complete()
    {
        QueueRedrawAll();
        Action done = _done;
        _done = null;
        done?.Invoke();
    }

    // ---------- 每帧 ----------

    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint())
        {
            _gateLayer?.QueueRedraw();
            return;
        }
        float dt = (float)delta * Mathf.Max(0.05f, TimeScale);
        _clock += dt;
        if (_phase == Phase.Opening) StepOpen(dt);
        else if (_phase == Phase.Receding) StepRecede(dt);
        StepCrumbs(dt);
        StepDrops(dt);
        UpdateWater();
        QueueRedrawAll();
    }

    private void StepOpen(float dt)
    {
        _t += dt;
        GateOpen01 = Ease(Prog(_t, _gate0, _gate1));
        Level = _t < _rise0 ? LowY : Mathf.Lerp(LowY, SurfaceY, Out(Prog(_t, _rise0, _rise1)));
        StepVictims();
        SpawnJetDrops(dt);
        if (_t >= _eject1 && !_playerMoved)
        {
            _playerMoved = true;
            PlacePlayer();
            for (int i = 0; i < 14; i++)
                _drops.Add(new Drop { Pos = new Vector2(PlayerSpotX + Rand(-15f, 15f), _feet.Y - 6f), Vel = new Vector2(Rand(-90f, 90f), -Rand(80f, 250f)), Life = Rand(0.35f, 0.6f), Radius = Rand(1.4f, 3f) });
        }
        UpdateDoubles();
        UpdateCamera();
        if (_t >= _openEnd)
        {
            SnapFlooded();
            Complete();
        }
    }

    private void StepRecede(float dt)
    {
        _t += dt;
        Level = Mathf.Lerp(SurfaceY, LowY, Ease(Prog(_t, _fall0, _fall1)));
        DoorOpen01 = Ease(Prog(_t, _door0, _door1));
        if (_tablet != null)
        {
            // 水面退过泥板以后慢慢显出来
            float reveal = Mathf.Clamp((Level - (_tablet.Position.Y - 30f)) / 60f, 0f, 1f);
            _tablet.Modulate = new Color(1, 1, 1, Smooth(reveal));
        }
        UpdateDoubles();
        UpdateCamera();
        if (_t >= _recedeEnd) FinishRecede();
    }

    private void StepVictims()
    {
        float impactX = JetPoint(TauForY(FloorY)).X;
        int standing = 0;
        foreach (Victim v in _victims)
        {
            if (v.Crumbled) continue;
            standing++;
            if (v.WetAt < 0f && _t > _rise0 && Level < v.Feet.Y - v.Size.Y * 0.55f) v.WetAt = _t;
            if (v.WetAt >= 0f && v.SagAt < 0f && _t - v.WetAt > Mathf.Abs(v.Feet.X - impactX) / 2200f) v.SagAt = _t;
            if (v.SagAt < 0f || !IsInstanceValid(v.Node)) continue;
            // 泡软：颜色变成泥色、身子往下塌
            float k = Smooth(Prog(_t, v.SagAt, v.SagAt + 0.5f));
            v.Node.Modulate = Colors.White.Lerp(new Color(0.62f, 0.5f, 0.4f), k);
            v.Node.Scale = v.BaseScale * new Vector2(1f + 0.08f * k, 1f - 0.12f * k);
            if (k >= 1f) Crumble(v);
        }
        VictimsStanding = standing;
    }

    private void Crumble(Victim v)
    {
        if (v.Crumbled) return;
        v.Crumbled = true;
        SpawnCrumbs(v, _clock);
        _clouds.Add(new Cloud { Pos = v.Feet - new Vector2(0, v.Size.Y * 0.5f), Radius = v.Size.Y * 0.6f, Born = _clock });
        if (IsInstanceValid(v.Node))
        {
            v.Node.Visible = false;
            v.Node.ProcessMode = ProcessModeEnum.Disabled;
        }
        VictimsStanding = Math.Max(0, VictimsStanding - 1);
    }

    /// <summary>把泥人的身体切成土块：最后堆成中间高、两边低的小土堆。</summary>
    private void SpawnCrumbs(Victim v, float born)
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(Mathf.Abs(v.Feet.X) * 7f + 11f) };
        float w = v.Size.X * 1.25f, h = v.Size.Y * 1.1f, step = 6f;
        for (float y = 0f; y < h; y += step)
        {
            float up = y / h;                              // 0 脚底 → 1 头顶
            float half = w * 0.5f * (up > 0.82f ? 0.5f : up > 0.7f ? 0.8f : 1f);
            for (float x = -half; x < half; x += step)
            {
                if (rng.Randf() < 0.18f) continue;
                float tx = v.Feet.X + x * 0.55f + rng.RandfRange(-5f, 5f);
                float u = Mathf.Clamp((tx - v.Feet.X) / (w * 0.55f), -1f, 1f);
                _crumbs.Add(new Crumb
                {
                    Pos = new Vector2(v.Feet.X + x * 1.08f, v.Feet.Y - y * 0.88f),
                    TargetX = tx,
                    Vy = rng.RandfRange(18f, 40f),
                    Delay = up * 0.12f + rng.RandfRange(0f, 0.18f),
                    Rest = v.Feet.Y - 3f - rng.Randf() * 22f * (1f - u * u),
                    Size = rng.RandfRange(4f, 8.5f),
                    Color = MudColors[rng.RandiRange(0, MudColors.Length - 1)].Lightened(rng.RandfRange(-0.08f, 0.08f)),
                    Born = born,
                });
            }
        }
    }

    private void StepCrumbs(float dt)
    {
        for (int i = 0; i < _crumbs.Count; i++)
        {
            Crumb c = _crumbs[i];
            if (c.Settled || _clock - c.Born < c.Delay) continue;
            c.Vy = Mathf.Min(c.Vy + 140f * dt, 90f);   // 水里沉得慢
            c.Pos = new Vector2(c.Pos.X + (c.TargetX - c.Pos.X) * Mathf.Min(1f, 2.2f * dt), c.Pos.Y + c.Vy * dt);
            if (c.Pos.Y >= c.Rest) { c.Pos = new Vector2(c.Pos.X, c.Rest); c.Settled = true; }
            _crumbs[i] = c;
        }
    }

    // ---------- 水流和水花 ----------

    private float FlatTime => Mathf.Max(0f, (GateLeft - LipX) / FlowSpeed);

    private Vector2 JetPoint(float tau)
    {
        if (tau <= FlatTime) return new Vector2(GateLeft - FlowSpeed * tau, FlowY);
        float u = tau - FlatTime;
        return new Vector2(LipX + FallSpeedX * u, FlowY + 0.5f * FallGravity * u * u);
    }

    private float TauForY(float y) => y <= FlowY ? FlatTime : FlatTime + Mathf.Sqrt(2f * (y - FlowY) / FallGravity);

    private bool JetVisible(out float tail, out float head, out float impact)
    {
        impact = TauForY(Mathf.Min(FloorY, Level));
        head = Mathf.Min(Mathf.Max(0f, _t - _jet0), impact);
        tail = Mathf.Max(0f, _t - _jetStop);
        return _phase == Phase.Opening && _t > _jet0 && tail < impact;
    }

    private float WaveAt(float x)
    {
        float rising = _phase == Phase.Opening && _t > _rise0 ? 1f - Prog(_t, _rise1 - 0.6f, _rise1 + 0.8f) : 0f;
        float amp = WaveAmplitude + RiseWaveExtra * rising;
        return amp * (0.62f * Mathf.Sin(x * 0.0105f + _clock * 1.55f) + 0.38f * Mathf.Sin(x * 0.027f - _clock * 2.15f + 1.7f));
    }

    private void SpawnJetDrops(float dt)
    {
        if (JetVisible(out _, out float head, out float impact) && head >= impact - 0.02f)
        {
            Vector2 p = JetPoint(impact);
            float y = Mathf.Min(FloorY, Level + WaveAt(p.X));
            int n = Mathf.CeilToInt(dt * 90f);
            for (int i = 0; i < n; i++)
                _drops.Add(new Drop { Pos = new Vector2(p.X + Rand(-20f, 20f), y - 2f), Vel = new Vector2(Rand(-145f, 115f), -Rand(140f, 500f)), Life = Rand(0.45f, 0.95f), Radius = Rand(1.6f, 4.2f) });
        }
        if (_t > _jet0 && _t < _jetStop)
        {
            int n = Mathf.CeilToInt(dt * 18f);
            for (int i = 0; i < n; i++)
                _drops.Add(new Drop { Pos = new Vector2(GateLeft - 4f, FlowY - 6f + Rand(0f, 10f)), Vel = new Vector2(-Rand(40f, 160f), -Rand(60f, 220f)), Life = Rand(0.35f, 0.65f), Radius = Rand(1.2f, 3f) });
        }
    }

    private void StepDrops(float dt)
    {
        float limit = Mathf.Min(FloorY + 6f, Level + 12f) + 40f;
        for (int i = _drops.Count - 1; i >= 0; i--)
        {
            Drop d = _drops[i];
            d.Age += dt;
            d.Vel += new Vector2(0, 1500f * dt);
            d.Pos += d.Vel * dt;
            if (d.Age >= d.Life || d.Pos.Y > limit) { _drops.RemoveAt(i); continue; }
            _drops[i] = d;
        }
    }

    private void UpdateWater()
    {
        if (_water == null || _waterSource == null) return;
        _water.Visible = Level < 1040f;
        _water.Position = new Vector2(_waterSource.Position.X, _waterSource.Position.Y + (Level - ImageSurfaceY));
        _waterMat.SetShaderParameter("wave_time", _clock);
        float rising = _phase == Phase.Opening && _t > _rise0 ? 1f - Prog(_t, _rise1 - 0.6f, _rise1 + 0.8f) : 0f;
        _waterMat.SetShaderParameter("wave_amp", WaveAmplitude + RiseWaveExtra * rising);
    }

    // ---------- 主角替身 ----------

    private void BindPlayer()
    {
        if (_player != null && IsInstanceValid(_player)) return;
        _player = GetTree().GetFirstNodeInGroup("player") as PlayerCharacter;
        _playerSprite = _player?.Animator?.Sprite;
        if (_player == null || _playerSprite == null) { _player = null; return; }
        _feet = ToLocal(_playerSprite.GlobalPosition);
        Vector2 gs = _playerSprite.GlobalScale;
        _baseScale = new Vector2(Mathf.Abs(gs.X), Mathf.Abs(gs.Y));
        _playerMoved = false;
        _startFlip = _playerSprite.FlipH;
        if (_slash) return;   // 劈开：真主角一直露着，不需要替身

        Texture2D mudTex = _playerSprite.SpriteFrames?.GetFrameTexture(_playerSprite.Animation, _playerSprite.Frame);
        Texture2D waterTex = SpriteStrip.Find(PlayerArtDirectory, "spr_player_water_block", "主角美术图", out int cols, out int rows);
        Texture2D waterFrame = waterTex;
        if (waterTex != null && cols > 0 && rows > 0)
        {
            Vector2 s = waterTex.GetSize();
            waterFrame = new AtlasTexture { Atlas = waterTex, Region = new Rect2(0, 0, s.X / cols, s.Y / rows) };
        }
        Shader wipe = GD.Load<Shader>("res://assets/shaders/form_wipe.gdshader");
        _mudMat = new ShaderMaterial { Shader = wipe };
        _waterMatDouble = new ShaderMaterial { Shader = wipe };
        _mudDouble?.QueueFree();
        _waterDouble?.QueueFree();
        _mudDouble = MakeDouble("MudDouble", mudTex, _mudMat);
        _waterDouble = MakeDouble("WaterDouble", waterFrame ?? mudTex, _waterMatDouble);
        _playerSprite.Visible = false;
    }

    private Sprite2D MakeDouble(string name, Texture2D tex, ShaderMaterial mat)
    {
        // 帧底边中点放在脚底，和主角的显示方式一样
        float h = tex != null ? tex.GetSize().Y : 0f;
        var s = new Sprite2D { Name = name, Texture = tex, Centered = true, Offset = new Vector2(0, -h * 0.5f), Material = mat, ZIndex = 1, Visible = false };
        AddChild(s);
        return s;
    }

    /// <summary>真主角挪到落点、朝左（藏着，等退水结束再露出来）。</summary>
    private void PlacePlayer()
    {
        if (_player == null || !IsInstanceValid(_player)) return;
        Vector2 g = _player.GlobalPosition;
        _player.GlobalPosition = new Vector2(ToGlobal(new Vector2(PlayerSpotX, 0)).X, g.Y);
        _player.Velocity = Vector2.Zero;
        _player.Facing = -1f;
    }

    private void UpdateDoubles()
    {
        if (_mudDouble == null || _waterDouble == null) return;
        _mudDouble.Visible = false;
        _waterDouble.Visible = false;
        _waterMatDouble.SetShaderParameter("invert", false);
        _waterMatDouble.SetShaderParameter("glow", 0f);
        _waterMatDouble.SetShaderParameter("tint", 0f);
        _waterMatDouble.SetShaderParameter("reveal", 1f);
        _mudMat.SetShaderParameter("glow", 0f);
        _mudMat.SetShaderParameter("tint", 0f);
        // 切换、化水时保持原来的朝向；被冲出来以后面朝闸门（左，美术图朝右画）
        bool flip = _phase == Phase.Opening && _t < _melt1 ? _startFlip : true;
        _mudDouble.FlipH = flip;
        _waterDouble.FlipH = flip;

        if (_phase == Phase.Opening)
        {
            if (_t < _sw1)
            {
                // 切换水形态：水形态从脚往上漫上来
                float u = Ease(Prog(_t, 0f, _sw1));
                ShowDouble(_mudDouble, _feet.X, 0f, 1f);
                _mudMat.SetShaderParameter("invert", true);
                _mudMat.SetShaderParameter("reveal", u);
                ShowDouble(_waterDouble, _feet.X, 0f, 1f);
                _waterMatDouble.SetShaderParameter("reveal", u);
                _waterMatDouble.SetShaderParameter("glow", u > 0.02f && u < 0.98f ? 1f : 0f);
            }
            else if (_t < _melt0) ShowDouble(_waterDouble, _feet.X, 0f, 1f);
            else if (_t < _melt1)
            {
                float k = Ease(Prog(_t, _melt0, _melt1));
                ShowDouble(_waterDouble, _feet.X, k, 1f - Smooth(Prog(k, 0.75f, 1f)));
                _waterMatDouble.SetShaderParameter("tint", Mathf.Min(1f, k * 1.6f));
            }
            else if (_t >= _eject1)
            {
                // 落地，从水滩长回水形态
                float k = 1f - Ease(Prog(_t, _eject1, _reform1));
                ShowDouble(_waterDouble, PlayerSpotX, k, 1f - Smooth(Prog(k, 0.75f, 1f)));
                _waterMatDouble.SetShaderParameter("tint", Mathf.Min(1f, k * 1.6f));
            }
        }
        else if (_phase == Phase.Flooded) ShowDouble(_waterDouble, PlayerSpotX, 0f, 1f);
        else if (_phase == Phase.Receding)
        {
            if (_t < _back0 || _back1 <= _back0) ShowDouble(_waterDouble, PlayerSpotX, 0f, 1f);
            else if (_t < _back1)
            {
                // 切回泥形态：泥从脚往上漫上来
                float u = Ease(Prog(_t, _back0, _back1));
                ShowDouble(_waterDouble, PlayerSpotX, 0f, 1f);
                _waterMatDouble.SetShaderParameter("invert", true);
                _waterMatDouble.SetShaderParameter("reveal", u);
                ShowDouble(_mudDouble, PlayerSpotX, 0f, 1f);
                _mudMat.SetShaderParameter("invert", false);
                _mudMat.SetShaderParameter("reveal", u);
                _mudMat.SetShaderParameter("glow", u > 0.02f && u < 0.98f ? 1f : 0f);
            }
            else
            {
                // 切回来以后到交还控制之前，替身照常站着
                ShowDouble(_mudDouble, PlayerSpotX, 0f, 1f);
                _mudMat.SetShaderParameter("invert", false);
                _mudMat.SetShaderParameter("reveal", 1f);
            }
        }
    }

    private void ShowDouble(Sprite2D s, float x, float squash, float alpha)
    {
        s.Visible = alpha > 0.001f;
        s.Position = new Vector2(x, _feet.Y);
        s.Scale = _baseScale * new Vector2(1f + 0.4f * squash, 1f - 0.88f * squash);
        s.Modulate = new Color(1, 1, 1, alpha);
    }

    private void RestorePlayerAndCamera()
    {
        if (_playerSprite != null && IsInstanceValid(_playerSprite)) _playerSprite.Visible = true;
        _mudDouble?.QueueFree();
        _waterDouble?.QueueFree();
        _mudDouble = _waterDouble = null;
        _player = null;
        _playerSprite = null;
        if (_cam != null && IsInstanceValid(_cam))
        {
            if (_roomCam != null && IsInstanceValid(_roomCam))
            {
                if (_roomCam is RoomCamera room) room.SnapToTarget();
                _roomCam.MakeCurrent();
            }
            _cam.QueueFree();
        }
        _cam = null;
        _roomCam = null;
    }

    // ---------- 镜头 ----------

    private void BeginCamera()
    {
        if (_cam != null && IsInstanceValid(_cam)) return;
        _roomCam = GetViewport()?.GetCamera2D();
        if (_roomCam == null) return;
        _cam = new Camera2D
        {
            Name = "FloodCamera", ProcessMode = ProcessModeEnum.Always, PositionSmoothingEnabled = false,
            LimitLeft = _roomCam.LimitLeft, LimitTop = _roomCam.LimitTop, LimitRight = _roomCam.LimitRight, LimitBottom = _roomCam.LimitBottom,
            Zoom = _roomCam.Zoom,
        };
        AddChild(_cam);
        _camFrom = _roomCam.GetScreenCenterPosition();
        _zoomFrom = _roomCam.Zoom.X;
        _cam.GlobalPosition = _camFrom;
        _cam.MakeCurrent();
        // 拉远到正好看见整个房间
        Vector2 view = GetViewportRect().Size;
        float w = Mathf.Max(1f, _roomCam.LimitRight - _roomCam.LimitLeft), h = Mathf.Max(1f, _roomCam.LimitBottom - _roomCam.LimitTop);
        _zoomFull = Mathf.Min(_zoomFrom, Mathf.Min(view.X / w, view.Y / h));
        _camFull = new Vector2(_roomCam.LimitLeft + w * 0.5f, _roomCam.LimitTop + h * 0.5f);
    }

    private void UpdateCamera()
    {
        if (_cam == null || !IsInstanceValid(_cam)) return;
        Vector2 pos;
        float zoom;
        if (_phase == Phase.Opening)
        {
            float k = Ease(Prog(_t, _gate0 + 0.1f, _gate0 + 2f));
            pos = _camFrom.Lerp(_camFull, k);
            zoom = Mathf.Lerp(_zoomFrom, _zoomFull, k);
            // 开闸时轻震一下，水落地以后有一点极轻的余震
            float amp = 0f;
            if (_t > _gate0 && _t < _gate0 + 0.9f) amp = ShakeStrength * (1f - Prog(_t, _gate0, _gate0 + 0.9f));
            if (_t > _jet0 + 0.9f && _t < _jetStop) amp = Mathf.Max(amp, ShakeStrength * 0.2f);
            _cam.Offset = new Vector2(amp * (Mathf.Sin(_t * 61.3f) * 0.6f + Mathf.Sin(_t * 37.1f) * 0.4f), amp * (Mathf.Sin(_t * 53.7f + 1.3f) * 0.6f + Mathf.Sin(_t * 29.9f) * 0.4f));
        }
        else if (_phase == Phase.Receding)
        {
            // 退水后镜头回到主角（房间镜头的位置和缩放）
            float k = Ease(Prog(_t, _cam0, _cam1));
            Vector2 target = _player != null && IsInstanceValid(_player) ? _player.GlobalPosition : _camFrom;
            float zoomTo = _roomCam != null && IsInstanceValid(_roomCam) ? _roomCam.Zoom.X : _zoomFrom;
            target = ClampCenter(target, zoomTo);
            pos = _camFrom.Lerp(target, k);
            zoom = Mathf.Lerp(_zoomFrom, zoomTo, k);
            _cam.Offset = Vector2.Zero;
        }
        else return;
        _cam.Zoom = new Vector2(zoom, zoom);
        _cam.GlobalPosition = ClampCenter(pos, zoom);
    }

    private Vector2 ClampCenter(Vector2 center, float zoom)
    {
        if (_cam == null) return center;
        Vector2 half = GetViewportRect().Size / (2f * Mathf.Max(0.01f, zoom));
        float l = _cam.LimitLeft + half.X, r = _cam.LimitRight - half.X, t = _cam.LimitTop + half.Y, b = _cam.LimitBottom - half.Y;
        return new Vector2(l <= r ? Mathf.Clamp(center.X, l, r) : (l + r) * 0.5f, t <= b ? Mathf.Clamp(center.Y, t, b) : (t + b) * 0.5f);
    }

    // ---------- 画 ----------

    private void QueueRedrawAll()
    {
        _gateLayer?.QueueRedraw();
        _actorLayer?.QueueRedraw();
        _jetLayer?.QueueRedraw();
        _frontLayer?.QueueRedraw();
    }

    /// <summary>闸门（临时）：暗洞、缝里渗的水、钻缝的水滩、闸门板、门框；还有右上的门板。</summary>
    private void PaintGate(FloodDrawLayer c)
    {
        float k = GateOpen01, w = GateRight - GateLeft;
        float jitter = 0f;
        if (_phase == Phase.Opening)
        {
            if (_t > _jolt0 && _t < _jolt1)
            {
                float u = Prog(_t, _jolt0, _jolt1);
                jitter = -Mathf.Abs(Mathf.Sin(u * Mathf.Pi * 2f)) * 3f * (1f - u * 0.4f);
            }
            if (_t > _gate0 && _t < _gate0 + 0.25f) jitter += Mathf.Sin(_t * 90f) * 1.2f;
        }
        float slabH = GateBottom - SlitHeight - GateTop;
        float top = GateTop - GateLift * k + jitter;
        c.DrawRect(new Rect2(GateLeft, GateBottom - 76f, w, 76f), HoleColor);
        // 闸口里的水（开闸后才看得到）
        if (k > 0f && _phase == Phase.Opening)
        {
            float wl = Mathf.Clamp((_t - _gate0 - 0.3f) / 0.4f, 0f, 1f) * (_t < _jetStop ? 1f : 1f - Prog(_t, _jetStop, _jetStop + 0.6f));
            if (wl > 0f) c.DrawRect(new Rect2(GateLeft + 2f, GateBottom - 40f * wl, w - 4f, Mathf.Max(0f, 40f * wl - 12f)), new Color(0.47f, 0.7f, 0.87f, 0.8f * wl));
        }
        // 关着时缝里渗出来的一点水
        bool closed = _phase == Phase.Idle || (_phase == Phase.Opening && _t < _gate0 + 0.3f) || Engine.IsEditorHint();
        if (closed)
        {
            float a = 0.55f * (_phase == Phase.Opening ? 1f - Prog(_t, _gate0, _gate0 + 0.3f) : 1f);
            var leak = new Color(0.59f, 0.8f, 0.92f, a);
            c.DrawRect(new Rect2(GateLeft + 3f, GateBottom - SlitHeight + 3f, w - 6f, Mathf.Max(1f, SlitHeight - 4f)), leak);
            c.DrawRect(new Rect2(LipX, GateBottom - 4f, GateLeft + 3f - LipX, 3f), leak);
        }
        // 钻缝：水滩被闸门板挡住，只从缝里露出来
        if (_phase == Phase.Opening && _player != null && _t >= _slide1 && _t < _under1)
        {
            float u = Ease(Prog(_t, _slide1, _under1)), wob = Mathf.Sin(_clock * 18f) * 1.5f;
            float x = Mathf.Lerp(GateRight + 12f, (GateLeft + GateRight) * 0.5f - 5f, u);
            DrawPuddle(c, new Vector2(x, GateBottom - 4f), new Vector2(30f - 12f * u + wob, 5f - 1.5f * u), 1f - u * u);
        }
        c.DrawRect(new Rect2(GateLeft + 3f, top, w - 6f, slabH), SlabColor);
        for (int i = 1; i < 4; i++) c.DrawLine(new Vector2(GateLeft + 3f, top + i * slabH / 4f), new Vector2(GateRight - 3f, top + i * slabH / 4f), SlabLine, 2f);
        c.DrawRect(new Rect2(GateLeft - 8f, FrameTop + 8f, 9f, GateBottom - FrameTop - 8f), FrameColor);
        c.DrawRect(new Rect2(GateRight - 1f, FrameTop + 8f, 9f, GateBottom - FrameTop - 8f), FrameColor);
        c.DrawRect(new Rect2(GateLeft - 14f, FrameTop, w + 28f, 12f), FrameColor);

        // 右上的门板（临时）：水退后升起
        float door = Engine.IsEditorHint() ? 0f : DoorOpen01;
        if (door < 1f)
        {
            Rect2 r = DoorRect;
            float y = r.Position.Y - r.Size.Y * door;
            c.DrawRect(new Rect2(r.Position.X, y, r.Size.X, r.Size.Y), DoorColor);
            c.DrawRect(new Rect2(r.Position.X + 2f, y + 2f, r.Size.X - 4f, r.Size.Y - 4f), DoorFrameColor, false, 3f);
        }
        c.DrawRect(new Rect2(DoorRect.Position.X - 10f, 0f, 10f, DoorRect.End.Y), DoorFrameColor);
        c.DrawRect(new Rect2(DoorRect.Position.X - 14f, DoorRect.End.Y - 6f, DoorRect.Size.X + 20f, 8f), DoorFrameColor);
    }

    /// <summary>平台上的水滩、被冲出来的一团水、泥人散成的土块和水里泛起的浑色。</summary>
    private void PaintActors(FloodDrawLayer c)
    {
        if (_phase == Phase.Opening && _player != null)
        {
            float wob = Mathf.Sin(_clock * 18f) * 1.5f;
            if (_t >= _melt0 && _t < _melt1)
            {
                float k = Ease(Prog(_t, _melt0, _melt1));
                if (k > 0.6f) DrawPuddle(c, new Vector2(_feet.X, _feet.Y - 5f), new Vector2(34f, 7f), Smooth(Prog(k, 0.6f, 1f)));
            }
            else if (_t >= _melt1 && _t < _slide1)
            {
                float u = Ease(Prog(_t, _melt1, _slide1));
                float x = Mathf.Lerp(_slideFromX, GateRight + 12f, u);
                DrawPuddle(c, new Vector2(x, _feet.Y - 5f), new Vector2(34f + Mathf.Sin(u * Mathf.Pi) * 8f + wob, 7f - Mathf.Sin(u * Mathf.Pi) * 1.5f), 1f);
            }
            else if (_t >= _eject0 && _t < _eject1)
            {
                // 被水冲出来：一团水划个弧落回平台
                float u = Prog(_t, _eject0, _eject1);
                Vector2 from = new((GateLeft + GateRight) * 0.5f + 2f, GateBottom - 26f);
                float x = Mathf.Lerp(from.X, PlayerSpotX, u);
                float y = Mathf.Lerp(from.Y, _feet.Y - 8f, u) - Mathf.Sin(u * Mathf.Pi) * 46f;
                DrawPuddle(c, new Vector2(x, y), new Vector2(13f + 4f * u, 11f - 3f * u), 1f);
            }
            else if (_t >= _eject1 && _t < _reform1)
            {
                float k = 1f - Ease(Prog(_t, _eject1, _reform1));
                if (k > 0.6f) DrawPuddle(c, new Vector2(PlayerSpotX, _feet.Y - 5f), new Vector2(34f, 7f), Smooth(Prog(k, 0.6f, 1f)));
            }
        }
        foreach (Crumb cr in _crumbs)
            c.DrawEllipse(cr.Pos, new Vector2(cr.Size * 0.6f, cr.Size * (cr.Settled ? 0.42f : 0.55f)), cr.Color);
        foreach (Cloud cl in _clouds)
        {
            float age = _clock - cl.Born;
            if (age < 0f || age > 3f) continue;
            float a = 0.32f * Mathf.Sin(Mathf.Pi * Mathf.Min(1f, age / 3f));
            float r = cl.Radius * (0.8f + age * 0.25f);
            c.DrawTextureRect(_soft, new Rect2(cl.Pos.X - r, cl.Pos.Y + age * 14f - r, r * 2f, r * 2f), false, new Color(0.36f, 0.28f, 0.2f, a));
        }
    }

    /// <summary>水流（临时）：沿平台流、翻下去，往下慢慢散开；上面几道顺着流向走的亮条；落点的白沫。</summary>
    private void PaintJet(FloodDrawLayer c)
    {
        if (!JetVisible(out float a, out float b, out float impact) || b <= a) return;
        const int n = 40;
        var left = new Vector2[n + 1];
        var right = new Vector2[n + 1];
        var mid = new Vector2[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float tau = Mathf.Lerp(a, b, i / (float)n);
            Vector2 p = JetPoint(tau), p2 = JetPoint(Mathf.Min(b, tau + 0.01f));
            Vector2 d = (p2 - p).Normalized();
            if (d == Vector2.Zero) d = Vector2.Down;
            float fall = Mathf.Max(0f, tau - FlatTime);
            float width = tau <= FlatTime ? 18f : 20f + fall * 26f;
            float wob = Mathf.Sin(tau * 22f - _clock * 9f) * 1.6f;
            Vector2 nrm = new(-d.Y, d.X);
            left[i] = p + nrm * (width / 2f + wob);
            right[i] = p - nrm * (width / 2f - wob);
            mid[i] = p;
        }
        var poly = new Vector2[(n + 1) * 2];
        var cols = new Color[(n + 1) * 2];
        var top = new Color(0.59f, 0.78f, 0.91f, 0.78f);
        var bottom = new Color(0.43f, 0.67f, 0.84f, 0.55f);
        for (int i = 0; i <= n; i++)
        {
            poly[i] = left[i];
            poly[(n + 1) * 2 - 1 - i] = right[i];
            Color col = top.Lerp(bottom, Mathf.Clamp((mid[i].Y - FlowY) / Mathf.Max(1f, FloorY - FlowY), 0f, 1f));
            cols[i] = col;
            cols[(n + 1) * 2 - 1 - i] = col;
        }
        if (Geometry2D.TriangulatePolygon(poly).Length > 0) c.DrawPolygon(poly, cols);
        // 顺着流向往下走的亮条
        for (int k = -2; k <= 2; k++)
        {
            float f = 0.5f + k * 0.18f, dash = 26f + k * 5f, gap = 34f - k * 3f, speed = 380f + k * 30f;
            var streak = new Color(0.91f, 0.96f, 0.99f, 0.38f - Mathf.Abs(k) * 0.08f);
            float s = 0f;
            for (int i = 1; i <= n; i++)
            {
                Vector2 p0 = right[i - 1].Lerp(left[i - 1], f), p1 = right[i].Lerp(left[i], f);
                float len = p0.DistanceTo(p1);
                float phase = Mathf.PosMod(s + len * 0.5f - _clock * speed, dash + gap);
                if (phase < dash) c.DrawLine(p0, p1, streak, 2.2f - Mathf.Abs(k) * 0.35f);
                s += len;
            }
        }
        if (b >= impact - 0.02f)
        {
            Vector2 p = JetPoint(impact);
            float y = Mathf.Min(FloorY, Level + WaveAt(p.X));
            float ry = 22f + Mathf.Sin(_clock * 13f) * 2f;
            c.DrawTextureRect(_soft, new Rect2(p.X - 74f, y - ry, 148f, ry * 2f), false, new Color(0.92f, 0.96f, 0.99f, 0.55f));
        }
    }

    private void PaintFront(FloodDrawLayer c)
    {
        foreach (Drop d in _drops)
        {
            float a = 1f - d.Age / d.Life;
            c.DrawCircle(d.Pos, d.Radius, new Color(0.88f, 0.94f, 0.98f, 0.75f * a));
        }
    }

    private static void DrawPuddle(FloodDrawLayer c, Vector2 center, Vector2 radius, float alpha)
    {
        if (alpha <= 0f) return;
        c.DrawEllipse(center, radius, new Color(WaterTint, 0.9f * alpha));
        c.DrawEllipse(center + new Vector2(-radius.X * 0.25f, -radius.Y * 0.35f), new Vector2(radius.X * 0.35f, Mathf.Max(1f, radius.Y * 0.25f)), new Color(0.92f, 0.98f, 1f, 0.7f * alpha));
    }

    // ---------- 小工具 ----------

    private float Rand(float a, float b) => _rng.RandfRange(a, b);
    private static float Prog(float t, float a, float b) => b <= a ? (t >= b ? 1f : 0f) : Mathf.Clamp((t - a) / (b - a), 0f, 1f);
    private static float Ease(float t) => t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) / 2f;
    private static float Out(float t) => 1f - Mathf.Pow(1f - t, 3f);
    private static float Smooth(float t) => t * t * (3f - 2f * t);
}
