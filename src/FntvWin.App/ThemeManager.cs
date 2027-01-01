using System.Windows;
using System.Windows.Media;

namespace FntvWin.App;

public sealed record ThemeDef(
    string Id, string Name, bool Dark,
    string WindowBg, string PanelBg, string CardBg, string CardHoverBg, string BorderDim,
    string TextPrimary, string TextSecondary,
    string Accent, string AccentHover, string AccentPressed, string AccentForeground,
    string InputBg, string InputBorder, string TopBarBg, string NavHoverBg,
    string ButtonBg, string ButtonBgHover, string ButtonBgPressed, string Subtle,
    string Danger, string Success, string BadgeBg);

/// <summary>
/// 运行时主题：主题色板 → Application.Resources 的 Brush 资源；XAML 通过 DynamicResource 引用，切换即生效。
/// </summary>
public static class ThemeManager
{
    public static readonly ThemeDef[] Themes =
    {
        new("midnight", "午夜蓝", true,
            "#0B1020", "#101830", "#16213C", "#1C2A4A", "#223055",
            "#E9EFFA", "#93A5C4",
            "#4C8DFF", "#6BA2FF", "#3577E8", "#FFFFFF",
            "#0B1428", "#2A3A5C", "#0D1730", "#1A2947",
            "#1B2944", "#263A60", "#14223C", "#1B2740",
            "#F87171", "#34D399", "#CC0B1020"),
        new("obsidian", "曜石黑", true,
            "#0E1116", "#141A23", "#1A2230", "#212C3D", "#26303F",
            "#E8EAED", "#98A2B3",
            "#3B82F6", "#5B97FF", "#2F6FE0", "#FFFFFF",
            "#0F141B", "#2A3342", "#11161E", "#1D2635",
            "#1E2733", "#2A3648", "#161D27", "#1C2533",
            "#F87171", "#34D399", "#CC0E1116"),
        new("mocha", "暖咖", true,
            "#17120F", "#201915", "#2A211C", "#352A24", "#3E322B",
            "#F4EAE1", "#BCAA9C",
            "#E0844A", "#F09A64", "#C96F39", "#1B0F08",
            "#1C1411", "#48392F", "#1D1613", "#352A23",
            "#33281F", "#46382F", "#2A201B", "#31261F",
            "#F87171", "#5ED3A2", "#CC17120F"),
        new("aurora", "极光", true,
            "#071417", "#0C1E23", "#12292F", "#193840", "#1F424C",
            "#E6F7F8", "#8CB4B9",
            "#2DD4BF", "#5EEAD4", "#14B8A6", "#04211E",
            "#08191D", "#234A54", "#0A1A1F", "#16353D",
            "#16343C", "#214B55", "#10333B", "#143139",
            "#FB7185", "#34D399", "#CC071417"),
        new("light", "晨光白", false,
            "#F4F6FB", "#FFFFFF", "#FFFFFF", "#EEF3FF", "#E2E8F2",
            "#182033", "#5F6C85",
            "#2F6BFF", "#4C82FF", "#245AD6", "#FFFFFF",
            "#FFFFFF", "#CBD5E1", "#FFFFFF", "#EDF3FF",
            "#E7EEF9", "#D9E3F4", "#C9D5E8", "#F1F5FB",
            "#DC2626", "#059669", "#CC182033"),
    };

    public static ThemeDef Current { get; private set; } = Themes[0];
    public static bool IsDark => Current.Dark;

    public static ThemeDef Get(string? id)
    {
        foreach (var t in Themes)
            if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) return t;
        return Themes[0];
    }

    public static void Apply(string? id)
    {
        Current = Get(id);
        var r = Application.Current.Resources;
        SetBrush(r, "WindowBg", Current.WindowBg);
        SetBrush(r, "PanelBg", Current.PanelBg);
        SetBrush(r, "CardBg", Current.CardBg);
        SetBrush(r, "CardHoverBg", Current.CardHoverBg);
        SetBrush(r, "BorderDim", Current.BorderDim);
        SetBrush(r, "TextPrimary", Current.TextPrimary);
        SetBrush(r, "TextSecondary", Current.TextSecondary);
        SetBrush(r, "Accent", Current.Accent);
        SetBrush(r, "AccentHover", Current.AccentHover);
        SetBrush(r, "AccentPressed", Current.AccentPressed);
        SetBrush(r, "AccentForeground", Current.AccentForeground);
        SetBrush(r, "InputBg", Current.InputBg);
        SetBrush(r, "InputBorder", Current.InputBorder);
        SetBrush(r, "TopBarBg", Current.TopBarBg);
        SetBrush(r, "NavHoverBg", Current.NavHoverBg);
        SetBrush(r, "ButtonBg", Current.ButtonBg);
        SetBrush(r, "ButtonBgHover", Current.ButtonBgHover);
        SetBrush(r, "ButtonBgPressed", Current.ButtonBgPressed);
        SetBrush(r, "Subtle", Current.Subtle);
        SetBrush(r, "Danger", Current.Danger);
        SetBrush(r, "Success", Current.Success);
        SetBrush(r, "BadgeBg", Current.BadgeBg);
        // 滚动条滑块：由次级文字色加透明度派生
        var sc = Parse(Current.TextSecondary);
        r["ScrollThumb"] = new SolidColorBrush(Color.FromArgb(0x66, sc.R, sc.G, sc.B));
        r["ScrollThumbHover"] = new SolidColorBrush(Color.FromArgb(0xAA, sc.R, sc.G, sc.B));

        // 详情页 Hero 渐变：顶部透明 → 底部窗口底色
        var bg = Parse(Current.WindowBg);
        var hero = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        hero.GradientStops.Add(new GradientStop(Color.FromArgb(0, bg.R, bg.G, bg.B), 0.0));
        hero.GradientStops.Add(new GradientStop(Color.FromArgb(70, bg.R, bg.G, bg.B), 0.42));
        hero.GradientStops.Add(new GradientStop(Color.FromArgb(205, bg.R, bg.G, bg.B), 0.8));
        hero.GradientStops.Add(new GradientStop(Color.FromArgb(255, bg.R, bg.G, bg.B), 1.0));
        hero.Freeze();
        r["HeroGradient"] = hero;

        // 登录页背景：窗口底色 → 混入 22% 主题色
        var accent = Parse(Current.Accent);
        var blended = Color.FromRgb(
            (byte)(bg.R + (accent.R - bg.R) * 0.22),
            (byte)(bg.G + (accent.G - bg.G) * 0.22),
            (byte)(bg.B + (accent.B - bg.B) * 0.22));
        var login = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        login.GradientStops.Add(new GradientStop(bg, 0.0));
        login.GradientStops.Add(new GradientStop(blended, 1.0));
        login.Freeze();
        r["LoginBackdrop"] = login;

        WindowChrome.RefreshAll();
    }

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static void SetBrush(ResourceDictionary r, string key, string hex)
    {
        r[key] = new SolidColorBrush(Parse(hex));
    }
}
