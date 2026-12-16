using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AIGirlsHubNext.Core;

namespace AIGirlsHubNext;

/// <summary>单只 AI 娘的个性设置：状态1/状态2/电竞、粒子、音效、碎碎念（独立保存）。</summary>
public sealed class PetSettingsWindow : Window
{
    private static readonly System.Collections.Generic.Dictionary<string, string> PetNames = new()
    {
        ["whale"] = "DeepSeek 娘", ["neko"] = "Gemini 娘", ["glm"] = "GLM 娘",
        ["grok"] = "Grok 娘", ["kimi"] = "Kimi 娘", ["qwen"] = "千问",
        ["mimo"] = "MIMO", ["gptniang"] = "GPT 娘", ["xiaoke"] = "小克",
    };

    private readonly ConfigStore _cfg;
    private readonly string _id;

    public PetSettingsWindow() : this(App.Config ?? ConfigStore.Load(), "neko") { }

    public PetSettingsWindow(ConfigStore cfg, string petId)
    {
        _cfg = cfg;
        _id = petId;
        Title = (PetNames.TryGetValue(petId, out var n) ? n : petId) + " · 角色设置";
        Width = 380;
        Height = 480;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.Parse("#F6F8FC"));
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;

        var name = PetNames.TryGetValue(petId, out var nm) ? nm : petId;
        var root = new StackPanel { Margin = new Thickness(24, 20), Spacing = 12 };

        root.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(Color.Parse("#1C2433")),
        });
        root.Children.Add(new TextBlock
        {
            Text = "这些设置只对这只角色生效，独立保存。",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#6B7A90")),
        });

        root.Children.Add(new TextBlock { Text = "形象", FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#43536A")), Margin = new Thickness(0, 6, 0, 0) });
        var variant = _cfg.GetPetVariant(petId);
        var group = "pet-variant-" + petId;
        root.Children.Add(Radio("状态1（Q 版）", variant == "form1", group, () => SetVariant("form1")));
        root.Children.Add(Radio("状态2", variant == "form2", group, () => SetVariant("form2")));
        root.Children.Add(Radio("电竞", variant == "esports", group, () => SetVariant("esports")));

        root.Children.Add(new TextBlock { Text = "行为", FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#43536A")), Margin = new Thickness(0, 8, 0, 0) });
        root.Children.Add(Check("粒子", _cfg.GetPetParticles(petId), v =>
        {
            _cfg.SetPetParticles(_id, v);
            _cfg.Save();
            App.RefreshPetsLook();
        }));
        root.Children.Add(Check("点击音效", _cfg.GetPetSound(petId), v =>
        {
            _cfg.SetPetSound(_id, v);
            _cfg.Save();
        }));
        root.Children.Add(Check("碎碎念（点击冒泡）", _cfg.GetPetMutter(petId), v =>
        {
            _cfg.SetPetMutter(_id, v);
            _cfg.Save();
        }));

        var done = new Button { Content = "完成", Height = 32, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 88 };
        done.Click += (_, _) => Close();
        root.Children.Add(done);

        Content = root;
    }

    private void SetVariant(string v)
    {
        _cfg.SetPetVariant(_id, v);
        _cfg.Save();
        App.RefreshPetsLook();
    }

    private static RadioButton Radio(string text, bool isChecked, string group, Action onChange)
    {
        var rb = new RadioButton { Content = text, IsChecked = isChecked, GroupName = group, FontSize = 13 };
        rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true) onChange(); };
        return rb;
    }

    private Control Check(string text, bool isChecked, Action<bool> onChange)
    {
        var cb = new CheckBox { Content = text, IsChecked = isChecked, FontSize = 13 };
        cb.IsCheckedChanged += (_, _) => onChange(cb.IsChecked == true);
        return cb;
    }
}
