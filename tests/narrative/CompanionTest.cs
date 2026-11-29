using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using SonOfMud.Core;
using SonOfMud.Narrative.Runtime;
using SonOfMud.Narrative.World;
using SonOfMud.Player;
using SonOfMud.World;

/// <summary>
/// 伊吉跟随（Companion）：正式入口开新游戏，真实按键。
/// - S3_03 第一次对话：主角站在提示刚出现的地方（离伊吉 60～70 像素）按 E，「跟上」要真的走完（对话时游戏暂停），对话不卡；
///   写 talked.igi 的那一刻跟随的伊吉接替（同一位置），紧接着的「出示泥肝」由它播；房间里的伊吉藏起、不登记。
/// - 走路 / 待机切换、朝向、停在身后；从高台掉下去：淡出、在下面的地面淡入；换房出现在身边、站在地上。
/// - 放的位置安全：窄平台、背后贴墙、悬崖边触发剧情、换房时主角在空中。
/// - 剧情开始时不在身边 → 当场站到主角身边。读档恢复（两个方向）；回 S3_03 仍只有跟随的伊吉登记。
/// - 裂痕读完：淡出，房间里的伊吉回来；地图四不跟。
/// - 决战助阵：Boss 开战后在站位淡入、吟唱、回血，Boss 倒下后淡出；没有碰撞体。
/// </summary>
public partial class CompanionTest : NarrativeFlowBase
{
	protected override string SuiteName => "narrative_companion";

	private Companion Igi => MainGame?.GetNodeOrNull<Companion>("Igi");
	private readonly List<Node> _temp = new();
	private byte[] _noTalkSave;
	private string _fixture;

	protected override async Task RunChecks()
	{
		Listen();
		Events.Instance.RoomEntered += OnRoomEntered;
		try
		{
			int errorBase = Errors.Count;
			int narrativeErrors = NarrativeLog.ErrorCount;
			bool started = await EnterMainGame(StartMode.NewGame);
			BindNarrative();
			_fixture = LoadTestScript().Id;
			await WaitSettled();
			Check(started && Narr != null && Igi != null && Igi.Art != null, "正式入口开新游戏，main_game 里有跟随的伊吉（Igi）");
			if (Narr == null || Igi == null) return;
			Check(!Igi.Shown && Igi.Current == Companion.Mode.Off, "开局：伊吉不跟、看不见");

			await NotYetRecruited();
			await Recruit();
			await FollowWalk();
			await RoomChangeAndFall();
			await SafePlacement();
			await StoryNearby();
			await SaveLoad();
			await BackToTemple();
			await DistrictsDone();
			await MapFour();
			await BossHeal();

			Check(Errors.Count == errorBase && NarrativeLog.ErrorCount == narrativeErrors,
				"全程零报错" + (Errors.Count > errorBase ? "：" + string.Join(" | ", Errors.Snapshot().Skip(errorBase).Take(5)) : ""));
		}
		finally
		{
			Events.Instance.RoomEntered -= OnRoomEntered;
			Unlisten();
			ReleaseInputs();
		}
	}

	// ---------- 工具 ----------

	private void OnRoomEntered(string roomId)
	{
		_temp.Clear();
		Callable.From(() => { if (World?.CurrentRoom != null && IsInstanceValid(World.CurrentRoom)) FreezeEnemies(World.CurrentRoom); }).CallDeferred();
	}

	private static void FreezeEnemies(Node node)
	{
		foreach (Node child in node.GetChildren())
		{
			if (child is SonOfMud.Enemy.EnemyBody enemy) enemy.ProcessMode = ProcessModeEnum.Disabled;
			FreezeEnemies(child);
		}
	}

	private Node2D Obj(string name) => World.CurrentRoom.GetNodeOrNull<Node2D>("Objects/" + name);
	private NpcArt RoomArt => Obj("Npc_Igi")?.GetNodeOrNull<NpcArt>("Art");
	private static IStageEffect EffectOwner => VNRegistry.TryGetEffect("igi", out IStageEffect e) ? e : null;
	private static string OwnerName(IStageEffect e) => e switch { null => "没有", Companion => "跟随的伊吉", NpcArt => "房间里的伊吉", _ => e.GetType().Name };
	private Vector2 Feet => Player.GlobalPosition + new Vector2(0f, BodyFeet.FeetOffset(Player));
	private float Gap => Igi.Feet.DistanceTo(Feet);
	private string Where => $"伊吉 {Igi.Feet.Round()} 透明度 {Igi.Alpha:0.00} 模式 {Igi.Current} 放法 {Igi.LastPlacement}，主角脚 {Feet.Round()} 在地上 {Player.IsOnFloor()}";
	private static bool Flag(string key) => GameSession.Progress.Flag(key);

	private async Task Enter(string room, string spawn = "Default")
	{
		await Teleport(room, spawn);
		FreezeEnemies(World.CurrentRoom);
		await WaitUntil(() => Narr.MainActive || Narr.Subtitle.IsShowing, 20);
		if (Narr.MainActive) await Play();
	}

	private async Task<List<string>> Play(int maxTaps = 80, System.Action observe = null)
	{
		var log = new List<string>();
		await AdvanceUntil(() => !Narr.MainActive, maxTaps, () =>
		{
			observe?.Invoke();
			string s = $"{(Narr.Dialog.NameVisible ? Narr.Dialog.CurrentName : "旁白")}：{Narr.Dialog.CurrentText}";
			if (log.LastOrDefault() != s) log.Add(s);
		});
		if (!Narr.MainActive)
		{
			await WaitUntil(() => !PauseService.IsPaused, 60);
			await Frames(3);
		}
		return log;
	}

	/// <summary>朝物件走，提示一出现就停（不再往前挪），按 E。</summary>
	private async Task<bool> Use(string node, string prompt)
	{
		Node2D target = Obj(node);
		if (target == null) return false;
		bool right = target.GlobalPosition.X >= Player.GlobalPosition.X;
		if (Interactor.CurrentPrompt != prompt)
		{
			await HoldUntil(right ? PlayerActions.Right : PlayerActions.Left, () => Interactor.CurrentPrompt == prompt, 400);
			await WaitUntil(() => Mathf.Abs(Player.Velocity.X) < 1f, 60);
		}
		await Frames(2);
		if (Interactor.CurrentPrompt != prompt) return false;
		await KeyTap(Key.E);
		return await WaitUntil(() => Narr.MainActive, 60);
	}

	private async Task<bool> WaitShown(int frames = 120) => await WaitUntil(() => Igi.Shown && Igi.Alpha >= 0.99f, frames);

	/// <summary>伊吉现在站的地方安全：脚下有地、身体不碰墙（和主角重合也算安全）。</summary>
	private bool StandsSafely() => Igi.SafeSpot(Igi.Feet, Igi.Feet);

	private StaticBody2D AddBlock(Vector2 center, Vector2 size)
	{
		var body = new StaticBody2D { CollisionLayer = Layers.World, CollisionMask = 0, GlobalPosition = center };
		body.AddChild(new CollisionShape2D { Shape = new RectangleShape2D { Size = size } });
		World.CurrentRoom.AddChild(body);
		_temp.Add(body);
		return body;
	}

	private void ClearBlocks()
	{
		foreach (Node n in _temp) if (IsInstanceValid(n)) n.QueueFree();
		_temp.Clear();
	}

	/// <summary>把主角放到 feet（脚的位置）并停下；发 PlayerTeleported 让伊吉重新找位置。</summary>
	private async Task PutPlayer(Vector2 feet)
	{
		ReleaseInputs();
		BodyFeet.PlaceFeetAt(Player, feet);
		Player.Velocity = Vector2.Zero;
		Events.Instance.EmitSignal(Events.SignalName.PlayerTeleported, (StringName)"Test");
		await Frames(3);
	}

	// ---------- 1. 还没说过话 ----------

	private async Task NotYetRecruited()
	{
		await Enter("S3_03");
		Check(Obj("Npc_Igi").Visible && EffectOwner == RoomArt && !Igi.Shown,
			$"S3_03 还没说过话：房间里的伊吉在、舞台效果归它（{OwnerName(EffectOwner)}），跟随的伊吉看不见");
		// 存一个“还没说过话”的档，后面读回来用
		Check(Saves.SaveToDisk("S3_03") && (_noTalkSave = ReadSaveBytes()) != null, "S3_03 存档（talked.igi 还不成立）");
	}

	// ---------- 2. 第一次对话：「跟上」不卡、接替 ----------

	private async Task Recruit()
	{
		Node2D npc = Obj("Npc_Igi");
		NpcArt roomArt = RoomArt;
		Vector2 npcStart = npc.GlobalPosition;
		// 从右边过来，站在离伊吉 65 像素的地方（提示刚出现的距离，比「跟上」停下的 48 像素远）：「跟上」要走几步。
		// （从左边过来时存档点更近，要走到 40 像素以内才轮到伊吉的提示，「跟上」不用走。）
		await HoldUntil(PlayerActions.Right, () => Player.GlobalPosition.X > npcStart.X + 120f, 400);
		await WaitUntil(() => Mathf.Abs(Player.Velocity.X) < 1f, 60);
		BodyFeet.PlaceFeetAt(Player, new Vector2(npcStart.X + 65f, Feet.Y));
		Player.Velocity = Vector2.Zero;
		await Frames(3);
		bool used = await Use("Npc_Igi", "交谈");
		float startGap = Mathf.Abs(npc.GlobalPosition.X - Player.GlobalPosition.X);

		Vector2? handoverIgi = null, handoverNpc = null;
		bool handoverFace = false, roomFace = false;
		void OnVar(StringName key, Variant value)
		{
			if (key != "talked.igi") return;
			handoverIgi = Igi.Feet;
			handoverNpc = npc.GlobalPosition;
			handoverFace = Igi.Art.FacingLeft;
			roomFace = roomArt.FacingLeft;
		}
		Events.Instance.VariableChanged += OnVar;
		string liverAnim = "", liverOwner = "";
		bool liverShown = false, npcHiddenAtLiver = false;
		List<string> log;
		try
		{
			log = await Play(observe: () =>
			{
				if (!Narr.Dialog.CurrentText.StartsWith("神的心意") || liverOwner != "") return;
				liverAnim = Igi.Art.Current;
				liverOwner = OwnerName(EffectOwner);
				liverShown = Igi.Shown && Igi.Visible;
				npcHiddenAtLiver = !npc.Visible;
			});
		}
		finally { Events.Instance.VariableChanged -= OnVar; }

		bool finished = !Narr.MainActive && log.LastOrDefault() == "穆尔图库尔：塔姆图？";
		Check(used && startGap > 49f && finished,
			$"S3_03 主角在提示刚出现处（离伊吉 {startGap:0} 像素）按 E 交谈：「跟上」走完、对话播到底不卡（{log.Count} 句，最后一句「{log.LastOrDefault()}」）");
		Check(Mathf.Abs(npc.GlobalPosition.X - npcStart.X) > 1f, $"「跟上」时房间里的伊吉真的走了（{npcStart.X:0} → {npc.GlobalPosition.X:0}）");
		Check(handoverIgi.HasValue && handoverNpc.HasValue && handoverIgi.Value.DistanceTo(handoverNpc.Value) < 1f && handoverFace == roomFace,
			$"写 talked.igi 的那一刻：跟随的伊吉站在房间伊吉的位置、朝向一样（{handoverIgi} / {handoverNpc}，朝左 {handoverFace} / {roomFace}）");
		Check(liverOwner == "跟随的伊吉" && liverShown && liverAnim == NpcArt.ShowLiver && npcHiddenAtLiver,
			$"紧接着的「出示泥肝」由看得见的跟随伊吉播（效果归 {liverOwner}，动画 {liverAnim}，看得见 {liverShown}，房间伊吉藏起 {npcHiddenAtLiver}）");
		Check(Flag("talked.igi") && Igi.Current == Companion.Mode.Following && !npc.Visible && EffectOwner == Igi,
			$"对话后：伊吉跟随，房间里的伊吉藏起，舞台效果归跟随的伊吉（{OwnerName(EffectOwner)}）");
	}

	// ---------- 3. 走路 / 待机、朝向 ----------

	private async Task FollowWalk()
	{
		await WaitUntil(() => !Narr.MainActive && !PauseService.IsPaused, 60);
		bool walked = false;
		float startX = Igi.Feet.X;
		await HoldUntil(PlayerActions.Right, () => { walked |= Igi.Art.Current == NpcArt.Walk; return Player.GlobalPosition.X > startX + 320f; }, 240);
		bool behind = Igi.Feet.X < Player.GlobalPosition.X;
		await Frames(90);
		float gap = Player.GlobalPosition.X - Igi.Feet.X;
		Check(walked && behind && Igi.Feet.X > startX + 200f, $"主角往右走：伊吉播走路动画跟上，在主角身后（{Where}）");
		Check(Igi.Art.Current == NpcArt.Idle && gap > 30f && gap < 70f && !Igi.Art.FacingLeft && StandsSafely(),
			$"主角停下：伊吉停在身后 {gap:0} 像素、待机、朝向主角（{Igi.Art.Current}，朝左 {Igi.Art.FacingLeft}）");
		bool turned = false;
		float turnFrom = Player.GlobalPosition.X;
		// 往左走 250 像素（S3_03 左边 x 700～1020 有个坑，别走进去）
		await HoldUntil(PlayerActions.Left, () => { turned |= Igi.Art.FacingLeft && Igi.Art.Current == NpcArt.Walk; return Player.GlobalPosition.X < turnFrom - 250f; }, 240);
		await Frames(90);
		Check(turned && Igi.Feet.X > Player.GlobalPosition.X && Igi.Art.FacingLeft && Igi.Art.Current == NpcArt.Idle && Igi.Alpha >= 0.99f && Player.IsOnFloor() && Mathf.Abs(Igi.Feet.Y - Feet.Y) < 7f,
			$"主角掉头往左走过伊吉：伊吉转身跟（朝左走），停下时在主角右后方、朝左待机（{Where}）");
	}

	// ---------- 4. 换房、掉下高台 ----------

	private async Task RoomChangeAndFall()
	{
		await Enter("S3_05");
		bool shown = await WaitShown();
		Check(shown && Gap < 80f && StandsSafely() && Igi.Current == Companion.Mode.Following,
			$"传送进 S3_05：伊吉在主角身边淡入，站在地上（{Where}）");

		// 走边缘换房：从 S3_03 往右走进 S3_04（左上台子）
		await Enter("S3_03");
		await WaitShown();
		await HoldUntil(PlayerActions.Right, () => World.CurrentRoomDef?.Id == "S3_04", 900);
		await HoldUntil(PlayerActions.Right, () => Player.IsOnFloor(), 30);
		ReleaseInputs();
		bool edge = await WaitShown(180);
		Check(World.CurrentRoomDef?.Id == "S3_04" && edge && Gap < 80f && StandsSafely(),
			$"走边缘从 S3_03 进 S3_04：伊吉出现在主角身边、站在地上（{Where}）");

		float topY = Feet.Y;
		float minAlpha = 1f;
		await HoldUntil(PlayerActions.Right, () => { minAlpha = Mathf.Min(minAlpha, Igi.Alpha); return Feet.Y > topY + 200f && Player.IsOnFloor(); }, 300);
		ReleaseInputs();
		bool back = await WaitUntil(() => { minAlpha = Mathf.Min(minAlpha, Igi.Alpha); return Igi.Alpha >= 0.99f && Mathf.Abs(Igi.Feet.Y - Feet.Y) < 7f; }, 180);
		Check(minAlpha < 0.01f && back && Gap < 80f && StandsSafely(),
			$"主角从台子跳下到下面的地面：伊吉跟不过去先淡出（最低透明度 {minAlpha:0.00}），再在下面主角身边淡入（{Where}）");
	}

	// ---------- 5. 放的位置安全（IG1） ----------

	private async Task SafePlacement()
	{
		await Enter("S3_03");
		Vector2 floor = Feet;

		// 窄平台：只有 24 像素宽，悬在半空
		Vector2 narrow = floor + new Vector2(240f, -300f);
		AddBlock(narrow + new Vector2(0f, 8f), new Vector2(24f, 16f));
		await Frames(2);
		await PutPlayer(narrow);
		bool placed = await WaitUntil(() => Igi.Shown && Player.IsOnFloor(), 120);
		await Frames(20);
		Check(placed && Igi.LastPlacement == "overlap" && Igi.Feet.DistanceTo(Feet) < 2f && Player.IsOnFloor(),
			$"窄平台（24 像素宽）落脚：身边没有能站的地方，伊吉和主角重合，不悬空（{Where}）");
		ClearBlocks();

		// 背后贴墙、身前也有墙：探测点都被挡住
		await PutPlayer(floor);
		await WaitUntil(() => Player.IsOnFloor(), 60);
		AddBlock(Feet + new Vector2(-40f, -80f), new Vector2(30f, 160f));
		AddBlock(Feet + new Vector2(40f, -80f), new Vector2(30f, 160f));
		await Frames(2);
		await PutPlayer(Feet);
		await WaitShown();
		Check(Igi.LastPlacement == "overlap" && Igi.Feet.DistanceTo(Feet) < 2f,
			$"两边贴墙的出生点：伊吉不嵌进墙里，和主角重合（{Where}）");
		ClearBlocks();

		// 只有背后贴墙：放到身前
		await Frames(2);
		AddBlock(Feet + new Vector2(-40f, -80f), new Vector2(30f, 160f));
		await Frames(2);
		await PutPlayer(Feet);
		await WaitShown();
		Check(Igi.LastPlacement == "probe" && Igi.Feet.X > Feet.X + 10f && StandsSafely(),
			$"背后贴墙：伊吉放到身前的空地上（{Where}）");
		ClearBlocks();

		// 悬崖边：主角站在台边、面朝台里，身后是悬崖；这时触发剧情
		Vector2 ledge = floor + new Vector2(-200f, -300f);
		AddBlock(ledge + new Vector2(-60f, 8f), new Vector2(120f, 16f)); // 台子从 ledge.X-120 到 ledge.X
		await Frames(2);
		await PutPlayer(ledge + new Vector2(-14f, 0f));
		await WaitUntil(() => Player.IsOnFloor(), 60);
		// 往台里走一小段：身后（右边）是悬崖
		await HoldUntil(PlayerActions.Left, () => Feet.X < ledge.X - 44f, 60);
		await WaitUntil(() => Player.IsOnFloor() && Mathf.Abs(Player.Velocity.X) < 1f, 60);
		Events.Instance.EmitSignal(Events.SignalName.PlayerTeleported, (StringName)"Test");
		await Frames(1);
		Narr.Request(_fixture, "名牌");
		await WaitUntil(() => Narr.MainActive, 30);
		await Frames(2);
		bool shownInStory = Igi.Shown;
		Check(shownInStory && StandsSafely() && Igi.Feet.X <= ledge.X - 1f,
			$"悬崖边触发剧情：伊吉当场出现在台上（不在悬崖外，台边 x={ledge.X:0}）（{Where}）");
		await Play();
		ClearBlocks();

		// 换房时主角在空中：落地以前不出现（换房当帧就把主角抬到空中）
		ReleaseInputs();
		World.LoadRoomImmediate("S3_04", "Default");
		BodyFeet.PlaceFeetAt(Player, Feet + new Vector2(0f, -220f));
		Player.Velocity = Vector2.Zero;
		bool hiddenInAir = true;
		bool landed = await WaitUntil(() => { if (!Player.IsOnFloor()) hiddenInAir &= !Igi.Shown; return Player.IsOnFloor(); }, 180);
		bool appeared = await WaitShown();
		Check(landed && hiddenInAir && appeared && StandsSafely() && Mathf.Abs(Igi.Feet.Y - Feet.Y) < 7f,
			$"换房时主角在空中：落地以前伊吉不出现，落地后在主角身边出现、站在地上（{Where}）");
	}

	// ---------- 6. 剧情时站在主角身边 ----------

	private async Task StoryNearby()
	{
		await Enter("S3_04");
		await WaitShown();
		bool used = await Use("Story_Omen1", "查看征兆");
		await Frames(2);
		float gap = Gap;
		bool idle = Igi.Art.Current == NpcArt.Idle;
		bool faces = Igi.Art.FacingLeft == (Igi.Feet.X > Player.GlobalPosition.X);
		Check(used && Narr.MainActive && Igi.Shown && gap < 80f && idle && faces,
			$"S3_04 读征兆：伊吉站在主角身边 {gap:0} 像素、待机、面向主角（{Where}）");
		await AdvanceUntil(() => !Narr.MainActive || Narr.Choice.IsOpen, 20);
		if (Narr.Choice.IsOpen) Narr.StopMain();
		await WaitUntil(() => !PauseService.IsPaused, 60);
		await Frames(3);

		// 伊吉刚被藏起（还没重新出现）时触发剧情：当场站到主角身边
		Events.Instance.EmitSignal(Events.SignalName.PlayerTeleported, (StringName)"Test");
		await Frames(1);
		bool hiddenBefore = !Igi.Shown;
		Narr.Request(_fixture, "名牌");
		await WaitUntil(() => Narr.MainActive, 30);
		await Frames(1);
		Check(hiddenBefore && Igi.Shown && Gap < 80f && StandsSafely(), $"伊吉不在身边时剧情开始：当场站到主角身边（{Where}）");
		await Play();
	}

	// ---------- 7. 读档 ----------

	private async Task SaveLoad()
	{
		await Enter("S3_03");
		Check(Saves.SaveToDisk("S3_03"), "跟随中在 S3_03 存档");

		bool loaded = await EnterMainGame(StartMode.Continue);
		BindNarrative();
		await WaitSettled();
		bool shown = await WaitShown(180);
		Check(loaded && Igi != null && Flag("talked.igi") && Igi.Current == Companion.Mode.Following && shown && Gap < 80f && StandsSafely(),
			$"读档（跟随中存的）：伊吉照样跟随、出现在主角身边（{(Igi != null ? Where : "没有伊吉")}）");
		Check(World.CurrentRoomDef?.Id == "S3_03" && !Obj("Npc_Igi").Visible && EffectOwner == Igi,
			$"读档回到 S3_03：房间里的伊吉不出现，舞台效果归跟随的伊吉（{OwnerName(EffectOwner)}）");
	}

	// ---------- 8. 回神殿：再说一次话不行（不抢 E）、离开再回来 ----------

	private async Task BackToTemple()
	{
		await Enter("S3_04");
		await WaitShown();
		await Enter("S3_03");
		await WaitShown();
		Check(!Obj("Npc_Igi").Visible && EffectOwner == Igi && Igi.Shown, $"离开 S3_03 再回来：仍只有跟随的伊吉（{OwnerName(EffectOwner)}）");
		Check(Descendants(Igi).OfType<CollisionObject2D>().Count() == 0,
			"跟随的伊吉身上没有碰撞体 / 互动区域：敌人打不到、挡不住，也不抢按 E");
	}

	private static IEnumerable<Node> Descendants(Node node)
	{
		foreach (Node child in node.GetChildren())
		{
			yield return child;
			foreach (Node n in Descendants(child)) yield return n;
		}
	}

	// ---------- 9. 裂痕读完：回神殿 ----------

	private async Task DistrictsDone()
	{
		GameSession.Progress.SetVar("liver.1", true);
		GameSession.Progress.SetVar("liver.2", true);
		GameSession.Progress.SetVar("liver.3", true);
		await Enter("S3_06");
		await WaitShown();
		Node2D crack = Obj("Story_Crack");
		// 编辑器里裂痕的触碰范围可能被拖离了节点（narrative_story 的已知问题）：走不到就直接播这一段
		bool used = crack != null && crack.Visible && (await Use("Story_Crack", "让伊吉读泥肝") || (Narr.Request("c_city", "裂痕") && await WaitUntil(() => Narr.MainActive, 30)));
		bool shownDuring = false;
		await Play(observe: () => shownDuring |= Igi.Shown && Gap < 80f);
		bool gone = await WaitUntil(() => Igi.Alpha <= 0f, 60);
		Check(used && Flag("districts_done") && shownDuring && gone && Igi.Current == Companion.Mode.Off && EffectOwner == null,
			$"S3_06 读出裂痕：剧情里伊吉在身边，播完后淡出，不再跟（触发 {used}，剧情里在身边 {shownDuring}，{Where}，效果归 {OwnerName(EffectOwner)}）");
		await Enter("S3_05");
		await Frames(30);
		Check(!Igi.Shown, "裂痕读完后去别的街区：伊吉不出现");
		await Enter("S3_03");
		await Frames(5);
		Check(Obj("Npc_Igi").Visible && EffectOwner == RoomArt && !Igi.Shown,
			$"回到 S3_03：房间里的伊吉回到原位，舞台效果归它（{OwnerName(EffectOwner)}）");
		bool talk = await Use("Npc_Igi", "交谈");
		string anim = "";
		List<string> log = await Play(observe: () => { if (Narr.Dialog.CurrentText.StartsWith("神的心意")) anim = RoomArt.Current; });
		Check(talk && log.FirstOrDefault()?.StartsWith("伊吉：神的心意") == true && anim == NpcArt.ShowLiver,
			$"再和神殿里的伊吉说话：播肝占卜，房间里的伊吉出示泥肝（{anim}）");
	}

	// ---------- 10. 地图四不跟；读“还没说过话”的档 ----------

	private async Task MapFour()
	{
		GameSession.Progress.SetVar("districts_done", false);
		await Enter("S4_10");
		await Frames(40);
		Check(Flag("talked.igi") && !Igi.Shown && Igi.Current == Companion.Mode.Off, "地图四（就算还在跟随期）：伊吉不跟、不出现");
		await Enter("S3_02");
		bool shown = await WaitShown(180);
		Check(shown && Igi.Current == Companion.Mode.Following, $"回到地图三（S3_02）：伊吉又出现在身边（{Where}）");
		GameSession.Progress.SetVar("districts_done", true);
		await WaitUntil(() => Igi.Alpha <= 0f, 60);

		// 读一个“还没说过话”的档：伊吉不跟；S3_03 房间里的伊吉在、效果归它
		WriteSaveBytes(_noTalkSave);
		bool loaded = await EnterMainGame(StartMode.Continue);
		BindNarrative();
		await WaitSettled();
		await Frames(30);
		Check(loaded && World.CurrentRoomDef?.Id == "S3_03" && !Flag("talked.igi") && !Igi.Shown && Igi.Current == Companion.Mode.Off && Obj("Npc_Igi").Visible && EffectOwner == RoomArt,
			$"读一个 talked.igi 不成立的档：伊吉不跟，S3_03 房间里的伊吉在、效果归它（{OwnerName(EffectOwner)}）");
	}

	// ---------- 11. 决战助阵 ----------

	private async Task BossHeal()
	{
		GameSession.Progress.SetVar("talked.igi", true);
		GameSession.Progress.SetVar("districts_done", true);
		int encounters = 0;
		void OnEncounter(StringName id, string name, int hp) => encounters++;
		Events.Instance.BossEncounterStarted += OnEncounter;
		await Enter("S4_11");
		await Frames(10);
		Events.Instance.BossEncounterStarted -= OnEncounter;
		// 终末之室现在有真的最终 Boss：主角一进竞技场塔姆图就登场开战，所以这里可能已经开打了。
		// 没开打 → 伊吉不出现；已经开打 → 伊吉来助阵。下面再用一场测试 Boss 单独验证吟唱回血。
		Check(encounters == 0 ? !Igi.Shown : Igi.Shown,
			$"进终末之室：Boss 开战前伊吉不出现，开战后才出现（开战 {encounters} 次，伊吉{(Igi.Shown ? "在" : "不在")}）");
		Igi.HealInterval = 1f;
		Igi.ChantTime = 0.5f;
		var stats = Player.GetNode<SonOfMud.Combat.Stats>("Stats");
		stats.TakeDamage(30);
		int hurt = stats.Health;
		Events.Instance.EmitSignal(Events.SignalName.BossEncounterStarted, (StringName)"test_boss", "测试 Boss", 100);
		bool shown = await WaitShown(60);
		Vector2 stand = Igi.Feet;
		bool chanted = false;
		bool healed = await WaitUntil(() => { chanted |= Igi.Chanting; return Igi.Heals >= 2; }, 300);
		Check(shown && Igi.Current == Companion.Mode.Healing && stand.DistanceTo(Igi.BossStand) < 1f && StandsSafely(),
			$"Boss 开战：伊吉在站位 {Igi.BossStand} 淡入，站在地上（{Where}）");
		Check(healed && chanted && stats.Health == Mathf.Min(stats.MaxHealth, hurt + 2 * Igi.HealAmount),
			$"伊吉隔一段时间吟唱一次，唱完给主角回血（{hurt} → {stats.Health}，回了 {Igi.Heals} 次）");
		Events.Instance.EmitSignal(Events.SignalName.BossDefeated, (StringName)"test_boss", Vector2.Zero);
		bool gone = await WaitUntil(() => Igi.Alpha <= 0f, 60);
		int after = Igi.Heals;
		await Frames(90);
		Check(gone && Igi.Current == Companion.Mode.Off && Igi.Heals == after && EffectOwner == null,
			$"Boss 倒下：伊吉淡出，不再回血（淡出 {gone}，回血 {after} → {Igi.Heals}，效果归 {OwnerName(EffectOwner)}，{Where}）");
		Igi.HealInterval = 12f;
		Igi.ChantTime = 2f;
	}
}
