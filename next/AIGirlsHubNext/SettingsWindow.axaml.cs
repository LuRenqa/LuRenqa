using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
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
        Title = T("appTitle");
        TitleText.Text = T("appTitle");
        SubText.Text = "F0.0.1-alpha（Avalonia / Skia）· settings.json v9";
        CloseBtn.Click += (_, _) => Close();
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
                Shell.Margin = new Thickness(max ? 0 : 10);
                Shell.CornerRadius = new CornerRadius(max ? 0 : 18);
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
        Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, _cfg.Glass);
        Opened += (_, _) =>
        {
            try
            {
                var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (hwnd != IntPtr.Zero)
                {
                    if (_cfg.Glass) { var mode = Glass.Apply(hwnd); } else Glass.Disable(hwnd);
                    UpdateLens();
                    // iOS 液态玻璃：外壳做半透明白，磨砂交给系统
                    if (_cfg.UiBackground == "none") Shell.Background = Avalonia.Media.SolidColorBrush.Parse("#59FFFFFF");
                }
            }
            catch { }
        };
        BuildSections();
        Closed += (_, _) => {  };
    }

    private void RefreshGlass()
    {
        Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, _cfg.Glass);
        UpdateLens();
        try
        {
            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (hwnd == IntPtr.Zero) return;
            if (_cfg.Glass) Glass.Apply(hwnd); else Glass.Disable(hwnd);
        }
        catch { }
    }

    private bool LensOn => !_cfg.Glass && _cfg.UiBackground == "none";

    private void UpdateLens()
    {
        if (!LensOn) return;
        // 实时透明：不使用冻结截图，窗口直接透出桌面
        BgImage.IsVisible = false;
    }

    private void BuildSections()
    {
        Sections.Children.Clear();
        var l = Lang;

        var general = NewSection(T("secGeneral"));
        general.Children.Add(Row(T("glass"), Check(_cfg.Glass, v => { _cfg.Glass = v; _cfg.Save(); Saved(); RefreshGlass(); }), T("glassHint")));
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
            Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, _cfg.Glass);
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
                    Backdrop.Apply(BgImage, Veil, _cfg.UiBackground, Shell, _cfg.Glass);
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

        // 液态玻璃（无高斯模糊）：每一行内容各自套一个玻璃小框
        if (!_cfg.Glass)
        {
            return new Border
            {
                Background = Avalonia.Media.SolidColorBrush.Parse("#26FFFFFF"),
                BorderBrush = Avalonia.Media.SolidColorBrush.Parse("#33FFFFFF"),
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
        var cb = new ComboBox { Width = 90, ItemsSource = items, SelectedIndex = Math.Max(0, Array.IndexOf(items, selected)) };
        cb.SelectionChanged += (_, _) => { if (cb.SelectedItem is string s) onChange(s); };
        return cb;
    }
}
