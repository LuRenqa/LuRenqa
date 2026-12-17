using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using AIGirlsHubNext.Core;

namespace AIGirlsHubNext;

/// <summary>单只 AI 娘的详细个性设置：形象、大小、音效、碎碎念（独立保存）。</summary>
public sealed class PetSettingsWindow : Window
{
    private static readonly Dictionary<string, string> PetNames = new()
    {
        ["whale"] = "DeepSeek 娘", ["neko"] = "Gemini 娘", ["glm"] = "GLM 娘",
        ["grok"] = "Grok 娘", ["kimi"] = "Kimi 娘", ["qwen"] = "千问",
        ["mimo"] = "MIMO", ["gptniang"] = "GPT 娘", ["xiaoke"] = "小克",
    };

    private static readonly (string Label, string Family)[] Fonts =
    {
        ("自动（按 AI娘）", ""),
        ("微软雅黑", "Microsoft YaHei"),
        ("宋体", "SimSun"),
        ("楷体", "KaiTi"),
        ("仿宋", "FangSong"),
        ("黑体", "SimHei"),
        ("幼圆", "YouYuan"),
        ("等线", "DengXian"),
        ("微软正黑", "Microsoft JhengHei"),
        ("华文楷体", "STKaiti"),
    };

    private readonly ConfigStore _cfg;
    private readonly string _id;
    private readonly StackPanel _root = new() { Margin = new Thickness(24, 20), Spacing = 10 };
    private string _pick;

    public PetSettingsWindow() : this(App.Config ?? ConfigStore.Load(), "neko") { }

    public PetSettingsWindow(ConfigStore cfg, string petId)
    {
        _id = petId;
        _cfg = cfg;
        _pick = _cfg.GetPetSoundPick(petId);
        Title = (PetNames.TryGetValue(petId, out var n) ? n : petId) + " · 角色设置";
        Width = 460;
        Height = 760;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.Parse("#F6F8FC"));
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;

        var name = PetNames.TryGetValue(petId, out var nm) ? nm : petId;
        _root.Children.Add(Header(name, 18, "#1C2433"));
        _root.Children.Add(Header("这些设置只对这只角色生效，独立保存。", 12, "#6B7A90"));

        // ── 形象 ──
        _root.Children.Add(SectionTitle("形象"));
        var variant = _cfg.GetPetVariant(petId);
        var group = "pet-variant-" + petId;
        _root.Children.Add(Radio("状态1（Q 版）", variant == "form1", group, () => SetVariant("form1")));
        _root.Children.Add(Radio("状态2", variant == "form2", group, () => SetVariant("form2")));
        _root.Children.Add(Radio("电竞", variant == "esports", group, () => SetVariant("esports")));

        // ── 大小 ──
        _root.Children.Add(SectionTitle("大小"));
        _root.Children.Add(SliderRow("AI最大大小",
            SizeLevel(_cfg.GetPetSize(petId)), 1, 20, 1, "级",
            v => { _cfg.SetPetSize(_id, LevelSize((int)Math.Round(v))); _cfg.Save(); App.RefreshPetsPersonal(); }));

        _root.Children.Add(SliderRow("文本框大小",
            TextLevel(_cfg.GetPetTextScale(petId)), 1, 20, 1, "级",
            v => { _cfg.SetPetTextScale(_id, LevelText((int)Math.Round(v))); _cfg.Save(); App.RefreshPetsPersonal(); }));

        // ── 音效设置 ──
        _root.Children.Add(SectionTitle("音效设置"));
        _root.Children.Add(CheckBoxRow("开启点击音效", _cfg.GetPetSound(petId), v =>
        {
            _cfg.SetPetSound(_id, v);
            _cfg.Save();
        }));

        _root.Children.Add(SliderRow("音量",
            _cfg.GetPetVolume(petId) * 100, 0, 100, 5, "%",
            v =>
            {
                _cfg.SetPetVolume(_id, v / 100.0);
                _cfg.Save();
            }));

        var presets = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 2) };
        foreach (var pct in new[] { 25, 50, 75, 100 })
        {
            var btn = new Button { Content = pct + "%", Height = 26, MinWidth = 52, FontSize = 12 };
            var p = pct;
            btn.Click += (_, _) =>
            {
                _cfg.SetPetVolume(_id, p / 100.0);
                _cfg.Save();
                Sound.PlayClick(_id, _pick, p / 100.0);
            };
            presets.Children.Add(btn);
        }
        _root.Children.Add(presets);

        _root.Children.Add(Header("音效片段", 12, "#43536A"));
        var nowText = Header("当前音效：" + ClipLabel(_pick, cfg, petId), 12, "#2A5DB0");
        _root.Children.Add(nowText);

        var clips = Sound.ListClips(petId);
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = 118 };
        void RebuildClips()
        {
            wrap.Children.Clear();
            if (clips.Count == 0)
            {
                wrap.Children.Add(Header("（该角色素材目录里没有 mp3/wav）", 11, "#8A97A8"));
                return;
            }
            foreach (var c in clips)
            {
                var btn = new ToggleButton
                {
                    Content = ShortClip(c) + (c.Equals(_pick, StringComparison.OrdinalIgnoreCase) ? " ✓" : ""),
                    IsChecked = c.Equals(_pick, StringComparison.OrdinalIgnoreCase),
                    Height = 26,
                    FontSize = 11,
                    Margin = new Thickness(0, 0, 4, 4),
                };
                var cc = c;
                btn.Click += (_, _) =>
                {
                    _pick = cc;
                    _cfg.SetPetSoundPick(_id, cc);
                    _cfg.Save();
                    nowText.Text = "当前音效：" + cc;
                    Sound.PlayClick(_id, cc, _cfg.GetPetVolume(_id));
                    RebuildClips();
                };
                wrap.Children.Add(btn);
            }
        }
        RebuildClips();
        _root.Children.Add(wrap);

        var test = new Button { Content = "试听按压音效", Height = 30, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 110 };
        test.Click += (_, _) => Sound.PlayClick(_id, _pick, _cfg.GetPetVolume(_id));
        _root.Children.Add(test);

        // ── 碎碎念设置 ──
        _root.Children.Add(SectionTitle("碎碎念设置"));
        _root.Children.Add(CheckBoxRow("碎碎念：开启", _cfg.GetPetMutter(petId), v =>
        {
            _cfg.SetPetMutter(_id, v);
            _cfg.Save();
        }));

        _root.Children.Add(SliderRow("等待时间",
            _cfg.GetPetMutterWait(petId), 10, 600, 10, "s",
            v => { _cfg.SetPetMutterWait(_id, v); _cfg.Save(); App.RefreshPetsPersonal(); }));

        var fontRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        fontRow.Children.Add(Header("字体", 12, "#43536A"));
        var fontCombo = new ComboBox { Width = 170, FontSize = 12 };
        foreach (var f in Fonts) fontCombo.Items.Add(f.Label);
        var curFont = _cfg.GetPetMutterFont(petId);
        var fi = Array.FindIndex(Fonts, f => f.Family == curFont);
        fontCombo.SelectedIndex = fi >= 0 ? fi : 0;
        fontCombo.SelectionChanged += (_, _) =>
        {
            var i = fontCombo.SelectedIndex;
            if (i < 0 || i >= Fonts.Length) return;
            _cfg.SetPetMutterFont(_id, Fonts[i].Family);
            _cfg.Save();
            App.RefreshPetsPersonal();
        };
        fontRow.Children.Add(fontCombo);
        _root.Children.Add(fontRow);

        _root.Children.Add(CheckBoxRow("温度提醒：开启", _cfg.GetPetAlertOn(petId), v =>
        {
            _cfg.SetPetAlertOn(_id, v);
            _cfg.Save();
        }));

        _root.Children.Add(Header("点击下面的句子可勾选 / 取消（只影响这只 AI娘）", 12, "#6B7A90"));
        var lines = PetAssets.MutterLines().ToList();
        var off = new HashSet<string>(_cfg.GetPetMutterOff(petId));
        var linesPanel = new StackPanel { Spacing = 2 };
        foreach (var line in lines)
        {
            var cb = new CheckBox
            {
                Content = line,
                IsChecked = !off.Contains(line),
                FontSize = 12,
                Margin = new Thickness(0),
            };
            var ln = line;
            cb.IsCheckedChanged += (_, _) =>
            {
                if (cb.IsChecked == true) off.Remove(ln); else off.Add(ln);
                _cfg.SetPetMutterOff(_id, off.ToArray());
                _cfg.Save();
            };
            linesPanel.Children.Add(cb);
        }
        var linesScroll = new ScrollViewer
        {
            Height = 170,
            Content = linesPanel,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        _root.Children.Add(linesScroll);

        var done = new Button { Content = "完成", Height = 32, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 88 };
        done.Click += (_, _) => Close();
        _root.Children.Add(done);

        Content = new ScrollViewer
        {
            Content = _root,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };

        // 窗口打开时立即把保存的个性设置套到桌宠上
        App.RefreshPetsPersonal();
    }

    private static string ClipLabel(string pick, ConfigStore cfg, string petId)
        => string.IsNullOrWhiteSpace(pick) ? "默认（D1）" : pick;

    private static string ShortClip(string name)
        => name.Length <= 15 ? name : name[..14] + "…";

    private static int SizeLevel(double size)
        => Math.Clamp((int)Math.Round((size - 140) / 31.0), 1, 20);

    private static double LevelSize(int level)
        => 140 + Math.Clamp(level, 1, 20) * 31.0;

    private static int TextLevel(double ts)
        => Math.Clamp((int)Math.Round((ts - 0.7) / 0.0684) + 1, 1, 20);

    private static double LevelText(int level)
        => 0.7 + (Math.Clamp(level, 1, 20) - 1) * 0.0684;

    private void SetVariant(string v)
    {
        _cfg.SetPetVariant(_id, v);
        _cfg.Save();
        App.RefreshPetsLook();
    }

    private static TextBlock Header(string text, double size, string color) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = size >= 16 ? FontWeight.SemiBold : FontWeight.Normal,
        Foreground = new SolidColorBrush(Color.Parse(color)),
        TextWrapping = TextWrapping.Wrap,
    };

    private static TextBlock SectionTitle(string text) => new()
    {
        Text = text,
        FontSize = 13,
        FontWeight = FontWeight.SemiBold,
        Foreground = new SolidColorBrush(Color.Parse("#2A5DB0")),
        Margin = new Thickness(0, 8, 0, 0),
    };

    private static CheckBox CheckBoxRow(string text, bool on, Action<bool> onChange)
    {
        var cb = new CheckBox { Content = text, IsChecked = on, FontSize = 13 };
        cb.IsCheckedChanged += (_, _) => onChange(cb.IsChecked == true);
        return cb;
    }

    private static RadioButton Radio(string text, bool isChecked, string group, Action onChange)
    {
        var rb = new RadioButton { Content = text, IsChecked = isChecked, GroupName = group, FontSize = 13 };
        rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true) onChange(); };
        return rb;
    }

    private static Control SliderRow(string label, double value, double min, double max, double step, string unit, Action<double> onChange)
    {
        var row = new StackPanel { Spacing = 2 };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#43536A")), Width = 110, VerticalAlignment = VerticalAlignment.Center });
        var val = new TextBlock { Text = value.ToString("0.#") + unit, FontSize = 12, Width = 52, VerticalAlignment = VerticalAlignment.Center };
        head.Children.Add(val);
        var minus = new Button { Content = "−", Width = 30, Height = 24, FontSize = 12, Padding = new Thickness(0) };
        var plus = new Button { Content = "+", Width = 30, Height = 24, FontSize = 12, Padding = new Thickness(0) };
        head.Children.Add(minus);
        head.Children.Add(plus);
        row.Children.Add(head);

        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            Value = Math.Clamp(value, min, max),
        };
        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property is null || e.Property.Name != "Value") return;
            var v = slider.Value;
            val.Text = v.ToString("0.#") + unit;
            onChange(v);
        };
        minus.Click += (_, _) => slider.Value = Math.Max(min, slider.Value - step);
        plus.Click += (_, _) => slider.Value = Math.Min(max, slider.Value + step);
        row.Children.Add(slider);
        return row;
    }
}
