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
        if (Environment.GetEnvironmentVariable("F0_SETTINGS_TOPMOST") == "1") Opened += (_, _) => Topmost = true;
        Specular.Attach(this, SpecLayer, SpecBlob);
        try { Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(GlassFx, Avalonia.Media.Imaging.BitmapInterpolationMode.LowQuality); } catch { }
        // 跟随指针的交互高光（玻璃层可见时生效）
        Title = T("appTitle");
        TitleText.Text = T("appTitle");
        SubText.Text = "F0.0.5-alpha（Avalonia / Skia）· settings.json v9";
        CloseBtn.Click += (_, _) => Motion.CloseAnimated(this);
        MinBtn.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxBtn.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        Header.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            // 折射开启时不能用系统模态拖动：那会卡住 UI 线程，玻璃画面在拖动中冻结
            if (!GlassOn) { BeginMoveDrag(e); return; }
            _manualDrag = GlobalCursor.TryGet(out _dragCursorX, out _dragCursorY);
            _dragWin = Position;
            _pressPos = e.GetPosition(this);
            if (_manualDrag) e.Pointer.Capture(Header);
            e.Handled = true;
        };
        Header.PointerMoved += (_, e) =>
        {
            if (!_manualDrag) return;
            if (GlobalCursor.TryGet(out var cx, out var cy))
                Position = new PixelPoint(_dragWin.X + (cx - _dragCursorX), _dragWin.Y + (cy - _dragCursorY));
            e.Handled = true;
        };
        Header.PointerReleased += (_, e) =>
        {
            if (!_manualDrag) return;
            _manualDrag = false;
            e.Pointer.Capture(null);
            e.Handled = true;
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
        Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, EffectiveGlass, true, _cfg.GlassLevel);
        Opened += (_, _) =>
        {
            try
            {
                var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (hwnd != IntPtr.Zero)
                {
                    _hwnd = hwnd;
                    Glass.ApplyModernChrome(hwnd);
                    Glass.Disable(hwnd);
                    UpdateLens();
                }
            }
            catch { }
        };
        BuildSections();
        if (Environment.GetEnvironmentVariable("F0_SETTINGS_BOTTOM") == "1")
            Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => { try { Scroll.Offset = new Vector(0, Scroll.Extent.Height); } catch { } }, Avalonia.Threading.DispatcherPriority.Background);
        // 打开时各分区依次淡入上浮
        Opened += (_, _) =>
        {
            try { Motion.Stagger(Sections.Children.OfType<Control>().ToList(), 0.06, Motion.Base, 12); } catch { }
        };
        Closed += (_, _) => StopLens();
        Opened += (_, _) =>
        {
            if (Environment.GetEnvironmentVariable("F0_SETTINGS_SCROLL") == "bottom")
                Avalonia.Threading.Dispatcher.UIThread.Post(() => { try { Scroll.ScrollToEnd(); } catch { } }, Avalonia.Threading.DispatcherPriority.Background);
        };
    }

    private void RefreshGlass()
    {
        Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, EffectiveGlass, true, _cfg.GlassLevel);
        UpdateLens();
        try
        {
            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (hwnd == IntPtr.Zero) return;
            Glass.Disable(hwnd);
        }
        catch { }
    }

    private Avalonia.Threading.DispatcherTimer? _lensTimer;
    private IntPtr _hwnd;
    private SKBitmap? _glassBmp;
    private int _lensBusy;
    private string _glassKey = "";
    private SKImage? _fillImage;

    private bool IsWallpaper =>
        _cfg.UiBackground is not ("none" or "black" or "white");

    /// <summary>
    /// 折射开关：壁纸模式折射壁纸本身（不需要抓屏，录屏也不会丢窗口），
    /// 透明模式折射窗口背后的桌面（需要抓屏 + 排除自身）。
    /// </summary>
    /// <summary>
    /// 折射 = 实时桌面液态玻璃：不管界面背景选的是壁纸还是透明，
    /// 玻璃板都折射「窗口背后真实的桌面」，并且按 ~14fps 持续刷新（不是一张固定图）。
    /// 代价：开启期间本窗口不会被截图/录屏拍到。
    /// </summary>
    private bool _manualDrag;
    private PixelPoint _dragWin;
    private int _dragCursorX, _dragCursorY;
    private Point _pressPos;

    private bool HasWallpaper => _cfg.UiBackground is not ("none" or "black" or "white");

    // 高斯模糊 & 折射 都走同一条自绘管线（抓屏 → 高斯模糊 → 透镜 → 贴回外壳）。
    // 不再用 DWM 磨砂：它会把窗口 10px 外距也一起糊，出现一圈难看的边框。
    private bool EffectiveGlass => false;

    private bool EffectiveRefract => _cfg.Refract && _cfg.UiBackground == "none" && !_cfg.ProMode;

    private bool GlassOn => (_cfg.Refract || _cfg.Glass) && _cfg.UiBackground == "none";

    private DesktopFeeder? _feeder;

    private DesktopFeeder Feeder
    {
        get
        {
            if (_feeder is null)
            {
                _feeder = new DesktopFeeder(GlassFx, () => LensRect());
                // 这台机器上抓不到有效帧（Win11 某些显卡/驱动）→ 自动关掉折射，别让用户对着闪屏
                _feeder.Unusable += () =>
                {
                    try
                    {
                        if (!_cfg.Refract) return;
                        _cfg.Refract = false;
                        _cfg.Save();
                        FootText.Text = "这台机器上抓屏折射不可用，已自动关闭（可改用高斯模糊）";
                        UpdateLens();
                        BuildSections();
                    }
                    catch { }
                };
            }
            return _feeder;
        }
    }

    private void UpdateLens()
    {
        try
        {
            Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, EffectiveGlass, true, _cfg.GlassLevel);
            GlassFx.CornerRadius = Shell.CornerRadius;

            if (!GlassOn)
            {
                StopLens();
                SpecLayer.IsVisible = true;
                return;
            }

            try { if (_hwnd != IntPtr.Zero) Glass.Disable(_hwnd); } catch { }
            SpecLayer.IsVisible = true;   // 玻璃模式下也保留跟随指针的柔光
            GlassFx.IsVisible = true;
            SetGlassParams();
            BgImage.IsVisible = false;   // 玻璃自己画实时桌面，底图必须让位
            if (_hwnd != IntPtr.Zero && !Feeder.Running) Feeder.Start(_hwnd);

            RefreshGlassChrome();
        }
        catch { }
    }

    private void SetGlassParams()
    {
        // 染色压在图之上，保证文字可读
        var refract = _cfg.Refract;
        var blur = _cfg.Glass;
        GlassFx.Tint = Backdrop.TintColor(_cfg.GlassLevel, false);
        GlassFx.CornerRadius = Shell.CornerRadius;
        GlassFx.EdgeOpacity = 0.55;
        Feeder.Band = refract ? 46 : 0;     // 折射带宽度（DIP）
        Feeder.Amount = refract ? 30 : 0;   // 折射强度（DIP）
        Feeder.Blur = blur ? 34 : 0;        // 真高斯模糊半径（DIP）
        // 抓屏分辨率：只折射要清晰；带模糊可以低一些省算力
        Feeder.Scale = refract && !blur ? 0.55 : (blur && !refract ? 0.30 : 0.42);
        Feeder.IntervalMs = refract && !blur ? 20 : 24;
    }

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

    private PixelRect? LensRect()
    {
        try
        {
            if (!IsVisible || _hwnd == IntPtr.Zero) return null;
            if (Shell.Bounds.Width < 8 || Shell.Bounds.Height < 8) return null;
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
        catch { return null; }
    }

    private void StopLens()
    {
        try { _feeder?.Stop(); } catch { }
        GlassFx.SetBitmap(null);
        GlassFx.IsVisible = false;
        _glassBmp = null;
        _fillImage = null;
        _glassKey = "";
        if (_hwnd != IntPtr.Zero)
        {
            try
            {
                Glass.Disable(_hwnd);
            }
            catch { }
        }
    }

    private void BuildSections()
    {
        Sections.Children.Clear();
        var l = Lang;

        var general = NewSection(T("secGeneral"));
        var glassChk = Check(_cfg.Glass, v => { _cfg.Glass = v; _cfg.Save(); Saved(); RefreshGlass(); });
        glassChk.IsEnabled = _cfg.UiBackground == "none" && !_cfg.ProMode;
        general.Children.Add(Row(T("glass"), glassChk, T("glassHint")));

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
        var refractChk = Check(_cfg.Refract, v => { _cfg.Refract = v; _cfg.Save(); Saved(); RefreshGlass(); });
        refractChk.IsEnabled = _cfg.UiBackground == "none" && !_cfg.ProMode;
        general.Children.Add(Row(T("refract"), refractChk, T("refractHint")));
        var petBgCombo = Combo(new[] { "无背景", "液态玻璃" }, _cfg.PetBg == "none" ? "无背景" : "液态玻璃", v =>
        {
            _cfg.PetBg = v == "无背景" ? "none" : "glass";
            _cfg.Save();
            App.RefreshPetsLook();
            Saved();
        });
        general.Children.Add(Row(T("petBg"), petBgCombo, T("petBgHint")));
        var proRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var proChk = Check(_cfg.ProMode, v =>
        {
            _cfg.ProMode = v;
            if (v)
            {
                // 专业模式：必须不透明，且禁用折射/高斯模糊
                if (_cfg.UiBackground == "none") _cfg.UiBackground = "black";
                _cfg.Glass = false;
                _cfg.Refract = false;
            }
            _cfg.Save();
            Saved();
            RefreshGlass();
            BuildSections();
        });
        proChk.Content = T("proMode");
        proRow.Children.Add(proChk);
        var proBtn = new Button { Content = T("openProMode"), Height = 28, IsEnabled = _cfg.ProMode };
        proBtn.Click += (_, _) => App.OpenPro();
        proRow.Children.Add(proBtn);
        general.Children.Add(Row(T("proMode"), proRow, T("proModeHint")));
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
        if (_cfg.ProMode) { bgCodes.Remove("none"); bgNames.RemoveAt(0); }
        foreach (var id in PetAssets.PetIds) { bgCodes.Add(id); bgNames.Add(PetNames[id] + " 壁纸"); }
        var bgCombo = new ComboBox { Width = 240, ItemsSource = bgNames.ToArray(), SelectedIndex = Math.Max(0, bgCodes.IndexOf(_cfg.UiBackground)) };
        bgCombo.SelectionChanged += (_, _) =>
        {
            var i = bgCombo.SelectedIndex;
            if (i < 0 || i >= bgCodes.Count) return;
            _cfg.UiBackground = bgCodes[i];
            if (_cfg.UiBackground != "none")
            {
                // 折射/高斯模糊只对透明背景有意义，切到壁纸/纯色时自动关闭
                _cfg.Refract = false;
                _cfg.Glass = false;
            }
            _cfg.Save();
            Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, EffectiveGlass, true, _cfg.GlassLevel);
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
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("52,*,Auto,Auto,Auto"), Height = 56 };
                var img = new Image { Source = PetAssets.LoadIcon(id), Width = 44, Height = 44, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(img);
                var name = Text($"{PetNames[id]}   v1.0.0", 13.5, "#FF1C2433");
                Grid.SetColumn(name, 1);
                name.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(name);
                var chk = Check(_cfg.IsPetEnabled(id), v =>
                {
                    _cfg.SetPetEnabled(id, v);
                    _cfg.Save();
                    Saved();
                    App.SyncPets();
                    RefreshPets();
                });
                chk.Content = T("enable");
                chk.Margin = new Thickness(0, 0, 10, 0);
                Grid.SetColumn(chk, 2);
                chk.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(chk);
                var setBtn = new Button { Content = T("petSettings"), Height = 26, MinWidth = 52, Margin = new Thickness(0, 0, 6, 0) };
                Grid.SetColumn(setBtn, 3);
                setBtn.VerticalAlignment = VerticalAlignment.Center;
                setBtn.HorizontalAlignment = HorizontalAlignment.Center;
                setBtn.Click += (_, _) =>
                {
                    try { new PetSettingsWindow(_cfg, id).ShowDialog(this); } catch { }
                    App.RefreshPetsLook();
                };
                row.Children.Add(setBtn);
                var isBg = _cfg.UiBackground == id;
                var bgBtn = new Button { Content = isBg ? T("currentBg") : T("setAsBg"), Height = 26, MinWidth = 78, IsEnabled = !isBg };
                Grid.SetColumn(bgBtn, 4);
                bgBtn.HorizontalAlignment = HorizontalAlignment.Right;
                bgBtn.VerticalAlignment = VerticalAlignment.Center;
                bgBtn.Click += (_, _) =>
                {
                    _cfg.UiBackground = id;
                    // 设为背景时自动启用该角色，避免出现「当前背景但未启用」
                    _cfg.SetPetEnabled(id, true);
                    _cfg.Save();
                    Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, EffectiveGlass, true, _cfg.GlassLevel);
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
            var normal = Avalonia.Media.SolidColorBrush.Parse(GlassOn ? "#3DFFFFFF" : "#26FFFFFF");
            var hover = Avalonia.Media.SolidColorBrush.Parse(GlassOn ? "#5CFFFFFF" : "#40FFFFFF");
            var border = new Border
            {
                Background = normal,
                BorderBrush = Avalonia.Media.SolidColorBrush.Parse("#4DFFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 2, 0, 2),
                Child = g,
                Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.BrushTransition { Property = Border.BackgroundProperty, Duration = TimeSpan.FromMilliseconds(150) },
                },
            };
            border.PointerEntered += (_, _) => border.Background = hover;
            border.PointerExited += (_, _) => border.Background = normal;
            return border;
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
