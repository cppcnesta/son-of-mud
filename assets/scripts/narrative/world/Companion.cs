using System.Collections.Generic;
using System.Linq;
using Godot;
using SonOfMud.Combat;
using SonOfMud.Core;
using SonOfMud.Narrative.Runtime;

namespace SonOfMud.Narrative.World;

/// <summary>
/// 跟着主角走的同伴（伊吉）。常驻节点，放在 main_game.tscn 里（和主角同级，不属于任何房间，换房不被卸掉）；
/// 没有碰撞、没有受击框：敌人打不到，也挡不住任何东西。画在主角后面。外观是子节点 Art（<see cref="NpcArt"/>，不自己登记舞台效果）。
///
/// 跟随期：<see cref="StartFlag"/> 成立、<see cref="EndFlag"/> 还没成立，并且主角在 <see cref="Region"/> 区域的房间里。
/// - 主角站在地上时记脚印（脚底位置）。脚印按“连着的地面”分段：中间跳过、高度差超过几像素就是新的一段。
///   伊吉只在和主角同一段的脚印范围里走（都是主角站过的地面，不会走进墙里），停在主角身后约 <see cref="FollowGap"/> 像素。
/// - 主角去了别的段（跳上高台、爬墙、掉下深坑）或离得太远：伊吉走到断点淡出，等主角在新地面站稳再在身后淡入。
/// - 换房、过门、读档、复活：清空脚印，等主角站稳后在身后淡入。
/// - 剧情开始时伊吉不在身边：当场放到主角身后（主角在空中时先不出现），转向主角。
/// - 放在哪里（<see cref="TryPlace"/>）：先用主角脚下这一段的脚印；没有就试身后 50 / 35 / 20 像素（脚下有地、身体不碰墙、在房间里、
///   和主角之间的地面连着）；都不行就和主角重合。不强行偏移。
/// - 跟随期间舞台效果 <c>[效果 igi …]</c> 归它（房间里那个伊吉藏起、不登记，见 <see cref="Claims"/>）；
///   StartFlag 写下的那一刻（剧本 [设置 talked.igi 是]）同步接替房间里的伊吉：位置、朝向照抄，下一句的效果就由它演。
/// - EndFlag 成立（裂痕读完）：这段剧情播完后淡出，房间里的伊吉回到原位。
///
/// 决战助阵：主角在 <see cref="BossRoom"/> 里、Boss 开战（Events.BossEncounterStarted）时，伊吉在 <see cref="BossStand"/>
/// （房间坐标，脚的位置，攻击范围外）淡入，每隔 <see cref="HealInterval"/> 秒吟唱 <see cref="ChantTime"/> 秒，唱完给主角回 <see cref="HealAmount"/> 点血；
/// Boss 倒下、主角死亡、离开房间时淡出。
/// </summary>
[GlobalClass]
public partial class Companion : Node2D, IStageEffect, IBlockingStageEffect
{
	public enum Mode { Off, Following, Healing }

	/// <summary>NPC 名（舞台效果的名字、图名里的名字）。</summary>
	[Export] public string NpcId { get; set; } = "igi";
	[Export] public StringName StartFlag { get; set; } = "talked.igi";
	[Export] public StringName EndFlag { get; set; } = "districts_done";
	/// <summary>只在这个区域的房间里跟（房间编号“_”前面的部分）。</summary>
	[Export] public string Region { get; set; } = "S3";
	[Export] public float FollowGap { get; set; } = 50f;
	/// <summary>走路动画对应的速度；走得更快时动画按比例加速。</summary>
	[Export] public float WalkSpeed { get; set; } = 90f;
	/// <summary>追赶时的最快速度（比主角跑得稍快）。</summary>
	[Export] public float MaxSpeed { get; set; } = 400f;
	/// <summary>离主角超过这么远就淡出、到主角身边淡入。</summary>
	[Export] public float TooFar { get; set; } = 640f;
	[Export] public float FadeTime { get; set; } = 0.25f;
	/// <summary>主角在新地面上站稳多久后再淡入。</summary>
	[Export] public float SettleTime { get; set; } = 0.15f;

	[ExportGroup("决战助阵")]
	[Export] public string BossRoom { get; set; } = "S4_11";
	/// <summary>只对这些 Boss 助阵；为空时 BossRoom 里的任何 Boss 都算。</summary>
	[Export] public Godot.Collections.Array<StringName> BossIds { get; set; } = new();
	/// <summary>站位（房间坐标，脚的位置）。在攻击范围外；最终 Boss 做好后按竞技场调整。</summary>
	[Export] public Vector2 BossStand { get; set; } = new(120f, 1279f);
	[Export] public float HealInterval { get; set; } = 12f;
	[Export] public float ChantTime { get; set; } = 2f;
	[Export] public int HealAmount { get; set; } = 10;

	public const float SegmentStep = 6f, SegmentGap = 24f, PointSpacing = 8f;
	/// <summary>脚印离主角至少这么远才算“身边的一点”（太近就等于重合，改用探测）。</summary>
	public const float MinOffset = 10f;
	public static readonly Vector2 BodySize = new(40f, 110f);

	private static readonly Dictionary<string, ulong> Instances = new();

	public string Id => NpcId;
	public NpcArt Art { get; private set; }
	public Mode Current { get; private set; } = Mode.Off;
	/// <summary>看得见（淡入中或已经淡入）。</summary>
	public bool Shown => _alphaTarget > 0f;
	public string RoomId { get; private set; } = "";
	/// <summary>回血次数（测试用）。</summary>
	public int Heals { get; private set; }
	/// <summary>最近一次放的位置是怎么选的：footprint / probe / overlap（测试用）。</summary>
	public string LastPlacement { get; private set; } = "";
	/// <summary>伊吉的脚（原点就是脚）。</summary>
	public Vector2 Feet => GlobalPosition;

	private readonly List<(Vector2 feet, int segment)> _trail = new();
	private int _segment;
	private int _mySegment = -1;
	private bool _placed;
	private float _settle;
	private float _alpha, _alphaTarget;
	private bool _leaveAfterStory;
	private float _healTimer, _chantLeft;
	private bool _subscribed;
	/// <summary>主角最近走的方向（1 右，-1 左）；“身后”就是反方向。</summary>
	private float _playerDir = 1f;
	private bool _menuPaused;

	/// <summary>这个 NPC 现在归跟随的同伴（跟随期内）：房间里的同名 NPC 藏起、不登记舞台效果。</summary>
	public static bool Claims(string npcId)
	{
		if (string.IsNullOrEmpty(npcId) || !Instances.TryGetValue(npcId, out ulong id) || !IsInstanceIdValid(id)) return false;
		return InstanceFromId(id) is Companion c && c.InFollowPeriod;
	}

	/// <summary>进度上处在跟随期（不管主角在哪个区域）。</summary>
	public bool InFollowPeriod => GameSession.Progress.Flag(StartFlag) && !GameSession.Progress.Flag(EndFlag);

	private bool InRegion => RoomId.StartsWith(Region + "_");

	public override void _EnterTree()
	{
		if (!string.IsNullOrEmpty(NpcId)) Instances[NpcId] = GetInstanceId();
		if (Events.Instance == null || _subscribed) return;
		_subscribed = true;
		Events.Instance.VariableChanged += OnVariableChanged;
		Events.Instance.RoomEntered += OnRoomEntered;
		Events.Instance.RoomExiting += OnRoomExiting;
		Events.Instance.PlayerTeleported += OnPlayerTeleported;
		Events.Instance.ProgressRestored += Reevaluate;
		Events.Instance.NarrativeStarted += OnNarrativeStarted;
		Events.Instance.NarrativeFinished += OnNarrativeFinished;
		Events.Instance.BossEncounterStarted += OnBossStarted;
		Events.Instance.BossDefeated += OnBossDefeated;
		Events.Instance.PlayerDied += OnPlayerDied;
	}

	public override void _ExitTree()
	{
		if (Instances.TryGetValue(NpcId, out ulong id) && id == GetInstanceId()) Instances.Remove(NpcId);
		VNRegistry.Unregister((IStageEffect)this);
		if (Events.Instance == null || !_subscribed) return;
		_subscribed = false;
		Events.Instance.VariableChanged -= OnVariableChanged;
		Events.Instance.RoomEntered -= OnRoomEntered;
		Events.Instance.RoomExiting -= OnRoomExiting;
		Events.Instance.PlayerTeleported -= OnPlayerTeleported;
		Events.Instance.ProgressRestored -= Reevaluate;
		Events.Instance.NarrativeStarted -= OnNarrativeStarted;
		Events.Instance.NarrativeFinished -= OnNarrativeFinished;
		Events.Instance.BossEncounterStarted -= OnBossStarted;
		Events.Instance.BossDefeated -= OnBossDefeated;
		Events.Instance.PlayerDied -= OnPlayerDied;
	}

	public override void _Ready()
	{
		// 剧情暂停时也要能淡入、站到主角身边；走路只在没暂停时走（见 _PhysicsProcess）
		ProcessMode = ProcessModeEnum.Always;
		Art = GetNodeOrNull<NpcArt>("Art");
		if (Art == null)
		{
			Art = new NpcArt { Name = "Art", ArtId = NpcId, AutoRegister = false };
			AddChild(Art);
		}
		SetAlpha(0f, 0f);
		Visible = false;
	}

	private static Node2D Player => PlayerRegistry.Current;

	// =================================================================
	// 进度、房间、剧情事件
	// =================================================================

	private void OnVariableChanged(StringName key, Variant value)
	{
		if (key == StartFlag && value.VariantType == Variant.Type.Bool && value.AsBool() && InFollowPeriod && InRegion && Current != Mode.Following)
			Recruit();
		else if (key == EndFlag && Current == Mode.Following && !InFollowPeriod)
		{
			if (PauseService.IsRequestedBy(PauseService.Narrative)) _leaveAfterStory = true;
			else Leave();
		}
	}

	/// <summary>剧本写下 StartFlag 的那一刻：接替房间里的伊吉（同一位置、同一朝向），舞台效果改登记成自己。</summary>
	private void Recruit()
	{
		bool faceLeft = Art?.FacingLeft ?? false;
		Vector2? at = null;
		if (VNRegistry.TryGetEffect(NpcId, out IStageEffect effect) && effect is NpcArt roomArt && roomArt != Art && IsInstanceValid(roomArt))
		{
			at = (roomArt.GetParent() as Node2D ?? roomArt).GlobalPosition;
			faceLeft = roomArt.FacingLeft;
			VNRegistry.Unregister(effect);
		}
		BeginFollowing();
		if (at is Vector2 spot)
		{
			GlobalPosition = spot;
			Art?.Face(faceLeft);
			Art?.PlayAnim(NpcArt.Idle);
			_mySegment = JoinPlayerSegment(spot) ? _segment : -1;
			_placed = true;
			LastPlacement = "recruit";
			SetAlpha(1f, 0f);
		}
	}

	private void BeginFollowing()
	{
		Current = Mode.Following;
		_leaveAfterStory = false;
		VNRegistry.Register((IStageEffect)this);
		ResetTrail();
	}

	/// <summary>跟随结束（或主角离开这个区域）：淡出，注销舞台效果。</summary>
	private void Leave()
	{
		_leaveAfterStory = false;
		if (Current == Mode.Off) return;
		Current = Mode.Off;
		VNRegistry.Unregister((IStageEffect)this);
		_placed = false;
		SetAlpha(0f);
	}

	/// <summary>按现在的进度和房间重新决定要不要跟（读档、新游戏、进房间时）。</summary>
	private void Reevaluate()
	{
		if (Current == Mode.Healing) return;
		bool follow = InFollowPeriod && InRegion;
		if (follow && Current != Mode.Following) BeginFollowing();
		else if (!follow && Current == Mode.Following) Leave();
		if (!follow) SetAlpha(0f, 0f);
	}

	private void OnRoomExiting(string roomId)
	{
		if (Current == Mode.Healing) StopHealing(instant: true);
	}

	private void OnRoomEntered(string roomId)
	{
		RoomId = roomId ?? "";
		Reevaluate();
		if (Current == Mode.Following)
		{
			// 重新登记一次（回到 S3_03 时，房间里的伊吉不会登记；这里保证名字归自己）
			VNRegistry.Register((IStageEffect)this);
			ResetTrail();
			Hide(instant: true);
		}
	}

	private void OnPlayerTeleported(StringName spawnId)
	{
		if (Current != Mode.Following) return;
		ResetTrail();
		Hide(instant: true);
	}

	// 注：Hide 后 _placed = false，等主角站稳 SettleTime 秒再 TryPlace。

	private void OnNarrativeStarted(string scriptId, string label)
	{
		if (Current != Mode.Following) return;
		if (!_placed || !Near(FollowGap * 2.5f)) TryPlace(fadeIn: false);
		if (_placed)
		{
			Art?.FacePlayer();
			Art?.PlayAnim(NpcArt.Idle);
			Art?.SetSpeedScale(1f);
		}
	}

	private void OnNarrativeFinished(string scriptId, string label)
	{
		if (_leaveAfterStory) Leave();
	}

	private void OnPlayerDied()
	{
		if (Current == Mode.Healing) StopHealing(instant: false);
	}

	// =================================================================
	// 脚印
	// =================================================================

	private void ResetTrail()
	{
		_trail.Clear();
		_segment++;
		_mySegment = -1;
		_settle = 0f;
	}

	private static bool PlayerGrounded(Node2D player) => player is CharacterBody2D body && body.IsOnFloor();
	private static Vector2 PlayerFeet(Node2D player) => player.GlobalPosition + new Vector2(0f, BodyFeet.FeetOffset(player));

	private void RecordFootprint(Node2D player)
	{
		if (!PlayerGrounded(player)) return;
		Vector2 feet = PlayerFeet(player);
		// 主角身子宽，站在台边时脚底中点可能已经悬空；这种点伊吉站不了，不记
		if (!HasGround(feet)) return;
		if (_trail.Count > 0)
		{
			var (last, seg) = _trail[^1];
			if (last.DistanceTo(feet) < PointSpacing && Mathf.Abs(last.Y - feet.Y) <= SegmentStep) return;
			if (Mathf.Abs(last.X - feet.X) >= 1f) _playerDir = Mathf.Sign(feet.X - last.X);
			if (Mathf.Abs(last.Y - feet.Y) > SegmentStep || Mathf.Abs(last.X - feet.X) > SegmentGap) _segment = SegmentAt(feet) ?? _segment + 1;
			else _segment = seg;
		}
		_trail.Add((feet, _segment));
		if (_trail.Count > 400) _trail.RemoveRange(0, 100);
	}

	/// <summary>跳回原来那块地面：落点挨着某一段已有的脚印（高度一样、横向不超过 SegmentGap）就还算那一段。</summary>
	private int? SegmentAt(Vector2 feet)
	{
		for (int i = _trail.Count - 1; i >= 0; i--)
		{
			var (p, seg) = _trail[i];
			if (Mathf.Abs(p.Y - feet.Y) <= SegmentStep && Mathf.Abs(p.X - feet.X) <= SegmentGap) return seg;
		}
		return null;
	}

	/// <summary>主角现在所在的脚印段（主角在空中时是最后站过的那一段）。</summary>
	private int PlayerSegment => _trail.Count > 0 ? _trail[^1].segment : -1;

	private IEnumerable<Vector2> SegmentPoints(int segment) => _trail.Where(p => p.segment == segment).Select(p => p.feet);

	/// <summary>spot 和主角脚下的地面连着（每隔几像素往下探都有地、高度一致）：把 spot 记进主角这一段。</summary>
	private bool JoinPlayerSegment(Vector2 spot)
	{
		if (Player is not { } player || !PlayerGrounded(player)) return false;
		RecordFootprint(player);
		Vector2 feet = PlayerFeet(player);
		if (Mathf.Abs(feet.Y - spot.Y) > SegmentStep || !GroundConnected(spot, feet)) return false;
		_trail.Add((spot, PlayerSegment));
		return true;
	}

	// =================================================================
	// 放在哪里
	// =================================================================

	/// <summary>
	/// 在主角身边找一个安全的位置放下（换房、跟丢、剧情开始时）：主角脚下这一段的脚印 → 身后几个探测点 → 和主角重合。
	/// 主角不在地上时不放，返回 false（等落地再放）。
	/// </summary>
	public bool TryPlace(bool fadeIn = true)
	{
		if (Player is not { } player || !PlayerGrounded(player)) return false;
		RecordFootprint(player);
		Vector2 feet = PlayerFeet(player);
		float behind = -_playerDir;
		Vector2 spot = feet;
		string how = "overlap";
		int segment = PlayerSegment;

		// 1. 主角这一段的脚印：身后那一侧、最接近 FollowGap 的一点；身后没有就用另一侧
		List<Vector2> points = SegmentPoints(segment).ToList();
		if ((BestFootprint(points, feet, behind) ?? BestFootprint(points, feet, -behind)) is Vector2 b)
		{
			spot = b;
			how = "footprint";
		}
		else
		{
			// 2. 探测（先身后、再身前）：脚下有地、身体不碰墙、在房间里、和主角之间地面连着
			foreach (float side in new[] { behind, -behind })
			{
				foreach (float d in new[] { FollowGap, 35f, 20f })
				{
					Vector2 candidate = feet + new Vector2(side * d, 0f);
					if (!SafeSpot(candidate, feet)) continue;
					spot = candidate;
					how = "probe";
					_trail.Add((spot, segment));
					break;
				}
				if (how == "probe") break;
			}
		}
		// 3. 都不行：和主角重合（不强行偏移）
		GlobalPosition = spot;
		_mySegment = segment;
		_placed = true;
		LastPlacement = how;
		Art?.FacePlayer();
		Art?.PlayAnim(NpcArt.Idle);
		Art?.SetSpeedScale(1f);
		SetAlpha(1f, fadeIn ? FadeTime : 0f);
		return true;
	}

	private Vector2? BestFootprint(List<Vector2> points, Vector2 feet, float side)
	{
		Vector2? best = null;
		float bestScore = float.MaxValue;
		foreach (Vector2 p in points)
		{
			float dx = (p.X - feet.X) * side;
			if (dx < MinOffset || Mathf.Abs(p.Y - feet.Y) > SegmentStep) continue;
			float score = Mathf.Abs(dx - FollowGap);
			if (score < bestScore) { best = p; bestScore = score; }
		}
		return best;
	}

	/// <summary>这里能站：脚下 4 像素内有地、身体那一块不碰墙、在房间里，并且和 feet 之间的地面连着。</summary>
	public bool SafeSpot(Vector2 spot, Vector2 feet) => InRoom(spot) && HasGround(spot) && !BodyBlocked(spot) && GroundConnected(spot, feet);

	private bool InRoom(Vector2 spot)
	{
		List<Vector3I> cells = RoomCatalog.CellsOf(RoomId).ToList();
		if (cells.Count == 0 || !MetSysApi.Available) return true;
		Vector2 cell = MetSysApi.CellSize;
		int w = cells.Max(c => c.X) - cells.Min(c => c.X) + 1, h = cells.Max(c => c.Y) - cells.Min(c => c.Y) + 1;
		// 房间放在原点，房间坐标就是全局坐标
		return new Rect2(Vector2.Zero, new Vector2(w * cell.X, h * cell.Y)).Grow(-8f).HasPoint(spot - new Vector2(0f, 1f));
	}

	private bool HasGround(Vector2 spot)
	{
		var query = PhysicsRayQueryParameters2D.Create(spot + new Vector2(0f, -8f), spot + new Vector2(0f, 4f), Layers.World);
		var hit = GetWorld2D().DirectSpaceState.IntersectRay(query);
		return hit.Count > 0 && hit["normal"].AsVector2().Y < -0.7f;
	}

	private bool BodyBlocked(Vector2 spot)
	{
		var shape = new RectangleShape2D { Size = BodySize };
		var query = new PhysicsShapeQueryParameters2D
		{
			Shape = shape,
			Transform = new Transform2D(0f, spot + new Vector2(0f, -BodySize.Y * 0.5f - 3f)),
			CollisionMask = Layers.World,
		};
		return GetWorld2D().DirectSpaceState.IntersectShape(query, 1).Count > 0;
	}

	private bool GroundConnected(Vector2 a, Vector2 b)
	{
		float dx = b.X - a.X;
		int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(dx) / PointSpacing));
		for (int i = 0; i <= steps; i++)
		{
			Vector2 p = new(a.X + dx * i / steps, a.Y);
			if (!HasGround(p)) return false;
		}
		return true;
	}

	private bool Near(float distance) => Player is { } player && _placed && Feet.DistanceTo(PlayerFeet(player)) <= distance;

	// =================================================================
	// 每帧
	// =================================================================

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		UpdateFade(dt);
		bool paused = GetTree().Paused;
		// 剧情暂停时待机动画照常动；菜单 / 地图暂停时动画也停
		bool menuPaused = paused && !PauseService.IsRequestedBy(PauseService.Narrative);
		if (menuPaused != _menuPaused && Art?.Sprite != null)
		{
			if (menuPaused) Art.Sprite.Pause();
			else Art.Sprite.Play();
		}
		_menuPaused = menuPaused;
		if (paused || Player is not { } player) return;
		if (Current == Mode.Following) Follow(player, dt);
		else if (Current == Mode.Healing) Heal(player, dt);
	}

	private void Follow(Node2D player, float dt)
	{
		RecordFootprint(player);
		Vector2 feet = PlayerFeet(player);
		if (!_placed)
		{
			// 先完全淡出再换位置（不在半透明时瞬移）
			if (_alpha > 0f) return;
			_settle = PlayerGrounded(player) ? _settle + dt : 0f;
			if (_settle >= SettleTime) TryPlace();
			return;
		}
		if (_alphaTarget <= 0f) return; // 正在淡出
		if (Feet.DistanceTo(feet) > TooFar)
		{
			Hide(instant: false);
			return;
		}
		List<Vector2> mine = SegmentPoints(_mySegment).ToList();
		bool sameSegment = _mySegment == PlayerSegment;
		float targetX;
		if (sameSegment)
		{
			float side = Mathf.Sign(Feet.X - feet.X);
			if (side == 0f) side = -_playerDir;
			targetX = feet.X + side * FollowGap;
		}
		else
		{
			// 主角去了别的地面：走到这一段的断点（离开这一段之前最后踩的那一点），到了就淡出
			int exit = _trail.FindLastIndex(p => p.segment == _mySegment);
			if (exit < 0)
			{
				Hide(instant: false);
				return;
			}
			targetX = _trail[exit].feet.X;
			if (Mathf.Abs(targetX - Feet.X) <= 2f)
			{
				Hide(instant: false);
				return;
			}
		}
		if (mine.Count > 0) targetX = Mathf.Clamp(targetX, mine.Min(p => p.X), mine.Max(p => p.X));
		float dx = targetX - Feet.X;
		if (Mathf.Abs(dx) <= 2f)
		{
			if (Art?.Current == NpcArt.Walk) Art.PlayAnim(NpcArt.Idle);
			Art?.SetSpeedScale(1f);
			if (Art?.Current == NpcArt.Idle) Art?.FacePlayer();
			return;
		}
		float lag = Mathf.Abs(dx);
		float speed = Mathf.Clamp(WalkSpeed + lag * 3f, WalkSpeed, MaxSpeed);
		float step = Mathf.Min(lag, speed * dt);
		float x = Feet.X + Mathf.Sign(dx) * step;
		GlobalPosition = new Vector2(x, HeightAt(mine, x));
		Art?.Face(dx < 0f);
		// 走起来就换走路动画（出示泥肝播到一半也打断）
		if (Art?.Current != NpcArt.Walk) Art?.PlayAnim(NpcArt.Walk);
		Art?.SetSpeedScale(Mathf.Clamp(speed / WalkSpeed, 1f, 3f));
	}

	/// <summary>这一段脚印在 x 处的高度（取最近的脚印）。</summary>
	private float HeightAt(List<Vector2> points, float x)
	{
		if (points.Count == 0) return Feet.Y;
		Vector2 nearest = points[0];
		foreach (Vector2 p in points)
			if (Mathf.Abs(p.X - x) < Mathf.Abs(nearest.X - x)) nearest = p;
		return nearest.Y;
	}

	/// <summary>淡出，等主角站稳后在身边重新出现。instant：不淡出，直接藏起（换房时）。</summary>
	private void Hide(bool instant)
	{
		_placed = false;
		_settle = 0f;
		SetAlpha(0f, instant ? 0f : FadeTime);
	}

	private void SetAlpha(float target, float? time = null)
	{
		_alphaTarget = target;
		float t = time ?? FadeTime;
		if (t <= 0f) _alpha = target;
		ApplyAlpha();
	}

	private void UpdateFade(float dt)
	{
		// 用精确比较：MoveToward 最后一步会正好落到目标（近似比较会停在 0 附近的极小值，导致一直“没淡完”）
		if (_alpha == _alphaTarget) return;
		_alpha = Mathf.MoveToward(_alpha, _alphaTarget, dt / Mathf.Max(FadeTime, 0.01f));
		ApplyAlpha();
	}

	private void ApplyAlpha()
	{
		Modulate = new Color(1f, 1f, 1f, _alpha);
		Visible = _alpha > 0f;
	}

	/// <summary>正在吟唱（决战助阵）。</summary>
	public bool Chanting => Current == Mode.Healing && _chantLeft > 0f;

	/// <summary>现在的不透明度（测试用）。</summary>
	public float Alpha => _alpha;

	// =================================================================
	// 决战助阵
	// =================================================================

	private void OnBossStarted(StringName bossId, string displayName, int maxHp)
	{
		if (RoomId != BossRoom || (BossIds.Count > 0 && !BossIds.Contains(bossId))) return;
		if (Current == Mode.Following) Leave();
		Current = Mode.Healing;
		VNRegistry.Register((IStageEffect)this);
		GlobalPosition = BossStand;
		_placed = true;
		_healTimer = HealInterval;
		_chantLeft = 0f;
		Art?.FacePlayer();
		Art?.PlayAnim(NpcArt.Idle);
		Art?.SetSpeedScale(1f);
		SetAlpha(1f);
	}

	private void OnBossDefeated(StringName bossId, Vector2 position)
	{
		if (Current == Mode.Healing && (BossIds.Count == 0 || BossIds.Contains(bossId))) StopHealing(instant: false);
	}

	private void StopHealing(bool instant)
	{
		if (Current != Mode.Healing) return;
		Current = Mode.Off;
		VNRegistry.Unregister((IStageEffect)this);
		_placed = false;
		_chantLeft = 0f;
		Art?.PlayAnim(NpcArt.Idle);
		SetAlpha(0f, instant ? 0f : FadeTime);
	}

	private void Heal(Node2D player, float dt)
	{
		if (_chantLeft > 0f)
		{
			_chantLeft -= dt;
			if (_chantLeft > 0f) return;
			if (player.GetNodeOrNull<Stats>("Stats") is { IsDepleted: false } stats && stats.Health < stats.MaxHealth)
			{
				stats.Heal(HealAmount);
				Heals++;
			}
			Art?.PlayAnim(NpcArt.Idle);
			_healTimer = HealInterval;
			return;
		}
		Art?.FacePlayer();
		_healTimer -= dt;
		if (_healTimer > 0f) return;
		_chantLeft = ChantTime;
		Art?.PlayAnim(NpcArt.Chant);
	}

	// =================================================================
	// 舞台效果 [效果 igi …]
	// =================================================================

	public void Play(string[] args) => Play(args, null);

	public void Play(string[] args, System.Action done)
	{
		string action = args != null && args.Length > 0 ? args[0] : "";
		if (action is "跟上" or "follow")
		{
			if (Current == Mode.Following && (!_placed || !Near(FollowGap * 1.5f))) TryPlace(fadeIn: false);
			Art?.FacePlayer();
			done?.Invoke();
			return;
		}
		if (Art != null) Art.Play(args, done);
		else done?.Invoke();
	}
}
