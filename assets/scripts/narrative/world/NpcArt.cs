using System;
using System.Collections.Generic;
using Godot;
using SonOfMud.Core;
using SonOfMud.Enemy;
using SonOfMud.Narrative.Runtime;

namespace SonOfMud.Narrative.World;

/// <summary>
/// NPC 的序列帧（挂在 NpcTalk 之类的 NPC 节点下面）：从 <see cref="ArtDirectory"/> 找 <c>spr_npc_&lt;ArtId&gt;_&lt;动作&gt;_&lt;列&gt;x&lt;行&gt;.png</c>，
/// 切成 idle（循环）、walk（循环）、show_liver（播一次）等动画；有图时藏起上一层的 Placeholder 色块，没有图时什么都不做。
/// 显示比例和主角、敌人一样（源图 4 像素 = 游戏 1 像素），脚踩在 NPC 节点的原点。美术图朝右画。
///
/// 同时是舞台效果 <c>[效果 &lt;ArtId&gt; 动作]</c>（剧本里用）：
/// - <c>出示泥肝</c>（show_liver）：转向主角，播一次出示动画，播完回到待机；不等它播完，台词照常往下走。
/// - <c>跟上</c>（follow）：转向主角，走到主角身边（隔 <see cref="FollowGap"/> 像素，最多走 <see cref="MaxFollow"/> 像素）再待机；走完台词才继续。
/// - <c>待机</c>（idle）：回到待机；<c>看向</c>（face）：转向主角；<c>吟唱</c>（chant）：循环播吟唱（没有吟唱图时用待机代替）。
/// - <c>死亡</c>（death）：播一次死亡动画，播完停在最后一帧、台词才继续（之后由 NpcTalk.GoneWhen 把 NPC 藏起来）。
/// 这个 NPC 正跟着主角走的时候（<see cref="Companion.Claims"/>），舞台效果归跟随的那个，房间里这个不登记。
/// 「跟上」走路时不受暂停影响（对话时游戏是暂停的，不然走不动、台词卡住）。
/// </summary>
/// 编辑器里也会运行（[Tool]）：打开场景就能看到待机动画、占位色块藏起来；编辑器里不登记舞台效果、不走路，加的动画节点不存进场景。
[Tool]
[GlobalClass]
public partial class NpcArt : Node2D, IStageEffect, IBlockingStageEffect
{
	public const string ArtDirectory = "res://assets/art/npc";
	public const string Idle = "idle";
	public const string Walk = "walk";
	public const string ShowLiver = "show_liver";
	public const string Chant = "chant";
	public const string Death = "death";
	public const float BaseFps = 12f;

	/// <summary>动画名 → 是否循环。</summary>
	private static readonly (string name, bool loop)[] Actions = { (Idle, true), (Walk, true), (ShowLiver, false), (Chant, true), (Death, false) };

	/// <summary>同一个 NPC 的帧只切一次（进出房间不重复切图）。</summary>
	private static readonly Dictionary<string, SpriteFrames> FramesCache = new();
	private static readonly Dictionary<string, Dictionary<string, float>> GroundCache = new();

	/// <summary>图名里的 NPC 名，也是舞台效果的名字（<c>[效果 igi 出示泥肝]</c>）。</summary>
	[Export] public string ArtId { get; set; } = "";
	/// <summary>
	/// 借别的图时填图名前缀（不带动作），比如守坑人老人借祈祷泥人的图填 <c>res://assets/art/enemy/spr_enemy_prayer</c>，
	/// 就找 spr_enemy_prayer_idle_*、spr_enemy_prayer_death_* 等。留空时用 <c>res://assets/art/npc/spr_npc_&lt;ArtId&gt;</c>。
	/// </summary>
	[Export] public string ArtPrefix { get; set; } = "";
	/// <summary>一开始朝左（美术图朝右画，朝左时水平翻转）。</summary>
	[Export] public bool FaceLeft { get; set; }
	/// <summary>走路速度（像素 / 秒）。</summary>
	[Export] public float WalkSpeed { get; set; } = 90f;
	/// <summary>「跟上」时停在离主角多远的地方。</summary>
	[Export] public float FollowGap { get; set; } = 48f;
	/// <summary>「跟上」最多走多远（房间里不跨台阶）。</summary>
	[Export] public float MaxFollow { get; set; } = 200f;
	/// <summary>自己登记成舞台效果（跟随的伊吉身上那一个关掉，由 <see cref="Companion"/> 登记）。</summary>
	[Export] public bool AutoRegister { get; set; } = true;

	public string Id => ArtId;
	public AnimatedSprite2D Sprite { get; private set; }
	public bool Walking => _walkTarget.HasValue;
	public string Current => Sprite?.Animation.ToString() ?? "";
	public bool FacingLeft => Sprite?.FlipH ?? FaceLeft;

	private float? _walkTarget;
	private Action _walkDone;
	/// <summary>开始走之前的 ProcessMode（走路期间改成 Always，走完还原）。</summary>
	private ProcessModeEnum? _modeBeforeWalk;
	private Dictionary<string, float> _ground;

	public override void _EnterTree()
	{
		if (Engine.IsEditorHint() || !AutoRegister || string.IsNullOrEmpty(ArtId)) return;
		// 进场景时直接看进度（不等父节点 _Ready）：正被跟随的伊吉占着就不登记
		UpdateRegistration();
		if (Events.Instance != null) Events.Instance.VariableChanged += OnVariableChanged;
	}

	public override void _ExitTree()
	{
		if (Engine.IsEditorHint()) return;
		FinishWalk();
		FinishDeath();
		if (!AutoRegister || string.IsNullOrEmpty(ArtId)) return;
		if (Events.Instance != null) Events.Instance.VariableChanged -= OnVariableChanged;
		VNRegistry.Unregister((IStageEffect)this);
	}

	private void OnVariableChanged(StringName key, Variant value) => UpdateRegistration();

	/// <summary>跟随的伊吉占着这个名字 → 注销自己；否则登记自己。</summary>
	private void UpdateRegistration()
	{
		if (Companion.Claims(ArtId)) VNRegistry.Unregister((IStageEffect)this);
		else VNRegistry.Register((IStageEffect)this);
	}

	public override void _Ready()
	{
		SpriteFrames frames = string.IsNullOrEmpty(ArtPrefix) ? FramesFor(ArtId, out _ground) : FramesForPrefix(ArtPrefix, out _ground);
		if (frames == null || !frames.HasAnimation(Idle)) return;
		if (GetParent()?.GetNodeOrNull<CanvasItem>("Placeholder") is { } placeholder) placeholder.Visible = false;
		// 编辑器里重新加载脚本时 _Ready 会再跑一次：先去掉上一次加的动画节点
		GetNodeOrNull("Sprite")?.Free();
		Sprite = new AnimatedSprite2D { Name = "Sprite", SpriteFrames = frames, FlipH = FaceLeft };
		Sprite.AnimationFinished += OnAnimationFinished;
		AddChild(Sprite);
		PlayAnim(Idle);
	}

	/// <summary>切好 spr_npc_&lt;id&gt;_* 的动画；一张都没有返回 null。ground：每段动画最低不透明像素的行（脚底）。</summary>
	public static SpriteFrames FramesFor(string id, out Dictionary<string, float> ground)
	{
		ground = null;
		return string.IsNullOrEmpty(id) ? null : FramesForPrefix($"{ArtDirectory}/spr_npc_{id}", out ground);
	}

	/// <summary>按图名前缀（目录 + 不带动作的图名）切动画，比如 res://assets/art/enemy/spr_enemy_prayer。</summary>
	public static SpriteFrames FramesForPrefix(string prefix, out Dictionary<string, float> ground)
	{
		ground = null;
		if (string.IsNullOrEmpty(prefix)) return null;
		string dir = prefix.GetBaseDir(), stem = prefix.GetFile();
		string id = prefix;
		if (FramesCache.TryGetValue(id, out SpriteFrames cached))
		{
			ground = GroundCache[id];
			return cached;
		}
		var frames = new SpriteFrames();
		frames.RemoveAnimation("default");
		ground = new Dictionary<string, float>();
		foreach (var (name, loop) in Actions)
		{
			Texture2D art = SpriteStrip.Find(dir, $"{stem}_{name}", "NPC 美术图", out int cols, out int rows);
			if (art == null || cols <= 0 || rows <= 0) continue;
			if (!SpriteStrip.AddEvenGrid(frames, name, art, cols, rows, loop, BaseFps)) continue;
			ground[name] = EnemyAnimator.ContentBottom(frames, name);
		}
		if (frames.GetAnimationNames().Length == 0) return null;
		FramesCache[id] = frames;
		GroundCache[id] = ground;
		return frames;
	}

	/// <summary>播一段动画（没有这段图时播待机）。</summary>
	public void PlayAnim(string name)
	{
		if (Sprite == null || !Sprite.SpriteFrames.HasAnimation(name)) name = Idle;
		if (Sprite == null || !Sprite.SpriteFrames.HasAnimation(name)) return;
		EnemyAnimator.Layout(Sprite, SpriteStrip.FrameHeight(Sprite.SpriteFrames, name), 1f, _ground != null && _ground.TryGetValue(name, out float g) ? g : 0f);
		Sprite.Play(name);
	}

	private void OnAnimationFinished()
	{
		if (Current == ShowLiver) PlayAnim(Walking ? Walk : Idle);
		else if (Current == Death) FinishDeath();
	}

	private Action _deathDone;
	private ProcessModeEnum? _modeBeforeDeath;

	/// <summary>播死亡动画（对话时游戏是暂停的，播的时候改成 Always），播完停在最后一帧，再接着剧本。没有死亡图时直接继续。</summary>
	private bool StartDeath(Action done)
	{
		if (Sprite == null || !Sprite.SpriteFrames.HasAnimation(Death)) return false;
		FacePlayer();
		_deathDone = done;
		_modeBeforeDeath = ProcessMode;
		ProcessMode = ProcessModeEnum.Always;
		PlayAnim(Death);
		return true;
	}

	private void FinishDeath()
	{
		if (_modeBeforeDeath is ProcessModeEnum mode)
		{
			_modeBeforeDeath = null;
			ProcessMode = mode;
		}
		Action done = _deathDone;
		_deathDone = null;
		done?.Invoke();
	}

	private Node2D Player => GetTree()?.GetFirstNodeInGroup("player") as Node2D;
	/// <summary>被移动的是 NPC 节点本身（互动区域跟着走）。</summary>
	private Node2D Body => GetParent() as Node2D ?? this;

	/// <summary>朝左 / 朝右（美术图朝右画）。</summary>
	public void Face(bool left)
	{
		if (Sprite != null) Sprite.FlipH = left;
	}

	/// <summary>动画播放速度（跟随时走得快就播得快）。</summary>
	public void SetSpeedScale(float scale)
	{
		if (Sprite != null) Sprite.SpeedScale = scale;
	}

	/// <summary>转向主角（主角不在场时不动）。</summary>
	public void FacePlayer()
	{
		if (Sprite == null || Player is not { } player) return;
		float dx = player.GlobalPosition.X - Body.GlobalPosition.X;
		if (Mathf.Abs(dx) > 1f) Sprite.FlipH = dx < 0f;
	}

	public void Play(string[] args) => Play(args, null);

	public void Play(string[] args, Action done)
	{
		string action = args != null && args.Length > 0 ? args[0] : "";
		switch (action)
		{
			case "出示泥肝":
			case ShowLiver:
				FacePlayer();
				PlayAnim(ShowLiver);
				break;
			case "跟上":
			case "follow":
				if (StartFollow(done)) return;
				break;
			case "看向":
			case "face":
				FacePlayer();
				break;
			case "待机":
			case Idle:
				PlayAnim(Idle);
				break;
			case "吟唱":
			case Chant:
				FacePlayer();
				PlayAnim(Chant);
				break;
			case "死亡":
			case Death:
				if (StartDeath(done)) return;
				break;
			default:
				NarrativeLog.Warn($"[剧情] 舞台效果「{ArtId}」不认识动作「{action}」（可用：出示泥肝、跟上、看向、待机、吟唱、死亡）。");
				break;
		}
		done?.Invoke();
	}

	/// <summary>开始往主角那边走；已经够近（或没有图 / 没有主角）返回 false。</summary>
	private bool StartFollow(Action done)
	{
		FacePlayer();
		if (Sprite == null || Player is not { } player) return false;
		float from = Body.GlobalPosition.X, dx = player.GlobalPosition.X - from;
		float distance = Mathf.Min(Mathf.Abs(dx) - FollowGap, MaxFollow);
		if (distance <= 1f) return false;
		FinishWalk();
		_walkTarget = from + Mathf.Sign(dx) * distance;
		_walkDone = done;
		// 对话时游戏是暂停的：不改成 Always 的话走不动，台词一直等着（实测：从伊吉右边 65 像素处交谈会卡在「为祂的孩子们。」）
		_modeBeforeWalk = ProcessMode;
		ProcessMode = ProcessModeEnum.Always;
		PlayAnim(Walk);
		return true;
	}

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint()) return;
		if (_walkTarget is not float target) return;
		Vector2 pos = Body.GlobalPosition;
		float step = WalkSpeed * (float)delta;
		if (Mathf.Abs(target - pos.X) <= step)
		{
			Body.GlobalPosition = new Vector2(target, pos.Y);
			FinishWalk();
			FacePlayer();
			PlayAnim(Idle);
			return;
		}
		Body.GlobalPosition = new Vector2(pos.X + Mathf.Sign(target - pos.X) * step, pos.Y);
	}

	private void FinishWalk()
	{
		_walkTarget = null;
		if (_modeBeforeWalk is ProcessModeEnum mode)
		{
			_modeBeforeWalk = null;
			ProcessMode = mode;
		}
		Action done = _walkDone;
		_walkDone = null;
		done?.Invoke();
	}
}
