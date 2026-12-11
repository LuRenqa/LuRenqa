using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;
using AIGirlsHubNext.Core;
using AIGirlsHubNext.Native;

namespace AIGirlsHubNext;

public partial class SettingsWindow : Window
{
    private readonly ConfigStore _cfg;
    private static readonly Dictionary<string, string> PetNames = new()
    {
        ["whale"] = "DeepSeek 娘", ["neko"] = "Gemini 娘", ["glm"] = "GLM 娘",
        ["grok"] = "Grok 娘", ["kimi"] = "Kimi 娘", ["qwen"] = "千问",
        ["mimo"] = "MIMO", ["gptniang"] = "GPT 娘", ["xiaoke"] = "小克",
    };

    private string Lang => I18n.Normalize(_cfg.Lang);
    private string T(string key) => I18n.T(key, Lang);

    public SettingsWindow() : this(App.Config ?? ConfigStore.Load()) { }

    public SettingsWindow(ConfigStore cfg)
    {
        _cfg = cfg;
        InitializeComponent();
        Icon = Icons.Load();
        Motion.PopIn(this);
        // 调试：全屏视频/游戏在前台时把设置窗顶到最前面，方便截图验证
        if (Environment.GetEnvironmentVariable("F0_SETTINGS_TOPMOST") == "1") Topmost = true;
        Specular.Attach(this, SpecLayer, SpecBlob);
        // 跟随指针的交互高光（玻璃层可见时生效）
        PointerMoved += (_, e) => { if (GlassFx.IsVisible) GlassFx.Pointer = e.GetPosition(GlassFx); };
        PointerExited += (_, _) => { GlassFx.Pointer = null; };
        Title = T("appTitle");
        TitleText.Text = T("appTitle");
        SubText.Text = "F0.0.1-alpha（Avalonia / Skia）· settings.json v9";
        CloseBtn.Click += (_, _) => Motion.CloseAnimated(this);
        MinBtn.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxBtn.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        Header.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                var max = WindowState == WindowState.Maximized;
                var fromMargin = Shell.Margin;
                var fromRadius = Shell.CornerRadius;
                var toMargin = new Thickness(max ? 0 : 10);
                var toRadius = new CornerRadius(max ? 0 : 18);
                Motion.Run(Motion.Base, Motion.OutCubic, k =>
                {
                    Shell.Margin = Motion.Lerp(fromMargin, toMargin, k);
                    Shell.CornerRadius = Motion.Lerp(fromRadius, toRadius, k);
                }, () => { GlassFx.CornerRadius = Shell.CornerRadius; });
            }
        };
        QuitBtn.Click += (_, _) => Environment.Exit(0);
        RecenterBtn.Content = T("recenter");
        QuitBtn.Content = T("quit");
        FootText.Text = T("footHint");
        RecenterBtn.Click += (_, _) =>
        {
            if (App.Pet is { } pet)
            {
                var s = pet.Screens.ScreenFromWindow(pet) ?? pet.Screens.Primary;
                if (s is not null)
                    pet.Position = new PixelPoint(s.WorkingArea.X + (s.WorkingArea.Width - (int)pet.Width) / 2,
                                                  s.WorkingArea.Y + s.WorkingArea.Height - (int)pet.Height - 60);
            }
        };
        Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, _cfg.Glass, true, _cfg.GlassLevel);
        Opened += (_, _) =>
        {
            try
            {
                var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (hwnd != IntPtr.Zero)
                {
                    _hwnd = hwnd;
                    if (_cfg.Glass) { var mode = Glass.Apply(hwnd); } else Glass.Disable(hwnd);
                    UpdateLens();
                    // iOS 液态玻璃：外壳做半透明白，磨砂交给系统
                    if (_cfg.UiBackground == "none") Shell.Background = Avalonia.Media.SolidColorBrush.Parse("#59FFFFFF");
                }
            }
            catch { }
        };
        BuildSections();
        Closed += (_, _) => StopLens();
    }

    private void RefreshGlass()
    {
        Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, _cfg.Glass, true, _cfg.GlassLevel);
        UpdateLens();
        try
        {
            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (hwnd == IntPtr.Zero) return;
            if (_cfg.Glass) Glass.Apply(hwnd); else Glass.Disable(hwnd);
        }
        catch { }
    }

    private Avalonia.Threading.DispatcherTimer? _lensTimer;
    private IntPtr _hwnd;
    private SKBitmap? _glassBmp;
    private int _lensBusy;
    private string _glassKey = "";

    private bool IsWallpaper =>
        _cfg.UiBackground is not ("none" or "black" or "white");

    /// <summary>
    /// 折射开关：壁纸模式折射壁纸本身（不需要抓屏，录屏也不会丢窗口），
    /// 透明模式折射窗口背后的桌面（需要抓屏 + 排除自身）。
    /// </summary>
    private bool GlassOn => _cfg.Refract && (IsWallpaper || _cfg.UiBackground == "none");

    private void UpdateLens()
    {
        try
        {
            // 先按当前配置把外壳/底图恢复成基准状态，再按需叠加玻璃层
            Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, _cfg.Glass, true, _cfg.GlassLevel);
            GlassFx.CornerRadius = Shell.CornerRadius;
            if (!GlassOn)
            {
                StopLens();
                SpecLayer.IsVisible = true;
                return;
            }

            SpecLayer.IsVisible = false;
            GlassFx.IsVisible = true;
            SetGlassParams();
            // 玻璃层自己画背板，底下那张 BgImage 必须关掉，否则同一张图会画两遍、错位成重影
            BgImage.IsVisible = false;

            if (IsWallpaper)
            {
                StopDesktopCapture();
                LoadWallpaperSource();
            }
            else
            {
                StartDesktopCapture();
            }
            RefreshGlassChrome();
        }
        catch { }
    }

    private void SetGlassParams()
    {
        var lv = _cfg.GlassLevel;
        if (IsWallpaper)
        {
            // 壁纸模式：整幅图都在玻璃里，染色要够厚才压得住背景、保证文字可读
            var a = lv switch { "clear" => 0x2E, "solid" => 0x9E, _ => 0x44 };
            GlassFx.Tint = Color.FromArgb((byte)a, 0xFF, 0xFF, 0xFF);
        }
        else
        {
            GlassFx.Tint = Backdrop.TintColor(lv, _cfg.Glass);
        }

        GlassFx.RefractionHeight = 46;
        GlassFx.RefractionAmount = 30;
        GlassFx.DepthEffect = 0.4;
        GlassFx.Dispersion = 0.75;
        GlassFx.HighlightOpacity = 0.9;
        GlassFx.HighlightWidth = 1.1;
        GlassFx.HighlightFalloff = 1.15;
        GlassFx.ShowInteractiveHighlight = true;
    }

    private void LoadWallpaperSource()
    {
        var id = _cfg.UiBackground;
        if (_glassKey == "wp:" + id && GlassFx.Source is not null) return;
        _glassKey = "wp:" + id;
        var path = PetAssets.EsportsPath(id);
        if (path is null) { GlassFx.IsVisible = false; return; }
        try
        {
            var bmp = SKBitmap.Decode(path);
            if (bmp is null) { GlassFx.IsVisible = false; return; }
            var old = _glassBmp;
            _glassBmp = bmp;
            GlassFx.Fit = GlassFit.Uniform;
            GlassFx.Source = bmp;

            // 铺底：同一张图缩到 ~72px 再放大 = 免费的高斯模糊，填掉等比留白
            var oldFill = _fillImage;
            _fillImage = GlassLayer.MakeFill(bmp);
            GlassFx.FillImage = _fillImage;
            oldFill?.Dispose();
            old?.Dispose();
            RefreshGlassChrome();
        }
        catch { GlassFx.IsVisible = false; }
    }

    private SKImage? _fillImage;

    /// <summary>玻璃层自己画染色和高光边，外壳就不该再画一遍。</summary>
    private void RefreshGlassChrome()
    {
        try
        {
            if (!GlassOn) return;
            Shell.Background = Brushes.Transparent;
            Shell.BorderThickness = new Thickness(0);
        }
        catch { }
    }

    private void StartDesktopCapture()
    {
        if (_hwnd == IntPtr.Zero) return;
        if (_lensTimer is not null) return;
        if (Environment.GetEnvironmentVariable("F0_REFRACT_NOEXCLUDE") != "1") GlassCapture.Exclude(_hwnd, true);
        GlassFx.Fit = GlassFit.Fill;
        _glassKey = "desk";
        _lensTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _lensTimer.Tick += (_, _) => PumpLens();
        _lensTimer.Start();
        PumpLens();
    }

    private PixelRect LensRect()
    {
        var p = Shell.PointToScreen(new Point(0, 0));
        var sc = RenderScaling <= 0 ? 1 : RenderScaling;
        var ox = 0; var oy = 0;
        var off = Environment.GetEnvironmentVariable("F0_REFRACT_OFFSET");
        if (!string.IsNullOrWhiteSpace(off))
        {
            var parts = off.Split(',');
            if (parts.Length >= 2 && int.TryParse(parts[0], out var a) && int.TryParse(parts[1], out var b))
            { ox = a; oy = b; }
        }
        return new PixelRect(
            p.X + ox, p.Y + oy,
            (int)Math.Round(Shell.Bounds.Width * sc),
            (int)Math.Round(Shell.Bounds.Height * sc));
    }

    /// <summary>抓屏 + 缩放放后台线程，UI 线程只做 memcpy。</summary>
    private void PumpLens()
    {
        if (!IsVisible || _hwnd == IntPtr.Zero) return;
        if (System.Threading.Interlocked.Exchange(ref _lensBusy, 1) == 1) return;
        var rect = LensRect();
        _ = Task.Run(() =>
        {
            byte[]? bytes = null;
            int w = 0, h = 0;
            try { bytes = GlassCapture.Grab(rect, 0.5, out w, out h); }
            catch { }
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (bytes is not null && w > 0 && h > 0) ApplyLens(bytes, w, h);
                }
                finally { System.Threading.Interlocked.Exchange(ref _lensBusy, 0); }
            });
        });
    }

    private void ApplyLens(byte[] bytes, int w, int h)
    {
        if (_glassBmp is null || _glassBmp.Width != w || _glassBmp.Height != h)
        {
            var old = _glassBmp;
            _glassBmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            GlassFx.Source = _glassBmp;
            old?.Dispose();
        }
        var dst = _glassBmp.GetPixels();
        if (dst != IntPtr.Zero)
        {
            System.Runtime.InteropServices.Marshal.Copy(bytes, 0, dst, Math.Min(bytes.Length, w * h * 4));
            GlassFx.SourceVersion++;   // 触发重建 SKImage
        }

        if (Environment.GetEnvironmentVariable("F0_REFRACT_DEBUG") == "1")
        {
            long sum = 0; var n = 0;
            for (int i = 0; i < bytes.Length - 3; i += 4 * 97) { sum += bytes[i] + bytes[i + 1] + bytes[i + 2]; n += 3; }
            var avg = n == 0 ? 0 : sum / n;
            try
            {
                var dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营-F0");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "refract.log"),
                    $"{DateTime.Now:HH:mm:ss}  cap={w}x{h}  avg={avg}{Environment.NewLine}");
            }
            catch { }
        }
    }

    private void StopDesktopCapture()
    {
        try { _lensTimer?.Stop(); } catch { }
        _lensTimer = null;
        if (_hwnd != IntPtr.Zero) GlassCapture.Exclude(_hwnd, false);
        GlassCapture.Release();
    }

    private void StopLens()
    {
        StopDesktopCapture();
        GlassFx.Source = null;
        GlassFx.IsVisible = false;
        _glassBmp?.Dispose();
        _glassBmp = null;
        GlassFx.FillImage = null;
        _fillImage?.Dispose();
        _fillImage = null;
        _glassKey = "";
        if (_hwnd != IntPtr.Zero)
        {
            try
            {
                if (_cfg.Glass) Glass.Apply(_hwnd); else Glass.Disable(_hwnd);
            }
            catch { }
        }
    }

    private void BuildSections()
    {
        Sections.Children.Clear();
        var l = Lang;

        var general = NewSection(T("secGeneral"));
        general.Children.Add(Row(T("glass"), Check(_cfg.Glass, v => { _cfg.Glass = v; _cfg.Save(); Saved(); RefreshGlass(); }), T("glassHint")));

        // 玻璃浓度：clear / normal / solid —— 浅色壁纸下的可读性兜底
        var levelCodes = new[] { "clear", "normal", "solid" };
        var levelNames = new[] { T("glassClear"), T("glassNormal"), T("glassSolid") };
        var curLevel = string.IsNullOrWhiteSpace(_cfg.GlassLevel) ? "normal" : _cfg.GlassLevel;
        var levelCombo = new ComboBox
        {
            Width = 168,
            ItemsSource = levelNames,
            SelectedIndex = Math.Max(0, Array.IndexOf(levelCodes, curLevel)),
        };
        levelCombo.SelectionChanged += (_, _) =>
        {
            var i = levelCombo.SelectedIndex;
            if (i < 0 || i >= levelCodes.Length) return;
            _cfg.GlassLevel = levelCodes[i];
            _cfg.Save();
            RefreshGlass();
            Saved();
        };
        general.Children.Add(Row(T("glassLevel"), levelCombo, T("glassLevelHint")));
        general.Children.Add(Row(T("refract"),
            Check(_cfg.Refract, v => { _cfg.Refract = v; _cfg.Save(); Saved(); RefreshGlass(); }),
            T("refractHint")));
        var petBgCombo = Combo(new[] { "无背景", "液态玻璃" }, _cfg.PetBg == "none" ? "无背景" : "液态玻璃", v =>
        {
            _cfg.PetBg = v == "无背景" ? "none" : "glass";
            _cfg.Save();
            App.RefreshPetsLook();
            Saved();
        });
        general.Children.Add(Row(T("petBg"), petBgCombo, T("petBgHint")));
        general.Children.Add(Row(T("openOnStart"), Check(_cfg.OpenOnStart, v => { _cfg.OpenOnStart = v; _cfg.Save(); Saved(); }), T("openOnStartHint")));
        var temps = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        temps.Children.Add(Combo(new[] { "65", "70", "75", "80", "85", "90", "95" }, Math.Clamp(_cfg.AlertCpu, 65, 95).ToString(),
            v => { _cfg.AlertCpu = int.Parse(v); _cfg.Save(); Saved(); }));
        temps.Children.Add(Text("°C  CPU    ", 12.5));
        temps.Children.Add(Combo(new[] { "65", "70", "75", "80", "85", "90", "95" }, Math.Clamp(_cfg.AlertGpu, 65, 95).ToString(),
            v => { _cfg.AlertGpu = int.Parse(v); _cfg.Save(); Saved(); }));
        temps.Children.Add(Text("°C  GPU", 12.5));
        general.Children.Add(Row(T("tempAlert"), temps, T("tempHint")));
        Sections.Children.Add(general);

        var api = NewSection(T("secApi"));
        var keyRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var keyBox = new TextBox { Width = 320, PasswordChar = '•', Watermark = "sk-..." };
        keyBox.Text = string.IsNullOrEmpty(_cfg.ApiKey) ? "" : _cfg.ApiKey;
        keyRow.Children.Add(keyBox);
        var saveBtn = new Button { Content = T("saveTest"), Height = 30 };
        keyRow.Children.Add(saveBtn);
        var apiStatus = Text("", 11.5, "#FF6B7688");
        saveBtn.Click += (_, _) =>
        {
            var v = (keyBox.Text ?? "").Trim();
            if (v.Length > 0 && !v.StartsWith("sk-", StringComparison.OrdinalIgnoreCase))
            {
                apiStatus.Text = T("keyFormatBad");
                return;
            }
            _cfg.SetApiKey(v);
            _cfg.Save();
            apiStatus.Text = v.Length == 0 ? T("keyCleared") : T("keySaved");
        };
        api.Children.Add(Row(T("key"), keyRow, ""));
        api.Children.Add(apiStatus);
        Sections.Children.Add(api);

        var ui = NewSection(T("secUi"));
        var langCombo = new ComboBox { Width = 200, ItemsSource = new[] { "简体中文", "繁體中文", "English" }, SelectedIndex = Lang switch { "zh-TW" => 1, "en" => 2, _ => 0 } };
        langCombo.SelectionChanged += (_, _) =>
        {
            _cfg.Lang = langCombo.SelectedIndex switch { 1 => "zh-TW", 2 => "en", _ => "zh-CN" };
            _cfg.Save();
            Reopen();
        };
        ui.Children.Add(Row(T("language"), langCombo, T("langHint2")));

        var bgCodes = new List<string> { "none", "black", "white" };
        var bgNames = new List<string> { T("transparent"), T("black"), T("white") };
        foreach (var id in PetAssets.PetIds) { bgCodes.Add(id); bgNames.Add(PetNames[id] + " 壁纸"); }
        var bgCombo = new ComboBox { Width = 240, ItemsSource = bgNames.ToArray(), SelectedIndex = Math.Max(0, bgCodes.IndexOf(_cfg.UiBackground)) };
        bgCombo.SelectionChanged += (_, _) =>
        {
            var i = bgCombo.SelectedIndex;
            if (i < 0 || i >= bgCodes.Count) return;
            _cfg.UiBackground = bgCodes[i];
            _cfg.Save();
            Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, _cfg.Glass, true, _cfg.GlassLevel);
            UpdateLens();
            Saved();
        };
        ui.Children.Add(Row(T("wallpaper"), bgCombo, T("wallpaperHint")));
        Sections.Children.Add(ui);

        var report = NewSection(T("secReport"));
        var reportDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AI娘集中营", "reports");
        var pathText = Text(reportDir, 12, "#FF3A4658");
        pathText.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        report.Children.Add(pathText);
        var reportBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var openDir = new Button { Content = T("openReportDir"), Height = 28 };
        var openLatest = new Button { Content = T("openLatestReport"), Height = 28 };
        openDir.Click += (_, _) =>
        {
            try
            {
                System.IO.Directory.CreateDirectory(reportDir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(reportDir) { UseShellExecute = true });
            }
            catch { }
        };
        openLatest.Click += (_, _) =>
        {
            try
            {
                var latest = System.IO.Directory.Exists(reportDir)
                    ? System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.OrderByDescending(
                        System.IO.Directory.GetFiles(reportDir, "*.html"), f => System.IO.File.GetLastWriteTime(f)))
                    : null;
                if (latest is not null) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(latest) { UseShellExecute = true });
            }
            catch { }
        };
        reportBtns.Children.Add(openDir);
        reportBtns.Children.Add(openLatest);
        report.Children.Add(reportBtns);
        report.Children.Add(Text(T("reportHint"), 11.5, "#FF7A8598"));
        Sections.Children.Add(report);

        var pets = NewSection(T("secPets"));
        var bulk = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var allOn = new Button { Content = T("enableAll"), Height = 28 };
        var allOff = new Button { Content = T("disableAll"), Height = 28 };
        bulk.Children.Add(allOn);
        bulk.Children.Add(allOff);
        pets.Children.Add(bulk);
        var listPanel = new StackPanel { Spacing = 6 };
        pets.Children.Add(listPanel);

        void RefreshPets()
        {
            listPanel.Children.Clear();
            foreach (var id in PetAssets.PetIds)
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("52,*,110,120"), Height = 56 };
                var img = new Image { Source = PetAssets.LoadIcon(id), Width = 44, Height = 44, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(img);
                var name = Text($"{PetNames[id]}   v1.0.0", 13.5, "#FF1C2433");
                Grid.SetColumn(name, 1);
                name.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(name);
                var chk = Check(_cfg.IsPetEnabled(id), v => { _cfg.SetPetEnabled(id, v); _cfg.Save(); Saved(); App.SyncPets(); });
                chk.Content = T("enable");
                Grid.SetColumn(chk, 2);
                chk.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(chk);
                var isBg = _cfg.UiBackground == id;
                var bgBtn = new Button { Content = isBg ? T("currentBg") : T("setAsBg"), Height = 26, IsEnabled = !isBg };
                Grid.SetColumn(bgBtn, 3);
                bgBtn.VerticalAlignment = VerticalAlignment.Center;
                bgBtn.Click += (_, _) =>
                {
                    _cfg.UiBackground = id;
                    // 设为背景时自动启用该角色，避免出现「当前背景但未启用」
                    _cfg.SetPetEnabled(id, true);
                    _cfg.Save();
                    Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, _cfg.Glass, true, _cfg.GlassLevel);
                    UpdateLens();
                    Saved();
                    BuildSections();
                };
                row.Children.Add(bgBtn);
                listPanel.Children.Add(row);
            }
        }

        allOn.Click += (_, _) => { foreach (var id in PetAssets.PetIds) _cfg.SetPetEnabled(id, true); _cfg.Save(); Saved(); RefreshPets(); App.SyncPets(); };
        allOff.Click += (_, _) => { foreach (var id in PetAssets.PetIds) _cfg.SetPetEnabled(id, false); _cfg.Save(); Saved(); RefreshPets(); App.SyncPets(); };
        RefreshPets();
        Sections.Children.Add(pets);
    }

    private void Reopen()
    {
        var cfg = _cfg;
        Close();
        var w = new SettingsWindow(cfg);
        App.Settings = w;
        w.Show();
    }

    private void Saved() => FootText.Text = $"{T("savedAt")} · {DateTime.Now:HH:mm:ss} · settings.json (v9)";

    private static StackPanel NewSection(string title)
    {
        var box = new StackPanel { Spacing = 8 };
        var t = Text(title, 14, "#FF2B3444");
        t.FontWeight = FontWeight.SemiBold;
        box.Children.Add(t);
        return box;
    }

    private static TextBlock Text(string s, double size, string color = "#FF1C2433")
        => new() { Text = s, FontSize = size, Foreground = Brush.Parse(color), VerticalAlignment = VerticalAlignment.Center };

    private bool langEn => Lang == "en";

    private Control Row(string label, Control control, string hint)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(langEn ? "150,*" : "120,*"), MinHeight = 34 };
        g.Children.Add(Text(label, 13, "#FF3A4658"));
        var holder = new StackPanel { Spacing = 4 };
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        line.Children.Add(control);
        holder.Children.Add(line);
        if (!string.IsNullOrEmpty(hint))
        {
            var h = Text(hint, 11.5, "#FF7A8598");
            h.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            h.MaxWidth = 420;
            holder.Children.Add(h);
        }
        Grid.SetColumn(holder, 1);
        g.Children.Add(holder);

        // 玻璃面板模式下，每一行内容自己带一个小玻璃框，保证文字对比度
        if (!_cfg.Glass || GlassOn)
        {
            return new Border
            {
                Background = Avalonia.Media.SolidColorBrush.Parse(GlassOn ? "#3DFFFFFF" : "#26FFFFFF"),
                BorderBrush = Avalonia.Media.SolidColorBrush.Parse("#4DFFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 2, 0, 2),
                Child = g,
            };
        }
        return g;
    }

    private static CheckBox Check(bool value, Action<bool> onChange)
    {
        var cb = new CheckBox { IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
        cb.IsCheckedChanged += (_, _) => onChange(cb.IsChecked == true);
        return cb;
    }

    private static ComboBox Combo(string[] items, string selected, Action<string> onChange)
    {
        var cb = new ComboBox { Width = 132, ItemsSource = items, SelectedIndex = Math.Max(0, Array.IndexOf(items, selected)) };
        cb.SelectionChanged += (_, _) => { if (cb.SelectedItem is string s) onChange(s); };
        return cb;
    }
}
