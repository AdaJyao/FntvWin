using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FntvWin.Core;

namespace FntvWin.App;

public sealed record PlaylistEntry(string Guid, string Title, string? MediaGuid = null);

public partial class MainWindow : Window
{
    private readonly App _app = (App)Application.Current;
    private const int PageSize = 60;

    private enum ViewMode { Library, Continue, Search }

    private ViewMode _mode = ViewMode.Library;
    private List<MediaDb> _dbs = new();
    private List<MediaItem> _seasons = new();
    private List<MediaItem> _episodes = new();
    private List<StreamListVideo> _versions = new();
    private readonly List<(RadioButton Btn, MediaDb Db)> _navLibs = new();
    private RadioButton? _navContinue;
    private MediaDb? _currentDb;
    private MediaItem? _detailItem;
    private PlayInfoData? _detailPlayInfo;
    private string? _selectedMediaGuid;
    private List<MediaItem> _searchAll = new();
    private int _searchShown;
    private int _page;
    private int _total;
    private bool _loading;
    private bool _authLost;
    private int _sortIndex;
    private string _sortColumn = "release_date";
    private string _sortType = "DESC";
    private bool _suppressSort;
    private bool _suppressNav;
    private string[] _libraryTypes = Array.Empty<string>();
    private readonly List<CardRefs> _cards = new();
    private double _cardImgW = 164;
    private DispatcherTimer? _resizeTimer;
    private DispatcherTimer? _windowSaveTimer;
    private bool _windowReady;
    private bool _allowClose;
    private bool _inSettings;
    private bool _prevDetail;
    private string _savedBrowseTitle = "", _savedBrowseSub = "";
    private string _detailHeaderTitle = "", _detailHeaderSub = "";
    private RadioButton? _navSettings;

    public MainWindow()
    {
        InitializeComponent();
        WindowChrome.Attach(this, rounded: true);
        ServerText.Text = _app.Settings.ServerUrl;
        AccountText.Text = _app.Settings.Username;
        FooterText.Text = $"v{UpdateService.CurrentVersionText} · 本地硬解 · 进度写回 NAS";
        RestoreWindowBounds();
        InitSettingsPage();
        _resizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        _resizeTimer.Tick += (_, _) => { _resizeTimer!.Stop(); RecalcCardSize(); };
        PosterPanel.SizeChanged += (_, _) => { _resizeTimer?.Stop(); _resizeTimer?.Start(); };
        _windowSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _windowSaveTimer.Tick += (_, _) => { _windowSaveTimer!.Stop(); SaveWindowState(); };
        SizeChanged += (_, _) => ScheduleSaveWindow();
        LocationChanged += (_, _) => ScheduleSaveWindow();
        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _windowReady = true;
        _ = CheckUpdateSilentlyAsync();
        await LoadLibrariesAsync();
    }

    // ───────────────────────── 更新提示 ─────────────────────────

    private async Task CheckUpdateSilentlyAsync()
    {
        try
        {
            var info = await UpdateService.CheckLatestAsync();
            if (info is null) return;
            _updateInfo = info;
            Dispatcher.Invoke(() =>
            {
                UpdateBtn.Content = $"发现新版本 v{info.VersionText}";
                UpdateBtn.Visibility = Visibility.Visible;
                ApplyUpdateInfoToSettings();
            });
        }
        catch { /* 网络不可用时静默忽略 */ }
    }

    private void UpdateChip_Click(object sender, RoutedEventArgs e)
    {
        ShowSettings();
    }

    // ───────────────────────── 媒体库 / 导航 ─────────────────────────

    private async Task LoadLibrariesAsync()
    {
        if (_app.Api is null) { _app.ShowLogin(); _allowClose = true; Close(); return; }
        try
        {
            SubHeaderText.Text = "正在连接 NAS…";
            var resp = await _app.Api.GetMediaDbsAsync();
            if (!resp.IsSuccess)
            {
                _dbs = new();
                BuildNav();
                SubHeaderText.Text = "";
                ShowToast("加载媒体库失败：" + resp.Msg);
                return;
            }
            _dbs = resp.Data ?? new();
            BuildNav();
            _ = ProgressFlusher.FlushAsync(_app.Api!, _app.Pending);
            if (_dbs.Count > 0) await LoadLibraryAsync(_dbs[0]);
            else await LoadContinueAsync();
            if (!string.IsNullOrEmpty(_app.AutoPlayItemGuid))
            {
                string guid = _app.AutoPlayItemGuid!;
                _app.AutoPlayItemGuid = null;
                OpenPlayer(new List<PlaylistEntry> { new(guid, "播放") }, 0, null);
            }
        }
        catch (FnAuthException ex) { HandleAuthExpired(ex.Message); }
        catch (Exception ex) { SubHeaderText.Text = ""; ShowToast("加载失败：" + ex.Message); }
    }

    private void BuildNav()
    {
        NavPanel.Children.Clear();
        _navLibs.Clear();
        _navSettings = null;

        _navContinue = MakeNavItem("继续观看", "\uE81C");
        _navContinue.Checked += async (_, _) => { if (!_suppressNav) await LoadContinueAsync(); };
        NavPanel.Children.Add(_navContinue);

        var sec = new TextBlock { Text = "媒体库", FontSize = 10, Margin = new Thickness(10, 16, 0, 8), FontWeight = FontWeights.Bold };
        sec.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        NavPanel.Children.Add(sec);

        foreach (var db in _dbs)
        {
            var d = db;
            var rb = MakeNavItem(d.Title, LibraryIcon(d));
            rb.Checked += async (_, _) => { if (!_suppressNav) await LoadLibraryAsync(d); };
            _navLibs.Add((rb, d));
            NavPanel.Children.Add(rb);
        }

        var sec2 = new TextBlock { Text = "通用", FontSize = 10, Margin = new Thickness(10, 16, 0, 8), FontWeight = FontWeights.Bold };
        sec2.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        NavPanel.Children.Add(sec2);
        _navSettings = MakeNavItem("设置", "\uE713");
        _navSettings.Checked += (_, _) => { if (!_suppressNav) ShowSettings(); };
        NavPanel.Children.Add(_navSettings);
    }

    private static string LibraryIcon(MediaDb db)
    {
        string t = db.Title ?? "";
        if (t.Contains("动漫") || t.Contains("动画")) return "\uE734";
        if (t.Contains("剧") || t.Contains("TV") || t.Contains("电视")) return "\uE7F4";
        return "\uE8B2";
    }

    private RadioButton MakeNavItem(string text, string icon)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new TextBlock
        {
            Text = icon,
            FontFamily = (FontFamily)FindResource("IconFont"),
            FontSize = 14,
            Width = 22,
            VerticalAlignment = VerticalAlignment.Center,
        });
        sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var rb = new RadioButton
        {
            Content = sp,
            Style = (Style)FindResource("NavItem"),
            GroupName = "nav",
        };
        // UIA/读屏可访问名称（内容为图标+文字 StackPanel，默认 Name 为空）
        System.Windows.Automation.AutomationProperties.SetName(rb, text);
        return rb;
    }

    private void UpdateNavChecked()
    {
        _suppressNav = true;
        try
        {
            if (_navSettings is not null) _navSettings.IsChecked = _inSettings;
            if (_navContinue is not null) _navContinue.IsChecked = _mode == ViewMode.Continue;
            bool isLib = _mode == ViewMode.Library && _currentDb is not null;
            foreach (var (btn, db) in _navLibs)
                btn.IsChecked = !_inSettings && isLib && _currentDb!.Guid == db.Guid;
        }
        finally { _suppressNav = false; }
    }

    private async Task LoadLibraryAsync(MediaDb db)
    {
        ExitSettingsUi();
        _mode = ViewMode.Library;
        _currentDb = db;
        _libraryTypes = LibraryTypes(db);
        _page = 0;
        _total = 0;
        DetailView.Visibility = Visibility.Collapsed;
        BrowseView.Visibility = Visibility.Visible;
        ClearCards();
        EmptyText.Text = "";
        LoadMoreBtn.Visibility = Visibility.Collapsed;
        HeaderText.Text = db.Title;
        SubHeaderText.Text = "";
        SortCombo.Visibility = Visibility.Visible;
        _suppressSort = true;
        SortCombo.SelectedIndex = _sortIndex;
        _suppressSort = false;
        var (c, t) = SortOf(_sortIndex);
        _sortColumn = c;
        _sortType = t;
        UpdateNavChecked();
        await LoadPageAsync(1, append: false);
    }

    private (string Column, string Type) SortOf(int index) => index switch
    {
        1 => ("vote_average", "DESC"),
        2 => ("title", "ASC"),
        _ => ("release_date", "DESC"),
    };

    /// <summary>
    /// 媒体库默认展示类型（与飞牛影视 Web 端一致）：item/list 不带 tags 会把 TV/Season/Episode 全混在一起，
    /// 必须按库类别在服务端过滤：电影库→Movie；剧集库→TV；混合库（动漫等）→ 电影 + 剧集 + 视频（不含分季/分集/目录）。
    /// </summary>
    private static string[] LibraryTypes(MediaDb db) => (db.Category ?? "").Trim().ToLowerInvariant() switch
    {
        "movie" => new[] { "Movie" },
        "tv" => new[] { "TV" },
        "mix" => new[] { "Movie", "TV", "Video" },
        _ => new[] { "Movie", "TV", "Video" },
    };

    private void SortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSort) return;
        if (_mode != ViewMode.Library || _currentDb is null) return;
        int idx = SortCombo.SelectedIndex;
        if (idx < 0) return;
        _sortIndex = idx;
        var (c, t) = SortOf(idx);
        _sortColumn = c;
        _sortType = t;
        _ = LoadPageAsync(1, append: false);
    }

    private async Task LoadPageAsync(int page, bool append)
    {
        if (_loading || _currentDb is null || _app.Api is null) return;
        _loading = true;
        SubHeaderText.Text = "加载中…";
        try
        {
            var resp = await _app.Api.GetItemsAsync(_currentDb.Guid, page, PageSize, _sortColumn, _sortType, _libraryTypes);
            if (!resp.IsSuccess || resp.Data is null)
            {
                SubHeaderText.Text = "";
                ShowToast("加载条目失败：" + resp.Msg);
                return;
            }
            var data = resp.Data;
            _total = data.Total;
            _page = page;
            if (!append) ClearCards();
            foreach (var it in data.List)
            {
                var item = it;
                string poster = item.Poster ?? item.Posters ?? "";
                PosterPanel.Children.Add(BuildCard(poster, item.Title, ItemSubText(item), () => OpenDetail(item), CardBadge(item)));
            }
            bool hasMore = PosterPanel.Children.Count < _total && data.List.Count > 0;
            LoadMoreBtn.Visibility = hasMore ? Visibility.Visible : Visibility.Collapsed;
            SubHeaderText.Text = $"{_total} 部 · 已显示 {PosterPanel.Children.Count}";
            EmptyText.Text = PosterPanel.Children.Count == 0 ? (data.Total == 0 ? "这个媒体库还没有内容" : "没有更多内容") : "";
        }
        catch (FnAuthException ex) { HandleAuthExpired(ex.Message); }
        catch (Exception ex) { ShowToast("加载条目失败：" + ex.Message); }
        finally { _loading = false; }
    }

    private async Task LoadContinueAsync()
    {
        if (_app.Api is null) return;
        ExitSettingsUi();
        _mode = ViewMode.Continue;
        _currentDb = null;
        DetailView.Visibility = Visibility.Collapsed;
        BrowseView.Visibility = Visibility.Visible;
        SortCombo.Visibility = Visibility.Collapsed;
        ClearCards();
        LoadMoreBtn.Visibility = Visibility.Collapsed;
        EmptyText.Text = "";
        HeaderText.Text = "继续观看";
        SubHeaderText.Text = "加载中…";
        UpdateNavChecked();
        try
        {
            var resp = await _app.Api.GetContinueWatchingAsync();
            if (!resp.IsSuccess || resp.Data is null)
            {
                SubHeaderText.Text = "";
                ShowToast("加载继续观看失败：" + resp.Msg);
                return;
            }
            foreach (var ci in resp.Data)
            {
                double pct = ci.Duration > 0 ? Math.Clamp((double)ci.Ts / ci.Duration, 0, 1) : 0;
                string title = string.IsNullOrWhiteSpace(ci.TvTitle) ? ci.Title : ci.TvTitle + " · " + ci.Title;
                if (ci.Type == "Episode" && ci.EpisodeNumber > 0) title += $"（第 {ci.EpisodeNumber} 集）";
                string sub = $"{FormatTime(ci.Ts)} / {(ci.Duration > 0 ? FormatTime(ci.Duration) : "?")} · {pct * 100:0}%";
                var entry = new PlaylistEntry(ci.Guid, title);
                PosterPanel.Children.Add(BuildCard(ci.Poster ?? "", title, sub,
                    () => OpenPlayer(new List<PlaylistEntry> { entry }, 0, null), null, pct));
            }
            SubHeaderText.Text = $"{resp.Data.Count} 条";
            EmptyText.Text = resp.Data.Count == 0 ? "暂无继续观看记录（播放并上报进度后这里会出现）" : "";
        }
        catch (FnAuthException ex) { HandleAuthExpired(ex.Message); }
        catch (Exception ex) { ShowToast("加载继续观看失败：" + ex.Message); }
    }

    // ───────────────────────── 搜索 ─────────────────────────

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = RunSearchAsync();
        }
    }

    private void Search_Click(object sender, RoutedEventArgs e) => _ = RunSearchAsync();

    private async Task RunSearchAsync()
    {
        string kw = (SearchBox.Text ?? "").Trim();
        if (kw.Length == 0 || _app.Api is null) return;
        ExitSettingsUi();
        _mode = ViewMode.Search;
        _currentDb = null;
        _searchAll = new();
        _searchShown = 0;
        DetailView.Visibility = Visibility.Collapsed;
        BrowseView.Visibility = Visibility.Visible;
        SortCombo.Visibility = Visibility.Collapsed;
        ClearCards();
        LoadMoreBtn.Visibility = Visibility.Collapsed;
        EmptyText.Text = "";
        HeaderText.Text = $"搜索：{kw}";
        SubHeaderText.Text = "搜索中…";
        UpdateNavChecked();
        try
        {
            var resp = await _app.Api.SearchAsync(kw);
            if (!resp.IsSuccess || resp.Data is null)
            {
                SubHeaderText.Text = "";
                ShowToast("搜索失败：" + resp.Msg);
                return;
            }
            _searchAll = resp.Data.Where(x => x.Type != "Person").ToList();
            _searchShown = 0;
            ShowNextSearchPage();
            SubHeaderText.Text = $"{_searchAll.Count} 条结果";
            EmptyText.Text = _searchAll.Count == 0 ? $"没有找到与“{kw}”相关的内容" : "";
        }
        catch (FnAuthException ex) { HandleAuthExpired(ex.Message); }
        catch (Exception ex) { SubHeaderText.Text = ""; ShowToast("搜索失败：" + ex.Message); }
    }

    private void ShowNextSearchPage()
    {
        int end = Math.Min(_searchAll.Count, _searchShown + PageSize);
        for (int i = _searchShown; i < end; i++)
        {
            var item = _searchAll[i];
            string poster = item.Poster ?? item.Posters ?? "";
            PosterPanel.Children.Add(BuildCard(poster, item.Title, ItemSubText(item), () => OpenDetail(item), CardBadge(item)));
        }
        _searchShown = end;
        LoadMoreBtn.Visibility = _searchShown < _searchAll.Count ? Visibility.Visible : Visibility.Collapsed;
        if (_searchAll.Count > 0) SubHeaderText.Text = $"{_searchAll.Count} 条结果 · 已显示 {_searchShown}";
    }

    // ───────────────────────── 卡片 ─────────────────────────

    private sealed class CardRefs
    {
        public Border ImageBorder = null!;
        public Image Img = null!;
        public StackPanel Panel = null!;
        public Border? ProgressBar;
        public double Progress;
    }

    private void ClearCards()
    {
        _cards.Clear();
        PosterPanel.Children.Clear();
    }

    /// <summary>按 PosterPanel 可用宽度自适应列数与卡片尺寸，使每行填满（不再右侧留白）。</summary>
    private void RecalcCardSize()
    {
        double avail = PosterPanel.ActualWidth;
        if (avail < 120) return;
        int cols = Math.Max(2, (int)(avail / 192.0));
        double w = Math.Floor(avail / cols) - 26; // 卡片外边距 6+6 与按钮内边距 7+7
        w = Math.Clamp(w, 120, 260);
        if (Math.Abs(w - _cardImgW) < 1.5) return;
        _cardImgW = w;
        ApplyCardSize();
    }

    private void ApplyCardSize()
    {
        double w = _cardImgW;
        double h = Math.Round(w * 244.0 / 164.0);
        foreach (var c in _cards)
        {
            c.ImageBorder.Width = w;
            c.ImageBorder.Height = h;
            c.Img.Width = w;
            c.Img.Height = h;
            c.Panel.Width = w;
            if (c.ProgressBar is not null) c.ProgressBar.Width = Math.Max(2, w * Math.Clamp(c.Progress, 0, 1));
        }
    }

    private Border BuildCard(string? posterPath, string title, string subtitle, Action onClick, string? badge = null, double? progress = null)
    {
        double W = _cardImgW, H = Math.Round(W * 244.0 / 164.0);
        var img = new Image { Width = W, Height = H, Stretch = Stretch.UniformToFill };
        var grid = new Grid();
        var imgBg = new Border { Child = img };
        imgBg.SetResourceReference(Border.BackgroundProperty, "CardBg");
        grid.Children.Add(imgBg);

        Border? bar = null;
        if (progress is double p)
        {
            var track = new Border
            {
                Height = 4,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)),
            };
            bar = new Border
            {
                Height = 4,
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = Math.Max(2, W * Math.Clamp(p, 0, 1)),
            };
            bar.SetResourceReference(Border.BackgroundProperty, "Accent");
            var g2 = new Grid { Height = 4, VerticalAlignment = VerticalAlignment.Bottom };
            g2.Children.Add(track);
            g2.Children.Add(bar);
            grid.Children.Add(g2);
        }

        if (!string.IsNullOrWhiteSpace(badge))
        {
            var tb = new TextBlock { Text = badge, FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            var bd = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 2, 7, 2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 8, 8, 0),
                Child = tb,
            };
            bd.SetResourceReference(Border.BackgroundProperty, "BadgeBg");
            grid.Children.Add(bd);
        }

        var imgBorder = new Border { Width = W, Height = H, CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = grid };
        var tbTitle = new TextBlock
        {
            Text = title,
            FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 40,
            Margin = new Thickness(2, 7, 2, 0),
            FontWeight = FontWeights.Medium,
        };
        tbTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        var tbSub = new TextBlock
        {
            Text = subtitle,
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(2, 3, 2, 0),
        };
        tbSub.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

        var sp = new StackPanel { Width = W };
        sp.Children.Add(imgBorder);
        sp.Children.Add(tbTitle);
        sp.Children.Add(tbSub);

        var btn = new Button { Style = (Style)FindResource("CardButton"), Content = sp, ToolTip = title };
        btn.Click += (_, _) => onClick();
        var wrap = new Border { Margin = new Thickness(6, 9, 6, 11), Child = btn };

        _cards.Add(new CardRefs { ImageBorder = imgBorder, Img = img, Panel = sp, ProgressBar = bar, Progress = progress ?? 0 });

        if (!string.IsNullOrWhiteSpace(posterPath) && _app.Api is not null)
            _ = LoadImageIntoAsync(img, posterPath);
        return wrap;
    }

    private async Task LoadImageIntoAsync(Image img, string path)
    {
        try
        {
            var bmp = await ImageLoader.LoadAsync(_app.Api!, path);
            if (bmp is not null) img.Source = bmp;
        }
        catch { }
    }

    private static string? CardBadge(MediaItem it)
    {
        var parts = new List<string>();
        var res = it.MediaStream?.Resolutions?.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(res)) parts.Add(res!.ToUpperInvariant());
        var cr = it.MediaStream?.ColorRangeType?.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(cr) && !string.Equals(cr, "SDR", StringComparison.OrdinalIgnoreCase)) parts.Add(cr!);
        return parts.Count > 0 ? string.Join(" ", parts) : null;
    }

    private static string ItemSubText(MediaItem it)
    {
        var parts = new List<string>();
        if (it.Type == "TV")
        {
            if (it.LocalNumberOfSeasons > 0) parts.Add($"{it.LocalNumberOfSeasons} 季");
            if (it.LocalNumberOfEpisodes > 0) parts.Add($"{it.LocalNumberOfEpisodes} 集");
        }
        else if (it.Type == "Season")
        {
            if (it.LocalNumberOfEpisodes > 0) parts.Add($"{it.LocalNumberOfEpisodes} 集");
        }
        if (!string.IsNullOrWhiteSpace(it.ReleaseDate) && it.ReleaseDate!.Length >= 4) parts.Add(it.ReleaseDate[..4]);
        if (it.Runtime > 0 && it.Type is "Movie" or "Episode") parts.Add($"{it.Runtime} 分钟");
        var res = it.MediaStream?.Resolutions?.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(res)) parts.Add(res!.ToUpperInvariant());
        return string.Join(" · ", parts);
    }

    // ───────────────────────── 详情 ─────────────────────────

    private void AddChip(string text)
    {
        var tb = new TextBlock { Text = text, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        DetailChips.Children.Add(new Border { Style = (Style)FindResource("Chip"), Child = tb });
    }

    private static List<string> BuildChips(MediaItem it)
    {
        var chips = new List<string>();
        if (!string.IsNullOrWhiteSpace(it.ReleaseDate) && it.ReleaseDate!.Length >= 4) chips.Add(it.ReleaseDate[..4]);
        if (it.Runtime > 0) chips.Add($"{it.Runtime} 分钟");
        if (it.Type is "Movie" or "Episode" or "Video")
        {
            var res = it.MediaStream?.Resolutions;
            if (res is not null) foreach (var r in res.Take(2)) chips.Add(r.ToUpperInvariant());
            var cr = it.MediaStream?.ColorRangeType;
            if (cr is not null) foreach (var c in cr.Take(2)) chips.Add(c);
            var at = it.MediaStream?.AudioType;
            if (at is not null) foreach (var a in at.Take(1)) chips.Add(a == "DolbyAtmos" ? "杜比全景声" : a);
        }
        if (it.Type == "TV")
        {
            if (it.LocalNumberOfSeasons > 0) chips.Add($"{it.LocalNumberOfSeasons} 季");
            if (it.LocalNumberOfEpisodes > 0) chips.Add($"{it.LocalNumberOfEpisodes} 集");
        }
        if (!string.IsNullOrWhiteSpace(it.VoteAverage) && it.VoteAverage != "0") chips.Add("评分 " + it.VoteAverage);
        return chips;
    }

    private async void OpenDetail(MediaItem item)
    {
        try
        {
            if (!_inSettings && BrowseView.Visibility == Visibility.Visible)
            {
                _savedBrowseTitle = HeaderText.Text;
                _savedBrowseSub = SubHeaderText.Text;
            }
            _inSettings = false;
            SettingsView.Visibility = Visibility.Collapsed;
            SearchBoxWrap.Visibility = Visibility.Collapsed;
            SortCombo.Visibility = Visibility.Collapsed;
            _detailHeaderTitle = item.Title;
            _detailHeaderSub = item.Type switch { "TV" => "剧集", "Season" => "分季", "Episode" => "单集", _ => "影片" };
            HeaderText.Text = _detailHeaderTitle;
            SubHeaderText.Text = _detailHeaderSub;
            UpdateNavChecked();
            _detailItem = item;
            _detailPlayInfo = null;
            _versions = new();
            _selectedMediaGuid = null;
            BrowseView.Visibility = Visibility.Collapsed;
            DetailView.Visibility = Visibility.Visible;
            DetailTitle.Text = item.Title;
            DetailOverview.Text = string.IsNullOrWhiteSpace(item.Overview) ? "暂无简介" : item.Overview;
            DetailPoster.Source = null;
            HeroImage.Source = null;
            DetailChips.Children.Clear();
            foreach (var c in BuildChips(item)) AddChip(c);
            DetailHint.Text = "";
            PlayBtn.Visibility = Visibility.Collapsed;
            RestartBtn.Visibility = Visibility.Collapsed;
            EpisodesArea.Visibility = Visibility.Collapsed;
            VersionPanel.Visibility = Visibility.Collapsed;
            EpisodePanel.Children.Clear();
            EpisodesHeader.Text = "";
            _seasons = new();
            _episodes = new();
            SeasonCombo.ItemsSource = null;

            string? poster = item.Poster ?? item.Posters;
            if (!string.IsNullOrWhiteSpace(poster) && _app.Api is not null)
            {
                var bmp = await ImageLoader.LoadAsync(_app.Api, poster);
                if (!ReferenceEquals(_detailItem, item)) return;
                if (bmp is not null) { DetailPoster.Source = bmp; HeroImage.Source = bmp; }
            }

            if (item.Type is "Movie" or "Video" or "Episode")
            {
                PlayBtn.Visibility = Visibility.Visible;
                PlayBtn.Content = "播放";
                if (_app.Api is not null)
                {
                    var resp = await _app.Api.GetPlayInfoAsync(item.Guid);
                    if (!ReferenceEquals(_detailItem, item)) return;
                    if (resp.IsSuccess && resp.Data is not null)
                    {
                        _detailPlayInfo = resp.Data;
                        _selectedMediaGuid = resp.Data.MediaGuid;
                        var pit = resp.Data.Item ?? item;
                        DetailTitle.Text = pit.Title;
                        if (!string.IsNullOrWhiteSpace(pit.Overview)) DetailOverview.Text = pit.Overview;
                        string? backdrop = pit.Backdrops ?? item.Backdrops;
                        if (!string.IsNullOrWhiteSpace(backdrop))
                        {
                            var hb = await ImageLoader.LoadAsync(_app.Api, backdrop);
                            if (hb is not null && ReferenceEquals(_detailItem, item)) HeroImage.Source = hb;
                        }
                        DetailChips.Children.Clear();
                        foreach (var c in BuildChips(pit)) AddChip(c);
                        long ts = resp.Data.Ts;
                        long dur = pit.Duration;
                        if (ts > 2 && (dur <= 0 || ts < dur - 5))
                        {
                            PlayBtn.Content = $"继续播放 {FormatTime(ts)}";
                            RestartBtn.Visibility = Visibility.Visible;
                        }
                        await LoadVersionsAsync(item);
                    }
                    else
                    {
                        DetailHint.Text = "获取播放信息失败：" + resp.Msg;
                    }
                }
            }
            else if (item.Type == "TV")
            {
                EpisodesArea.Visibility = Visibility.Visible;
                EpisodesHeader.Text = "正在加载分集…";
                if (_app.Api is not null)
                {
                    var resp = await _app.Api.GetSeasonsAsync(item.Guid);
                    if (!ReferenceEquals(_detailItem, item)) return;
                    if (resp.IsSuccess && resp.Data is not null && resp.Data.Count > 0)
                    {
                        _seasons = resp.Data;
                        SeasonCombo.ItemsSource = _seasons.Select(s => string.IsNullOrWhiteSpace(s.Title) ? $"第 {s.SeasonNumber} 季" : s.Title).ToList();
                        SeasonCombo.SelectedIndex = 0;
                    }
                    else
                    {
                        EpisodesHeader.Text = resp.IsSuccess ? "没有找到季" : "获取季失败：" + resp.Msg;
                    }
                }
            }
            else
            {
                DetailHint.Text = "该条目类型暂不支持直接播放";
            }
        }
        catch (FnAuthException ex) { HandleAuthExpired(ex.Message); }
        catch (Exception ex) { DetailHint.Text = "加载详情失败：" + ex.Message; }
    }

    private async Task LoadVersionsAsync(MediaItem item)
    {
        if (_app.Api is null) return;
        try
        {
            var resp = await _app.Api.GetStreamListAsync(item.Guid);
            if (!ReferenceEquals(_detailItem, item)) return;
            if (!resp.IsSuccess || resp.Data is null || resp.Data.VideoStreams.Count <= 1) return;
            _versions = resp.Data.VideoStreams;
            var labels = _versions.Select(v =>
            {
                string res = (v.ResolutionType ?? "").ToUpperInvariant();
                string color = string.IsNullOrWhiteSpace(v.ColorRangeType) ? "SDR" : v.ColorRangeType!;
                string codec = (v.CodecName ?? "").ToUpperInvariant();
                string depth = v.BitDepth > 8 ? $" · {v.BitDepth}bit" : "";
                return $"{res} · {color} · {codec}  {v.Width}x{v.Height}{depth}";
            }).ToList();
            VersionCombo.ItemsSource = labels;
            int idx = _versions.FindIndex(v => string.Equals(v.MediaGuid, _selectedMediaGuid, StringComparison.OrdinalIgnoreCase));
            VersionCombo.SelectedIndex = idx >= 0 ? idx : 0;
            VersionPanel.Visibility = Visibility.Visible;
        }
        catch { /* 版本列表失败不影响默认播放 */ }
    }

    private void VersionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int i = VersionCombo.SelectedIndex;
        if (i >= 0 && i < _versions.Count) _selectedMediaGuid = _versions[i].MediaGuid;
    }

    private void SeasonCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int idx = SeasonCombo.SelectedIndex;
        if (idx < 0 || idx >= _seasons.Count) return;
        _ = LoadEpisodesAsync(_seasons[idx]);
    }

    private async Task LoadEpisodesAsync(MediaItem season)
    {
        if (_app.Api is null) return;
        EpisodePanel.Children.Clear();
        EpisodesHeader.Text = "正在加载分集…";
        try
        {
            var resp = await _app.Api.GetEpisodesAsync(season.Guid);
            if (!resp.IsSuccess || resp.Data is null)
            {
                EpisodesHeader.Text = "获取分集失败：" + resp.Msg;
                return;
            }
            _episodes = resp.Data.OrderBy(e => e.EpisodeNumber).ToList();
            EpisodesHeader.Text = $"共 {_episodes.Count} 集 · 点击开始播放（进度自动写回 NAS）";
            for (int i = 0; i < _episodes.Count; i++)
            {
                int idx = i;
                var ep = _episodes[i];
                var b = new Button
                {
                    Content = EpisodeLabel(ep),
                    Style = (Style)FindResource("GhostButton"),
                    Margin = new Thickness(0, 0, 8, 8),
                    Padding = new Thickness(14, 8, 14, 8),
                };
                b.Click += (_, _) => OpenPlayer(_episodes.Select(EpisodeEntry).ToList(), idx, null);
                EpisodePanel.Children.Add(b);
            }
        }
        catch (FnAuthException ex) { HandleAuthExpired(ex.Message); }
        catch (Exception ex) { EpisodesHeader.Text = "获取分集失败：" + ex.Message; }
    }

    private static string EpisodeLabel(MediaItem ep)
    {
        string num = ep.EpisodeNumber > 0 ? $"第 {ep.EpisodeNumber} 集" : "";
        return string.IsNullOrWhiteSpace(num) ? (string.IsNullOrWhiteSpace(ep.Title) ? "未命名" : ep.Title) : num + (string.IsNullOrWhiteSpace(ep.Title) ? "" : "  " + ep.Title);
    }

    private static PlaylistEntry EpisodeEntry(MediaItem ep) => new(ep.Guid, EpisodeLabel(ep));

    private void PlayBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_detailItem is null) return;
        OpenPlayer(new List<PlaylistEntry> { new(_detailItem.Guid, _detailItem.Title, _selectedMediaGuid) }, 0, null);
    }

    private void RestartBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_detailItem is null) return;
        OpenPlayer(new List<PlaylistEntry> { new(_detailItem.Guid, _detailItem.Title, _selectedMediaGuid) }, 0, 0);
    }

    private void OpenPlayer(List<PlaylistEntry> playlist, int index, long? resumeOverride)
    {
        try
        {
            var w = new PlayerWindow(_app, playlist, index, resumeOverride) { Owner = this };
            w.Show();
        }
        catch (Exception ex)
        {
            ShowToast("无法打开播放器：" + ex.Message);
        }
    }

    // ───────────────────────── 顶栏 / 通用 ─────────────────────────

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        _inSettings = false;
        SettingsView.Visibility = Visibility.Collapsed;
        DetailView.Visibility = Visibility.Collapsed;
        BrowseView.Visibility = Visibility.Visible;
        await LoadLibrariesAsync();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        ShowSettings();
    }

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        _app.Store.SaveToken(null);
        _app.Api = null;
        _allowClose = true;
        _app.ShowLogin();
        Close();
    }

    private void DetailBack_Click(object sender, RoutedEventArgs e)
    {
        DetailView.Visibility = Visibility.Collapsed;
        BrowseView.Visibility = Visibility.Visible;
        SearchBoxWrap.Visibility = Visibility.Visible;
        SortCombo.Visibility = _mode == ViewMode.Library ? Visibility.Visible : Visibility.Collapsed;
        HeaderText.Text = _savedBrowseTitle;
        SubHeaderText.Text = _savedBrowseSub;
    }

    private async void LoadMore_Click(object sender, RoutedEventArgs e)
    {
        if (_mode == ViewMode.Search) { ShowNextSearchPage(); return; }
        if (_mode != ViewMode.Library || _currentDb is null) return;
        await LoadPageAsync(_page + 1, append: true);
    }

    private void HandleAuthExpired(string message)
    {
        if (_authLost) return;
        _authLost = true;
        try { MessageBox.Show(this, message + "\n将返回登录页。", "飞牛影视", MessageBoxButton.OK, MessageBoxImage.Warning); } catch { }
        _app.Store.SaveToken(null);
        _app.Api = null;
        _allowClose = true;
        _app.ShowLogin();
        Close();
    }

    private async void ShowToast(string message)
    {
        try
        {
            ToastText.Text = message;
            Toast.Visibility = Visibility.Visible;
            await Task.Delay(4200);
            if (ToastText.Text == message) Toast.Visibility = Visibility.Collapsed;
        }
        catch { }
    }

    public static string FormatTime(long seconds)
    {
        if (seconds < 0) seconds = 0;
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
}
