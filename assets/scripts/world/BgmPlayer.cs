using Godot;
using SonOfMud.Core;

namespace SonOfMud.World;

/// <summary>
/// 放 BGM（main_game.tscn 里的 Music 节点）。平时按地图放：收到 RoomEntered 时看房间在哪个地图（<see cref="BgmTable"/> 里查曲子）：
/// - 还是同一首曲子：不动，接着循环，换房间不会从头放；
/// - 换了曲子：正在放的淡出，新曲子淡入（两条播放器交叉淡入淡出）；新地图没有曲子就只淡出，变安静。
/// 临时曲子（<see cref="MusicCue"/>）盖在地图曲子上面：
/// - CG 配乐：CG 层显示一张填了 Music 的 CG 时换过去，[CG 无] 关掉 CG 时回到地图曲子；连着的两张 CG 用同一首时接着放，不从头。
/// - Boss 战曲：BossEncounterStarted 时按 Boss 编号在 <see cref="BgmTable.BossTracks"/> 里查，有就换过去；
///   BossDefeated 或换房间（包括死了重生）时回到地图曲子。表里没有的 Boss（守坑人、龙蛇）不换曲子。
/// 临时曲子放着时换房间只记下地图，不换曲子（CG 配乐）；不循环的 CG 配乐放完就安静，直到 CG 关掉。
/// 暂停（菜单、地图、收集页、剧情）时照常放（ProcessMode = Always）。
/// </summary>
[GlobalClass]
public partial class BgmPlayer : Node
{
    [Export] public BgmTable Table { get; set; }

    /// <summary>现在（或正在淡入的）地图曲子所属的区域；没有音乐或者在放临时曲子时是空字符串。</summary>
    public string CurrentRegion { get; private set; } = "";
    /// <summary>主角现在所在的地图（放临时曲子时也跟着记）。</summary>
    public string Region { get; private set; } = "";
    /// <summary>现在（或正在淡入的）曲子；没有音乐时是 null。</summary>
    public AudioStream CurrentStream { get; private set; }
    /// <summary>现在盖着的临时曲子是哪一类（MusicCue.Cg / MusicCue.Boss）；没有是空字符串。</summary>
    public string CueKind { get; private set; } = "";
    /// <summary>从头开始放过几次曲子（测试用：同一首曲子接着放时不会增加）。</summary>
    public int StartCount { get; private set; }

    private AudioStreamPlayer _a, _b, _active;
    private Tween _tween;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Table ??= GD.Load<BgmTable>(BgmTable.DefaultPath);
        _a = MakePlayer("A");
        _b = MakePlayer("B");
    }

    private AudioStreamPlayer MakePlayer(string name)
    {
        var player = GetNodeOrNull<AudioStreamPlayer>(name) ?? new AudioStreamPlayer { Name = name };
        player.ProcessMode = ProcessModeEnum.Always;
        player.Bus = AudioSettings.MusicBus;   // 音量跟着设置里的「音乐」走
        if (player.GetParent() == null) AddChild(player);
        return player;
    }

    public override void _EnterTree()
    {
        if (Events.Instance != null)
        {
            Events.Instance.RoomEntered += OnRoomEntered;
            Events.Instance.BossEncounterStarted += OnBossStarted;
            Events.Instance.BossDefeated += OnBossDefeated;
        }
        MusicCue.Requested += PlayCue;
        MusicCue.Released += EndCue;
    }

    public override void _ExitTree()
    {
        if (Events.Instance != null)
        {
            Events.Instance.RoomEntered -= OnRoomEntered;
            Events.Instance.BossEncounterStarted -= OnBossStarted;
            Events.Instance.BossDefeated -= OnBossDefeated;
        }
        MusicCue.Requested -= PlayCue;
        MusicCue.Released -= EndCue;
    }

    private void OnRoomEntered(string roomId)
    {
        if (CueKind == MusicCue.Boss) CueKind = "";   // 离开 / 重进 Boss 房间（包括死了重生）：Boss 战曲结束
        PlayRegion(RegionOf(roomId));
    }

    private void OnBossStarted(StringName bossId, string displayName, int maxHp)
    {
        AudioStream stream = Table?.BossStreamFor(bossId);
        if (stream != null) PlayCue(stream, MusicCue.Boss);
    }

    private void OnBossDefeated(StringName bossId, Vector2 position) => EndCue(MusicCue.Boss);

    /// <summary>房间编号下划线前面那段（S1_03 → S1）。</summary>
    public static string RegionOf(string roomId)
    {
        int at = roomId?.IndexOf('_') ?? -1;
        return at > 0 ? roomId[..at] : roomId ?? "";
    }

    /// <summary>记下主角在这个地图；没有临时曲子时切到这个地图的曲子（和现在放的是同一首就什么都不做）。</summary>
    public void PlayRegion(string region)
    {
        Region = region ?? "";
        if (CueKind != "") return;
        AudioStream stream = Table?.StreamFor(Region);
        CurrentRegion = stream == null ? "" : Region;
        SwitchTo(stream, false);
    }

    /// <summary>换成临时曲子（CG 配乐 / Boss 战曲）。</summary>
    public void PlayCue(AudioStream stream, string kind)
    {
        if (stream == null) return;
        bool sameCue = CueKind != "" && stream == CurrentStream;
        CueKind = string.IsNullOrEmpty(kind) ? MusicCue.Cg : kind;
        CurrentRegion = "";
        SwitchTo(stream, sameCue);
    }

    /// <summary>这一类临时曲子结束：回到地图曲子。现在盖着的不是这一类就不动。</summary>
    public void EndCue(string kind)
    {
        if (CueKind == "" || CueKind != kind) return;
        CueKind = "";
        PlayRegion(Region);
    }

    /// <param name="keep">同一首临时曲子接着用（比如 CG7、CG8 共用一首）：放完了也不重放。</param>
    private void SwitchTo(AudioStream stream, bool keep)
    {
        if (stream == CurrentStream && (stream == null || keep || _active is { Playing: true })) return;
        CurrentStream = stream;
        float fade = Mathf.Max(Table?.FadeSeconds ?? 0f, 0.01f);
        float volume = Table?.VolumeDb ?? 0f;
        AudioStreamPlayer old = _active;
        _tween?.Kill();
        _tween = CreateTween().SetParallel();
        if (old != null && old.Playing)
            _tween.TweenProperty(old, "volume_db", -60f, fade);
        if (stream != null)
        {
            AudioStreamPlayer next = old == _a ? _b : _a;
            next.Stream = stream;
            next.VolumeDb = -60f;
            next.Play();
            StartCount++;
            _tween.TweenProperty(next, "volume_db", volume, fade);
            _active = next;
        }
        else _active = null;
        if (old != null)
            _tween.Chain().TweenCallback(Callable.From(() => { if (old != _active) old.Stop(); }));
    }

    /// <summary>正在放（没有在淡出）的那条播放器上的曲子。</summary>
    public bool IsPlaying(AudioStream stream) => _active != null && _active.Playing && _active.Stream == stream;
}
