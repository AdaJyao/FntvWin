using System.Windows;
using System.Windows.Media;
using FntvWin.Core;
using Microsoft.Win32;

namespace FntvWin.App;

/// <summary>BatteryHub 色板（12 语义字段：back/surf/tile/stroke/muted/light/deep/control/hot/charge/tints/glow）。</summary>
public sealed record Palette(
    string Id, string Name, bool Dark,
    string Back, string Surf, string Tile, string Stroke, string Muted, string Light,
    string Deep, string Control, string Hot, string Charge, string[] Tints, double Glow);

/// <summary>
/// BatteryHub 设计系统主题：28 套色板（14 暗 + 14 亮），默认暗色 Onyx / 亮色 Pearl。
/// 主题模式 system/dark/light；运行时把语义字段映射为 Brush 资源，XAML 用 DynamicResource 引用，切换即生效。
/// </summary>
public static class ThemeManager
{
    public static readonly Palette[] Palettes =
    {
        // ── 14 套暗色 ──
        new("blackvanilla", "Black Vanilla", true, "#090908", "#141412", "#191916", "#35342e", "#bdb8a9", "#fff9e9", "", "#2a2924", "#ffe4a9", "#a6d6cc", new[] { "#ffe4a9", "#a6d6cc" }, 0.15),
        new("umber", "Umber", true, "#1c1b19", "#242321", "#282724", "#383734", "#b3ada5", "#faf8f4", "", "#33322f", "#efc48e", "#82d8dd", new[] { "#efc48e", "#82d8dd" }, 0.15),
        new("graphite", "Graphite", true, "#15181a", "#1d2123", "#222729", "#33393b", "#acb6b9", "#f5f8f8", "", "#2d3335", "#9ddcbe", "#89baff", new[] { "#9ddcbe", "#89baff" }, 0.15),
        new("onyx", "Onyx", true, "#090909", "#111111", "#151515", "#2b2b2b", "#a9a9a9", "#f7f7f7", "", "#242424", "#e8e8e8", "#9eb5cf", new[] { "#e8e8e8", "#9eb5cf" }, 0.15),
        new("slate", "Slate", true, "#181a22", "#20232e", "#242735", "#353949", "#b0b6ca", "#f5f6ff", "", "#303446", "#b8bcff", "#79dbcb", new[] { "#b8bcff", "#79dbcb" }, 0.15),
        new("pine", "Pine", true, "#101a16", "#17251e", "#1b2c23", "#2f4639", "#a8bdaf", "#f1f9f0", "", "#263d2f", "#b3da8c", "#f0c280", new[] { "#b3da8c", "#f0c280" }, 0.15),
        new("ocean", "Ocean", true, "#0c1726", "#132238", "#16283f", "#283e57", "#a7bfd7", "#eff8ff", "", "#203953", "#7aceff", "#73edc4", new[] { "#7aceff", "#73edc4" }, 0.15),
        new("plum", "Plum", true, "#211723", "#2b1f30", "#322438", "#4a3451", "#c7b0ce", "#fcf3fe", "", "#412f48", "#e4acff", "#f4cf8a", new[] { "#e4acff", "#f4cf8a" }, 0.15),
        new("ember", "Ember", true, "#201512", "#2b1e19", "#32221d", "#4d332b", "#c9b0a7", "#fff7f2", "", "#412c25", "#ffab7d", "#f7d485", new[] { "#ffab7d", "#f7d485" }, 0.15),
        new("neon", "Neon", true, "#111118", "#10132b", "#111532", "#2c3050", "#b1badb", "#f8f8ff", "", "#252a4b", "#8c9aff", "#82d8dd", new[] { "#8c9aff", "#82d8dd" }, 0.15),
        new("aurora", "Aurora", true, "#0b141e", "#111f2c", "#152433", "#263c4d", "#abc2d0", "#f3faff", "", "#21394c", "#66e3c3", "#f9cb7a", new[] { "#66e3c3", "#f9cb7a" }, 0.15),
        new("sunset", "Sunset", true, "#201723", "#2d1f2e", "#322233", "#50364c", "#c7b0c6", "#fff4fa", "", "#422d41", "#ffaa79", "#7cebd5", new[] { "#ffaa79", "#7cebd5" }, 0.15),
        new("volt", "Volt", true, "#10120f", "#191c16", "#1d201a", "#343a2d", "#b4bcac", "#f5faed", "", "#2b3024", "#c5fc55", "#ffa878", new[] { "#c5fc55", "#ffa878" }, 0.15),
        new("gray", "Gray", true, "#26272a", "#2f3033", "#35363a", "#4a4c51", "#bfc1c6", "#f5f5f6", "", "#414348", "#c9cdd4", "#8fc1e8", new[] { "#c9cdd4", "#8fc1e8" }, 0.15),
        // ── 14 套亮色 ──
        new("pearl", "Pearl", false, "#e9eef5", "#ffffff", "#ffffff", "#d3dce8", "#52647c", "#16283d", "", "#e8eff8", "#214fae", "#00765c", new[] { "#214fae", "#00765c" }, 0.15),
        new("linen", "Linen", false, "#eee9df", "#fffdf9", "#fffcfa", "#ddd4c4", "#6a5e50", "#30281e", "", "#eee6d7", "#884315", "#25647a", new[] { "#884315", "#25647a" }, 0.15),
        new("sage", "Sage", false, "#e4ece6", "#fcfffc", "#f9fdf9", "#cdded2", "#4b6657", "#142d20", "", "#e2eee4", "#136146", "#88511d", new[] { "#136146", "#88511d" }, 0.15),
        new("lilac", "Lilac", false, "#edeaf5", "#fefcff", "#fdfbff", "#ddd6ec", "#605675", "#2b2140", "", "#ebe6f7", "#633aa4", "#096b78", new[] { "#633aa4", "#096b78" }, 0.15),
        new("snow", "Snow", false, "#e9eaec", "#ffffff", "#fdfdfd", "#d5d7db", "#555963", "#191b20", "", "#e7e8eb", "#25282f", "#34678c", new[] { "#25282f", "#34678c" }, 0.15),
        new("vanilla", "Vanilla", false, "#f4ecd8", "#fffdf7", "#fffbf0", "#e6d8b8", "#695b42", "#312819", "", "#f1e7cd", "#805306", "#486276", new[] { "#805306", "#486276" }, 0.15),
        new("sakura", "Sakura", false, "#f6e5ec", "#fffbfd", "#fff7fa", "#ebd1dd", "#785265", "#401c30", "", "#f6e2eb", "#a12764", "#14696c", new[] { "#a12764", "#14696c" }, 0.15),
        new("lagoon", "Lagoon", false, "#dbeeed", "#f9fffe", "#f3fcfb", "#bcdeda", "#3b6260", "#102e31", "", "#d9eeeb", "#006264", "#7b4499", new[] { "#006264", "#7b4499" }, 0.15),
        new("apricot", "Apricot", false, "#fae6da", "#fffbf8", "#fff7f0", "#eecfbc", "#745344", "#3f231b", "", "#f8e1d3", "#a14018", "#27638c", new[] { "#a14018", "#27638c" }, 0.15),
        new("matcha", "Matcha", false, "#e7edd8", "#fdfff7", "#f8fceb", "#d3dfb8", "#56623d", "#273018", "", "#e5edcf", "#49640b", "#844357", new[] { "#49640b", "#844357" }, 0.15),
        new("glacier", "Glacier", false, "#dcecf6", "#fbfdff", "#f4faff", "#c3daed", "#425d75", "#142f45", "", "#ddecf7", "#055881", "#805296", new[] { "#055881", "#805296" }, 0.15),
        new("cherry", "Cherry", false, "#f1e5e3", "#fffdfc", "#fff9f8", "#e7cecb", "#735252", "#391f24", "", "#f2dfdd", "#971f34", "#095f77", new[] { "#971f34", "#095f77" }, 0.15),
        new("prism", "Prism", false, "#e8eaf7", "#fefeff", "#fdfdff", "#d6d9ed", "#525875", "#202544", "", "#e6e8f7", "#4840a9", "#087061", new[] { "#4840a9", "#087061" }, 0.15),
        new("silver", "Silver", false, "#cfd2d6", "#e4e6e9", "#eaecef", "#bfc4cb", "#363c45", "#15181d", "", "#d5d9de", "#2f3a4a", "#1d5c7e", new[] { "#2f3a4a", "#1d5c7e" }, 0.15),
    };

    public static Palette Current { get; private set; } = Get("onyx");
    public static bool IsDark => Current.Dark;
    public static bool EffectiveLight { get; private set; }
    public static IReadOnlyList<Palette> DarkPalettes { get; } = Palettes.Where(p => p.Dark).ToList();
    public static IReadOnlyList<Palette> LightPalettes { get; } = Palettes.Where(p => !p.Dark).ToList();

    public static Palette Get(string? id)
    {
        foreach (var t in Palettes)
            if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) return t;
        return Get("onyx");
    }

    public static bool IsSystemLight()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (k?.GetValue("AppsUseLightTheme") is int v) return v != 0;
        }
        catch { }
        return false;
    }

    /// <summary>按设置解析主题模式与色板并应用。</summary>
    public static void ApplyFromSettings(AppSettings s)
    {
        bool light = s.ThemeMode switch
        {
            "light" => true,
            "dark" => false,
            _ => IsSystemLight(),
        };
        EffectiveLight = light;
        string id = light ? s.ThemeLight : s.ThemeDark;
        var t = Get(id);
        if (t.Dark == light) t = Get(light ? "pearl" : "onyx"); // 亮/暗不混用
        Current = t;
        ApplyPalette(t);
    }

    public static void Apply(string? id)
    {
        var t = Get(id);
        EffectiveLight = !t.Dark;
        Current = t;
        ApplyPalette(t);
    }

    private static void ApplyPalette(Palette p)
    {
        var r = Application.Current.Resources;
        var back = Parse(p.Back);
        var surf = Parse(p.Surf);
        var tile = Parse(p.Tile);
        var stroke = Parse(p.Stroke);
        var muted = Parse(p.Muted);
        var light = Parse(p.Light);
        var hot = Parse(p.Hot);
        var charge = Parse(p.Charge);
        var control = Parse(p.Control);
        // deep：暗色下沉到黑，亮色提亮到白（BatteryHub 亮色未给 deep 原值）
        var deepC = p.Dark ? Mix(back, Colors.Black, 0.35) : Mix(back, Colors.White, 0.55);
        var deep = deepC;
        var danger = Parse(p.Dark ? "#E07A7A" : "#B42318");

        // 旧键名（保持 XAML 兼容）→ BatteryHub 语义
        Set(r, "WindowBg", back);
        Set(r, "PanelBg", surf);
        Set(r, "CardBg", surf);
        Set(r, "CardHoverBg", tile);
        Set(r, "BorderDim", stroke);
        Set(r, "TextPrimary", light);
        Set(r, "TextSecondary", muted);
        Set(r, "Accent", hot);
        Set(r, "AccentHover", Mix(hot, Colors.White, 0.14));
        Set(r, "AccentPressed", Mix(hot, back, 0.18));
        // 强调色上的文字：在纯黑/纯白中选对比度更高者（浅粉/浅紫/亮蓝等 hot 上白字会看不清）
        var hotDark = Parse("#0B0B0B");
        Set(r, "AccentForeground", Contrast(hot, hotDark) >= Contrast(hot, Colors.White) ? hotDark : Colors.White);
        Set(r, "InputBg", deep);
        Set(r, "InputBorder", stroke);
        Set(r, "TopBarBg", back);
        Set(r, "NavHoverBg", tile);
        Set(r, "ButtonBg", control);
        Set(r, "ButtonBgHover", Mix(control, light, 0.08));
        Set(r, "ButtonBgPressed", Mix(control, back, 0.25));
        Set(r, "Subtle", tile);
        Set(r, "Danger", danger);
        Set(r, "Success", charge);
        Set(r, "BadgeBg", Alpha(back, 0xCC));
        Set(r, "ScrollThumb", Alpha(muted, 0x55));
        Set(r, "ScrollThumbHover", Alpha(muted, 0x99));

        // BatteryHub 语义键
        Set(r, "Back", back);
        Set(r, "Surf", surf);
        Set(r, "Tile", tile);
        Set(r, "Stroke", stroke);
        Set(r, "Muted", muted);
        Set(r, "Light", light);
        Set(r, "Deep", deep);
        Set(r, "Control", control);
        Set(r, "Hot", hot);
        Set(r, "Charge", charge);
        Set(r, "HotSoft", Alpha(hot, 0x24));
        Set(r, "ChargeSoft", Alpha(charge, 0x26));
        Set(r, "DangerSoft", Alpha(danger, 0x24));
        Set(r, "ScrollTrack", Colors.Transparent);

        // 播放器控件层：媒体叠加在视频上，固定使用 Onyx 深色底以保证可读性（主题仅提供强调色）
        Set(r, "PlayerPanelBg", Parse("#F2111111"));
        Set(r, "PlayerStroke", Parse("#33FFFFFF"));
        Set(r, "PlayerHover", Parse("#26FFFFFF"));
        Set(r, "PlayerPillBg", Parse("#26FFFFFF"));
        Set(r, "PlayerPillHover", Parse("#40FFFFFF"));
        Set(r, "PlayerPillPressed", Parse("#59FFFFFF"));
        Set(r, "PlayerText", Parse("#F7F7F7"));
        Set(r, "PlayerMuted", Parse("#A9A9A9"));

        // 详情页 Hero 渐变：顶部透明 → 底部窗口底色
        var hero = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        hero.GradientStops.Add(new GradientStop(Color.FromArgb(0, back.R, back.G, back.B), 0.0));
        hero.GradientStops.Add(new GradientStop(Color.FromArgb(70, back.R, back.G, back.B), 0.42));
        hero.GradientStops.Add(new GradientStop(Color.FromArgb(205, back.R, back.G, back.B), 0.8));
        hero.GradientStops.Add(new GradientStop(Color.FromArgb(255, back.R, back.G, back.B), 1.0));
        hero.Freeze();
        r["HeroGradient"] = hero;

        // 登录页背景：窗口底色 → 混入 10% 强调色（克制）
        var blended = Mix(back, hot, 0.10);
        var login = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        login.GradientStops.Add(new GradientStop(back, 0.0));
        login.GradientStops.Add(new GradientStop(blended, 1.0));
        login.Freeze();
        r["LoginBackdrop"] = login;

        WindowChrome.RefreshAll();
    }

    private static void Set(ResourceDictionary r, string key, Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        r[key] = b;
    }

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb(
            (byte)Math.Round(a.A + (b.A - a.A) * t),
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    private static Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    private static double RelLuminance(Color c)
    {
        static double F(byte v)
        {
            double x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B);
    }

    /// <summary>WCAG 对比度。</summary>
    private static double Contrast(Color a, Color b)
    {
        double la = RelLuminance(a), lb = RelLuminance(b);
        double hi = Math.Max(la, lb), lo = Math.Min(la, lb);
        return (hi + 0.05) / (lo + 0.05);
    }
}
