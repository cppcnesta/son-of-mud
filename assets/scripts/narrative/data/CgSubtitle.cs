using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Godot;
using SonOfMud.Core;

namespace SonOfMud.Narrative.Data;

/// <summary>
/// 动画 CG 里的一句字幕：谁说的（旁白留「旁白」）、说什么、在总时间轴上第几秒出现、第几秒消失。
/// 文字里可以加注音：{命运|石板} 显示成「命运」，在它正上方用小字注「石板」（像日文的振假名）。
/// </summary>
[GlobalClass]
public partial class CgSubtitle : KeptResource
{
    public const string Narrator = "旁白";

    /// <summary>注音写法：{被注的字|注音}。</summary>
    public static readonly Regex RubyMark = new(@"\{([^{}|]+)\|([^{}|]+)\}");

    [Export] public string Speaker { get; set; } = Narrator;
    [Export(PropertyHint.MultilineText)] public string Text { get; set; } = "";
    [Export] public float Start { get; set; }
    [Export] public float End { get; set; }

    public bool IsNarration => string.IsNullOrEmpty(Speaker) || Speaker == Narrator;

    /// <summary>屏幕上显示的文字（去掉注音标记，只留被注的字）。</summary>
    public string PlainText => Parse(Text, null);

    /// <summary>每个注音：被注的字在 PlainText 里从第几个字符开始、有几个字符、注的是什么。</summary>
    public List<(int Start, int Length, string Ruby)> Rubies
    {
        get
        {
            var list = new List<(int, int, string)>();
            Parse(Text, list);
            return list;
        }
    }

    private static string Parse(string text, List<(int, int, string)> rubies)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder();
        int last = 0;
        foreach (Match m in RubyMark.Matches(text))
        {
            sb.Append(text, last, m.Index - last);
            rubies?.Add((sb.Length, m.Groups[1].Length, m.Groups[2].Value));
            sb.Append(m.Groups[1].Value);
            last = m.Index + m.Length;
        }
        sb.Append(text, last, text.Length - last);
        return sb.ToString();
    }
}
