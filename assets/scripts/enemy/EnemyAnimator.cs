using System.Collections.Generic;
using Godot;
using SonOfMud.Core;
using SonOfMud.Enemy.States;

namespace SonOfMud.Enemy;

/// <summary>
/// 敌人美术图按命名自动载入并按状态播放（规则同主角的 PlayerAnimator）。
/// - 图放在 ArtDirectory（assets/art/enemy）下。动作名由当前状态的 AnimName 给出；文件名先按 Data.ArtNames 里的美术名找
///   spr_enemy_&lt;Kind&gt;_&lt;美术名&gt;.png（如祈祷泥人待机 = pray，死亡 = death），没有再找 spr_enemy_&lt;Kind&gt;_&lt;动作名&gt;.png。
/// - 文件名可以写行列数（例如 spr_enemy_devout_idle_6x5.png）：按行列平均切，格子不要求正方形、不要求整数宽，
///   每帧补边到同样大小（见 SpriteStrip）。不写行列数的按标准格子切：格子边长 = ArtCanvas × 4（普通敌人 512，守坑人 1024），
///   图比一格小就整张当 1 帧，宽高不是格子整数倍就丢掉多出来的部分，都给警告（照样显示）。两种都从左到右、从上到下，整格透明的跳过。
/// - 固定比例显示：源图 4 像素 = 游戏 1 像素；每帧底边中点对齐脚底（敌人原点）。
/// - 敌人的图画**朝左**（主角相反，画朝右）：Facing &gt; 0（朝右）时水平翻转。
/// - 不循环的动作拉伸到状态的 AnimDuration（读实际 FPS 和各帧相对时长，见 SpriteStrip.SpeedScaleFor）。
/// - 当前动作没有图：Sprite 隐藏，敌人本体照旧画色块（以及攻击红框、蝎尾预警）；有图：本体什么都不画。
/// - 状态颜色（前摇偏黄、守坑人僵直等）染在 Sprite 的 Modulate 上；守坑人变身闪白用一个小着色器。
/// - 显示节点：优先用敌人场景里名为 Sprite 的 AnimatedSprite2D，没有才新建一个。
///   Sprite 上已经手动填了 SpriteFrames 就原样使用（动画名用动作名），不再按命名生成。
/// </summary>
[GlobalClass]
public partial class EnemyAnimator : Node
{
    public const string DefaultArtDirectory = "res://assets/art/enemy";
    public const string SpriteName = "Sprite";
    public const float BaseFps = 12f;
    /// <summary>源图像素 ÷ 游戏像素（和主角一样）：源图标准帧边长 = ArtCanvas × 它。</summary>
    public const float SourceScale = SpriteStrip.SourceScale;

    /// <summary>会去找美术图的全部动作 → 是否循环（普通敌人 9 个 + 守坑人 10 个 + 最终 Boss 11 个；守坑人「已击败」时节点隐藏，不需要图）。</summary>
    public static readonly IReadOnlyDictionary<string, bool> Actions = new Dictionary<string, bool>
    {
        ["idle"] = true, ["patrol"] = true, ["chase"] = true,
        ["attack_windup"] = false, ["attack_active"] = false, ["attack_recover"] = false,
        ["hurt"] = false, ["flee"] = true, ["dead"] = false,
        ["dormant"] = true, ["transform"] = false, ["approach"] = true,
        ["sweep_windup"] = false, ["sweep_strike"] = false, ["sweep_recover"] = false,
        ["tail_aim"] = true, ["tail_strike"] = false, ["tail_recover"] = false,
        ["staggered"] = true,
        // 最终 Boss（塔姆图 / 伊姆杜，动画命名清单第三节）
        ["rise"] = false, ["embrace_windup"] = false, ["embrace"] = false, ["embrace_hold"] = true, ["embrace_recover"] = false,
        ["swipe_windup"] = false, ["swipe"] = false, ["swipe_recover"] = false, ["split"] = false, ["summon"] = false, ["defeat"] = false,
        // 龙蛇泥人：啃咬（缩头 → 扑咬 → 收口）；横扫、等待、逼近和守坑人同名
        ["bite_windup"] = false, ["bite_strike"] = false, ["bite_recover"] = false,
    };

    private const string FlashShaderCode = @"shader_type canvas_item;
uniform float flash = 0.0;
void fragment() {
	COLOR.rgb = mix(COLOR.rgb, vec3(1.0), flash);
}";
    private static Shader _flashShader;
    /// <summary>已经警告过尺寸不对的图（同一张图只警告一次，不然每个摆放的敌人都报一遍）。</summary>
    private static readonly HashSet<string> SizeWarned = new();
    /// <summary>警告过尺寸不对的图（测试用）。</summary>
    public static IReadOnlyCollection<string> WarnedSizes => SizeWarned;

    public AnimatedSprite2D Sprite { get; private set; }
    public string ArtDirectory { get; private set; } = DefaultArtDirectory;
    /// <summary>Sprite 用的是手动填的 SpriteFrames（不是按命名生成的）。</summary>
    public bool Manual { get; private set; }
    /// <summary>按命名生成的那一份（手动时为 null）。</summary>
    public SpriteFrames Generated { get; private set; }
    public string CurrentAnimation { get; private set; } = "";
    /// <summary>当前动作在播美术图（不是色块）。</summary>
    public bool CurrentIsArt { get; private set; }
    public float CurrentSpeedScale => Sprite?.SpeedScale ?? 1f;
    /// <summary>变身闪白的着色器材质（Sprite 原本没有材质时才装上）。</summary>
    public ShaderMaterial FlashMaterial { get; private set; }

    private EnemyBody _body;

    /// <summary>给敌人挂上动画组件：复用场景里的 Sprite，没有就新建；然后载入美术图。</summary>
    public static EnemyAnimator Attach(EnemyBody body)
    {
        var animator = new EnemyAnimator { Name = "Animator" };
        body.AddChild(animator);
        animator.Bind(body);
        return animator;
    }

    public void Bind(EnemyBody body)
    {
        _body = body;
        Sprite = body.GetNodeOrNull<AnimatedSprite2D>(SpriteName);
        if (Sprite == null)
        {
            Sprite = new AnimatedSprite2D { Name = SpriteName };
            body.AddChild(Sprite);
        }
        Manual = Sprite.SpriteFrames != null;
        if (Sprite.Material == null)
        {
            FlashMaterial = new ShaderMaterial { Shader = FlashShader() };
            Sprite.Material = FlashMaterial;
        }
        else if (Sprite.Material is ShaderMaterial own && HasUniform(own, "flash"))
        {
            FlashMaterial = own; // 场景里自带的着色器（守坑人的弧形压平）也带 flash，就用它闪白
        }
        if (!Manual) Rebuild();
        body.Machine?.Connect(StateMachine.SignalName.StateChanged, new Callable(this, MethodName.OnStateChanged));
        Refresh();
    }

    /// <summary>换一个美术文件夹重新载入（测试用）。手动填了 SpriteFrames 的不受影响。</summary>
    public void UseArtDirectory(string directory)
    {
        ArtDirectory = directory;
        if (Manual) return;
        Rebuild();
        Refresh();
    }

    private void Rebuild()
    {
        Generated = BuildFrames(_body?.Data?.Kind.ToString() ?? "", ArtDirectory, _body?.Data?.ArtCanvas ?? 128f, Actions.Keys, _body?.Data?.ArtNames);
        Sprite.SpriteFrames = Generated;
    }

    private void OnStateChanged(StringName from, StringName to) => Refresh();

    /// <summary>这个动作有美术图（状态按它选替补：没画的动作复用、停帧）。</summary>
    public bool HasArt(string action)
    {
        SpriteFrames frames = Sprite != null && IsInstanceValid(Sprite) ? Sprite.SpriteFrames : null;
        return frames != null && frames.HasAnimation(action) && frames.GetFrameCount(action) > 0;
    }

    public override void _Process(double delta) => UpdateLook();

    /// <summary>按当前状态选动作：有图就播（缩放、脚底对齐、拉伸到动作时长），没图就隐藏 Sprite 让本体画色块。</summary>
    public void Refresh()
    {
        if (_body == null || !IsInstanceValid(_body) || Sprite == null || !IsInstanceValid(Sprite)) return;
        var state = _body.Machine?.Current as EnemyState;
        string name = state?.AnimName ?? "";
        SpriteFrames frames = Sprite.SpriteFrames;
        // 接着播：同一段动画跨两个状态时不从头重播
        if (state is { AnimContinues: true } && name != "" && name == CurrentAnimation && CurrentIsArt && Sprite.Animation == name)
        {
            UpdateLook();
            return;
        }
        CurrentAnimation = name;
        CurrentIsArt = name != "" && frames != null && frames.HasAnimation(name) && frames.GetFrameCount(name) > 0;
        Sprite.Visible = CurrentIsArt;
        if (CurrentIsArt)
        {
            Sprite.Play(name);
            Sprite.SetFrameAndProgress(0, 0f);
            float seconds = state?.AnimDuration ?? 0f;
            Sprite.SpeedScale = seconds > 0f ? SpriteStrip.SpeedScaleFor(frames, name, seconds) : 1f;
            if (state is { AnimFreezeLast: true })
            {
                // 停帧：停在最后一帧
                Sprite.SetFrameAndProgress(frames.GetFrameCount(name) - 1, 0f);
                Sprite.Pause();
            }
            Layout(Sprite, FrameHeight(frames, name), _body.Data?.ArtScale ?? 1f, GroundFor(_body.Data, frames, name), _body.Data?.ArtStretch);
        }
        else
        {
            Sprite.Stop();
        }
        UpdateLook();
        _body.QueueRedraw();
    }

    /// <summary>每帧：朝向翻转、状态颜色、闪白。</summary>
    private void UpdateLook()
    {
        if (_body == null || !IsInstanceValid(_body) || Sprite == null || !IsInstanceValid(Sprite)) return;
        Sprite.FlipH = FlipFor(_body.ArtFacing, _body.Data?.ArtFacesRight ?? false);
        Sprite.Modulate = _body.StateTint(Colors.White);
        FlashMaterial?.SetShaderParameter("flash", _body.FlashAmount);
    }

    /// <summary>闪白着色器所有敌人共用一份；静态字段持有的 Godot 对象要在退出前放掉（见 ShutdownHooks）。</summary>
    /// <summary>材质的着色器里有没有这个 uniform。</summary>
    private static bool HasUniform(ShaderMaterial material, string name)
    {
        if (material.Shader == null) return false;
        foreach (Godot.Collections.Dictionary u in material.Shader.GetShaderUniformList())
            if (u["name"].AsString() == name) return true;
        return false;
    }

    private static Shader FlashShader()
    {
        if (_flashShader != null) return _flashShader;
        _flashShader = new Shader { Code = FlashShaderCode };
        ShutdownHooks.Register(ReleaseShared);
        return _flashShader;
    }

    private static void ReleaseShared() => _flashShader = null;

    // ---------- 共用（编辑器里的 EnemySprite 也用） ----------

    /// <summary>敌人的图画朝左，所以朝右（facing &gt; 0）时要水平翻转。</summary>
    public static bool FlipFor(float facing) => facing > 0f;

    /// <summary>图画朝右的敌人（守坑人）反过来：朝左时才翻转。</summary>
    public static bool FlipFor(float facing, bool artFacesRight) => artFacesRight ? facing < 0f : facing > 0f;

    /// <summary>
    /// 源图一帧的高度（像素），用来放脚底：取这个动作第 1 帧的贴图高度，含补边（AtlasTexture.Margin）。
    /// 按行列切的帧补边后每帧一样大，所以第 1 帧就代表整段动画。
    /// </summary>
    public static int FrameHeight(SpriteFrames frames, string animation) => SpriteStrip.FrameHeight(frames, animation);

    /// <summary>
    /// 固定比例（源图 4 像素 = 游戏 1 像素，再乘显示倍数）。脚底放在原点：
    /// contentBottom ≤ 0 时是帧底边中点；&gt; 0 时是「从帧顶往下 contentBottom 像素」那一行（见 <see cref="ContentBottom"/>）。
    /// </summary>
    public static void Layout(AnimatedSprite2D sprite, int frameHeight, float artScale = 1f, float contentBottom = 0f, Vector2? stretch = null)
    {
        if (frameHeight <= 0) return;
        float scale = (artScale > 0f ? artScale : 1f) / SourceScale;
        sprite.Centered = true;
        Vector2 s = stretch ?? Vector2.One;
        if (s.X <= 0f) s.X = 1f;
        if (s.Y <= 0f) s.Y = 1f;
        sprite.Scale = new Vector2(scale * s.X, scale * s.Y);
        float ground = contentBottom > 0f && contentBottom <= frameHeight ? contentBottom : frameHeight;
        sprite.Offset = new Vector2(0f, frameHeight * 0.5f - ground);
        sprite.Position = Vector2.Zero;
        // 带 frame_rect 的着色器（守坑人弧形压平）要知道当前帧在本地坐标的矩形：x 居中，地面在 y = 0
        if (sprite.Material is ShaderMaterial shaped && HasUniform(shaped, "frame_rect"))
        {
            Texture2D tex = sprite.SpriteFrames != null && sprite.SpriteFrames.HasAnimation(sprite.Animation) && sprite.SpriteFrames.GetFrameCount(sprite.Animation) > 0
                ? sprite.SpriteFrames.GetFrameTexture(sprite.Animation, 0) : null;
            float width = tex?.GetWidth() ?? 0f;
            shaped.SetShaderParameter("frame_rect", new Vector4(-width * 0.5f, -ground, width, frameHeight));
        }
    }

    /// <summary>
    /// 这段动画按哪一行贴地（交给 <see cref="Layout"/> 的 contentBottom）：数据的 ArtGroundLines 写了这个动作就用它，
    /// 否则 GroundToContent 时用最低的不透明像素，再否则 0（帧底边）。
    /// </summary>
    public static float GroundFor(EnemyData data, SpriteFrames frames, string animation)
    {
        if (data == null) return 0f;
        if (data.ArtGroundLines != null && data.ArtGroundLines.TryGetValue(animation, out float line) && line > 0f) return line;
        return data.GroundToContent ? ContentBottom(frames, animation) : 0f;
    }

    /// <summary>算过的「动画里最低的不透明像素」：图路径 + 区域 → 结果（同一张图只算一次）。</summary>
    private static readonly Dictionary<string, float> ContentBottomCache = new();

    /// <summary>
    /// 这段动画所有帧里最低的不透明像素，从帧顶（含补边）往下数的行数；算不出来返回 0（按帧底边贴地）。
    /// 用于数据里 GroundToContent = true 的敌人：美术每格底下的空白不一样时，让脚踩在地上。
    /// </summary>
    public static float ContentBottom(SpriteFrames frames, string animation)
    {
        if (frames == null || !frames.HasAnimation(animation)) return 0f;
        float lowest = 0f;
        var images = new Dictionary<ulong, Image>();
        for (int i = 0; i < frames.GetFrameCount(animation); i++)
        {
            Texture2D tex = frames.GetFrameTexture(animation, i);
            Texture2D atlas = tex is AtlasTexture a ? a.Atlas : tex;
            if (atlas == null) continue;
            Rect2 region = tex is AtlasTexture b ? b.Region : new Rect2(Vector2.Zero, tex.GetSize());
            float marginTop = tex is AtlasTexture m ? m.Margin.Position.Y : 0f;
            string key = $"{atlas.ResourcePath}|{atlas.GetRid()}|{region}";
            if (!ContentBottomCache.TryGetValue(key, out float bottom))
            {
                ulong id = atlas.GetInstanceId();
                if (!images.TryGetValue(id, out Image image))
                {
                    image = atlas.GetImage();
                    if (image != null && image.IsCompressed()) image.Decompress();
                    images[id] = image;
                }
                Rect2I used = image?.GetRegion(new Rect2I((Vector2I)region.Position, (Vector2I)region.Size)).GetUsedRect() ?? new Rect2I();
                bottom = used.Size.Y > 0 ? used.End.Y : 0f;
                ContentBottomCache[key] = bottom;
            }
            if (bottom > 0f) lowest = Mathf.Max(lowest, marginTop + bottom);
        }
        return lowest;
    }

    /// <summary>这个动作要找的文件名（不含目录）：先美术名，再动作名本身。</summary>
    public static IEnumerable<string> ArtFileNames(string kind, string action, IDictionary<string, string> artNames)
    {
        if (artNames != null && artNames.TryGetValue(action, out string art) && !string.IsNullOrWhiteSpace(art) && art != action)
            yield return $"spr_enemy_{kind}_{art.Trim()}.png";
        yield return $"spr_enemy_{kind}_{action}.png";
    }

    /// <summary>
    /// 按命名为 kind 生成 SpriteFrames：actions 里有图的动作才加；没有任何图时返回 null。
    /// artNames：动作名 → 美术名（文件名先按美术名找）；可以为 null。
    /// </summary>
    public static SpriteFrames BuildFrames(string kind, string directory, float canvas, IEnumerable<string> actions, IDictionary<string, string> artNames = null)
    {
        if (string.IsNullOrEmpty(kind)) return null;
        var frames = new SpriteFrames();
        if (frames.HasAnimation("default")) frames.RemoveAnimation("default");
        int cell = Mathf.RoundToInt(canvas * SourceScale);
        bool any = false;
        foreach (string action in actions)
        {
            Texture2D art = null;
            int cols = 0, rows = 0;
            foreach (string file in ArtFileNames(kind, action, artNames))
                if ((art = SpriteStrip.Find(directory, file[..^4], "敌人美术图", out cols, out rows)) != null) break;
            if (art == null) continue;
            bool loop = Actions.TryGetValue(action, out bool l) && l;
            if (cols > 0)
            {
                // 文件名写了行列数：按行列平均切（不看标准格子，也不给尺寸警告）
                if (SpriteStrip.AddEvenGrid(frames, action, art, cols, rows, loop, BaseFps)) any = true;
                continue;
            }
            if (!SpriteStrip.AddGrid(frames, action, art, cell, loop, BaseFps, "敌人美术图")) continue;
            any = true;
            if ((art.GetWidth() % cell != 0 || art.GetHeight() % cell != 0 || art.GetWidth() < cell || art.GetHeight() < cell))
                SizeWarned.Add(art.ResourcePath);
        }
        return any ? frames : null;
    }
}
