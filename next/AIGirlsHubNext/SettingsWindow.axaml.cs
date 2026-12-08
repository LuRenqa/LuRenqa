using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using AIGirlsHubNext.Core;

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

    public SettingsWindow() : this(App.Config ?? ConfigStore.Load()) { }

    public SettingsWindow(ConfigStore cfg)
    {
        _cfg = cfg;
        InitializeComponent();
        Title = I18n.T("appTitle", Lang);
        TitleText.Text = I18n.T("appTitle", Lang);
        SubText.Text = "F0.0.1-alpha（Avalonia / Skia）· settings.json v9";
        CloseBtn.Click += (_, _) => Close();
        MinBtn.Click += (_, _) => WindowState = WindowState.Minimized;
        QuitBtn.Click += (_, _) => Environment.Exit(0);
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
        BuildSections();
    }

    private void BuildSections()
    {
        Sections.Children.Clear();
        var l = Lang;

        // ── 通用 ──
        var general = NewSection("通用 / General");
        general.Children.Add(Row("液态玻璃", Check(_cfg.Glass, v => { _cfg.Glass = v; _cfg.Save(); Saved(); }), "关掉后窗口为浅色实底"));
        general.Children.Add(Row("启动打开设置", Check(_cfg.OpenOnStart, v => { _cfg.OpenOnStart = v; _cfg.Save(); Saved(); }), "关掉则只进托盘"));
        var temps = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        temps.Children.Add(Combo(new[] { "65", "70", "75", "80", "85", "90", "95" }, (Math.Clamp(_cfg.AlertCpu, 65, 95)).ToString(),
            v => { _cfg.AlertCpu = int.Parse(v); _cfg.Save(); Saved(); }));
        temps.Children.Add(Text("°C  CPU    ", 12.5));
        temps.Children.Add(Combo(new[] { "65", "70", "75", "80", "85", "90", "95" }, (Math.Clamp(_cfg.AlertGpu, 65, 95)).ToString(),
            v => { _cfg.AlertGpu = int.Parse(v); _cfg.Save(); Saved(); }));
        temps.Children.Add(Text("°C  GPU", 12.5));
        general.Children.Add(Row("温度提示", temps, "超过这个温度桌宠提醒（性能监控开着时生效）"));
        Sections.Children.Add(general);

        // ── API Key ──
        var api = NewSection("API Key / 余额");
        var keyRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var keyBox = new TextBox { Width = 320, PasswordChar = '•', Watermark = "sk-...（留空表示不填）" };
        keyBox.Text = string.IsNullOrEmpty(_cfg.ApiKey) ? "" : _cfg.ApiKey;
        keyRow.Children.Add(keyBox);
        var saveBtn = new Button { Content = "保存并测试", Height = 30 };
        keyRow.Children.Add(saveBtn);
        var apiStatus = Text("", 11.5, "#FF6B7688");
        saveBtn.Click += (_, _) =>
        {
            var v = (keyBox.Text ?? "").Trim();
            if (v.Length > 0 && !v.StartsWith("sk-", StringComparison.OrdinalIgnoreCase))
            {
                apiStatus.Text = "格式不对：DeepSeek Key 以 sk- 开头";
                return;
            }
            _cfg.SetApiKey(v);
            _cfg.Save();
            apiStatus.Text = v.Length == 0 ? "已清空（不再请求余额）" : "已加密保存（DPAPI）";
        };
        api.Children.Add(Row("Key", keyRow, ""));
        api.Children.Add(apiStatus);
        Sections.Children.Add(api);

        // ── 语言 / 界面背景 ──
        var ui = NewSection("语言 / 界面背景");
        var langCombo = new ComboBox { Width = 200, ItemsSource = new[] { "简体中文", "繁體中文", "English" }, SelectedIndex = Lang switch { "zh-TW" => 1, "en" => 2, _ => 0 } };
        langCombo.SelectionChanged += (_, _) =>
        {
            _cfg.Lang = langCombo.SelectedIndex switch { 1 => "zh-TW", 2 => "en", _ => "zh-CN" };
            _cfg.Save();
            Reopen();
        };
        ui.Children.Add(Row("语言", langCombo, "切换后设置界面与桌宠都会重建"));

        var bgCodes = new List<string> { "none", "black", "white" };
        var bgNames = new List<string> { "透明（现在这样）", "黑色", "白色" };
        foreach (var id in PetAssets.PetIds) { bgCodes.Add(id); bgNames.Add(PetNames[id] + " 壁纸"); }
        var bgCombo = new ComboBox { Width = 240, ItemsSource = bgNames.ToArray(), SelectedIndex = Math.Max(0, bgCodes.IndexOf(_cfg.UiBackground)) };
        bgCombo.SelectionChanged += (_, _) =>
        {
            var i = bgCombo.SelectedIndex;
            if (i < 0 || i >= bgCodes.Count) return;
            _cfg.UiBackground = bgCodes[i];
            _cfg.Save();
            Saved();
        };
        ui.Children.Add(Row("界面背景", bgCombo, "透明 = 磨砂玻璃；选角色 = 用立绘做背景"));
        Sections.Children.Add(ui);

        // ── 九只角色 ──
        var pets = NewSection("九只 AI 娘");
        var bulk = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var allOn = new Button { Content = "全部开启", Height = 28 };
        var allOff = new Button { Content = "全部关闭", Height = 28 };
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
                var icon = PetAssets.LoadIcon(id);
                var img = new Image { Source = icon, Width = 44, Height = 44, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(img);
                var name = Text($"{PetNames[id]}   v1.0.0", 13.5, "#FF1C2433");
                Grid.SetColumn(name, 1);
                name.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(name);
                var chk = Check(_cfg.IsPetEnabled(id), v => { _cfg.SetPetEnabled(id, v); _cfg.Save(); Saved(); });
                chk.Content = "启用";
                Grid.SetColumn(chk, 2);
                chk.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(chk);
                var bgBtn = new Button { Content = _cfg.UiBackground == id ? "当前背景" : "设为背景", Height = 26, IsEnabled = _cfg.UiBackground != id };
                Grid.SetColumn(bgBtn, 3);
                bgBtn.VerticalAlignment = VerticalAlignment.Center;
                bgBtn.Click += (_, _) =>
                {
                    _cfg.UiBackground = id;
                    _cfg.Save();
                    Saved();
                    BuildSections();
                };
                row.Children.Add(bgBtn);
                listPanel.Children.Add(row);
            }
        }

        allOn.Click += (_, _) => { foreach (var id in PetAssets.PetIds) _cfg.SetPetEnabled(id, true); _cfg.Save(); Saved(); RefreshPets(); };
        allOff.Click += (_, _) => { foreach (var id in PetAssets.PetIds) _cfg.SetPetEnabled(id, false); _cfg.Save(); Saved(); RefreshPets(); };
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

    private void Saved()
    {
        FootText.Text = "已保存 · " + DateTime.Now.ToString("HH:mm:ss") + " · settings.json (v9)";
    }

    // ── 小工具 ─────────────────────────────────────────────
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

    private static Control Row(string label, Control control, string hint)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("120,*"), MinHeight = 34 };
        var lb = Text(label, 13, "#FF3A4658");
        g.Children.Add(lb);
        var holder = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        holder.Children.Add(control);
        Grid.SetColumn(holder, 1);
        if (!string.IsNullOrEmpty(hint)) holder.Children.Add(Text(hint, 11.5, "#FF7A8598"));
        g.Children.Add(holder);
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
        cb.SelectionChanged += (_, _) =>
        {
            if (cb.SelectedItem is string s) onChange(s);
        };
        return cb;
    }
}
