using System;
using Godot;

namespace SonOfMud.Core;

/// <summary>
/// 临时盖住地图 BGM 的曲子（CG 配乐、Boss 战曲）。剧情层、战斗层只管在这里喊一声，BGM 播放器（World.BgmPlayer）收到后换曲：
/// - <see cref="Request"/>：换成这首（和现在放的是同一首就接着放，不从头）；
/// - <see cref="Release"/>：这一类曲子结束，回到地图的曲子。只结束同一类（kind），比如 CG 关掉不会停掉 Boss 战曲。
/// 没有 BGM 播放器（比如单独跑的测试场景）时什么都不发生。
/// </summary>
public static class MusicCue
{
    public const string Cg = "cg";
    public const string Boss = "boss";

    public static event Action<AudioStream, string> Requested;
    public static event Action<string> Released;

    public static void Request(AudioStream stream, string kind)
    {
        if (stream != null) Requested?.Invoke(stream, kind);
    }

    public static void Release(string kind) => Released?.Invoke(kind);
}
