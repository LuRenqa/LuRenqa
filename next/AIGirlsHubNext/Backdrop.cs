using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AIGirlsHubNext;

/// <summary>
/// 界面背景（液态玻璃）分层：
/// L0 取样/染色 → L1 高光层（由 <see cref="Specular"/> 负责，跟随指针）→ L2 外壳（成对描边 + 内阴影 + 外阴影）。
/// 透明度档位 clear/normal/solid 保证浅色壁纸下正文可读。
/// </summary>
public static class Backdrop
{
    /// <summary>iOS 液态玻璃的高光边：上亮下暗，靠成对描边营造厚度。</summary>
    private static IBrush EdgeHighlight() => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#EDFFFFFF"), 0.00),
            new GradientStop(Color.Parse("#A8FFFFFF"), 0.20),
            new GradientStop(Color.Parse("#33FFFFFF"), 0.55),
            new GradientStop(Color.Parse("#8CFFFFFF"), 1.00),
        },
    };

    /// <summary>成对描边 + 内阴影 + 外阴影：没有这层，玻璃就像一块塑料板。</summary>
    public static void ApplyShell(Border shell, bool strong = true)
    {
        var topLine = new BoxShadow { OffsetX = 0, OffsetY = 1, Blur = 0, Spread = 0, IsInset = true, Color = Color.Parse("#3DFFFFFF") };
        shell.BoxShadow = new BoxShadows(topLine, new[]
        {
            new BoxShadow { OffsetX = 0, OffsetY = -1, Blur = 0, Spread = 0, IsInset = true, Color = Color.Parse("#1F000000") },
            new BoxShadow { OffsetX = 0, OffsetY = 2, Blur = strong ? 18 : 10, Spread = 0, IsInset = true, Color = Color.Parse("#14000000") },
            new BoxShadow { OffsetX = 0, OffsetY = 10, Blur = 36, Spread = -2, Color = Color.Parse("#3D000000") },
        });
    }

    /// <summary>档位映射：clear=几乎全透 / normal=默认 / solid=可读优先。</summary>
    private static (byte bg, byte border) Tint(string level, bool glassOn) => level switch
    {
        "clear" => glassOn ? ((byte)0x24, (byte)0x2E) : ((byte)0x14, (byte)0x38),
        "solid" => ((byte)0xD9, (byte)0x3D),
        _ => glassOn ? ((byte)0x59, (byte)0x33) : ((byte)0x1F, (byte)0x33),
    };

    /// <summary>折射玻璃的染色（压在透镜层之上，保证文字可读）。</summary>
    public static Color TintColor(string level, bool glassOn)
    {
        var (a, _) = Tint(string.IsNullOrWhiteSpace(level) ? "normal" : level, glassOn);
        return Color.FromArgb(a, 0xFF, 0xFF, 0xFF);
    }

    public static void Apply(Image img, Border veil, string uiBackground, Border? shell = null,
                             bool glass = true, bool lightShell = true, string level = "normal")
    {
        try
        {
            if (shell is not null) ApplyShell(shell);
            var lv = string.IsNullOrWhiteSpace(level) ? "normal" : level;
            var (bgA, bdA) = Tint(lv, glass);
            var bg = Color.FromArgb(bgA, 0xFF, 0xFF, 0xFF);
            var bd = Color.FromArgb(bdA, 0xFF, 0xFF, 0xFF);

            switch (uiBackground)
            {
                case "none":
                    img.IsVisible = false;
                    if (shell is not null)
                    {
                        shell.Background = new SolidColorBrush(bg);
                        if (glass)
                        {
                            shell.BorderBrush = new SolidColorBrush(bd);
                            shell.BorderThickness = new Thickness(1);
                        }
                        else
                        {
                            // 关掉高斯模糊：更透的玻璃，交给高光边表达厚度
                            shell.Background = new SolidColorBrush(Color.FromArgb(lv == "solid" ? (byte)0x40 : (byte)0x12, 0xFF, 0xFF, 0xFF));
                            shell.BorderBrush = EdgeHighlight();
                            shell.BorderThickness = new Thickness(1.2);
                        }
                    }
                    veil.Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
                    return;

                case "black":
                case "white":
                {
                    var solid = uiBackground == "black" ? Color.Parse("#E60B1220") : Color.Parse("#E6FFFFFF");
                    img.IsVisible = false;
                    if (shell is not null)
                    {
                        shell.Background = new SolidColorBrush(solid);
                        shell.BorderBrush = new SolidColorBrush(uiBackground == "black" ? Color.Parse("#26FFFFFF") : Color.Parse("#22000000"));
                        shell.BorderThickness = new Thickness(1);
                    }
                    veil.Background = new SolidColorBrush(solid);
                    return;
                }

                default:
                {
                    var bmp = PetAssets.LoadBackground(uiBackground, 1920) ?? PetAssets.LoadEsports(uiBackground, 1200);
                    if (bmp is null)
                    {
                        img.IsVisible = false;
                        veil.Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
                        return;
                    }
                    img.Source = bmp;
                    img.Stretch = Stretch.UniformToFill;                 // beta 版：立绘铺满整个窗口
                    img.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
                    img.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
                    img.IsVisible = true;
                    veil.Background = new SolidColorBrush(lightShell
                        ? Color.FromArgb(lv == "clear" ? (byte)0x14 : (byte)0x26, 0xFF, 0xFF, 0xFF)
                        : Color.FromArgb(0x40, 0x10, 0x20, 0x38));
                    if (shell is not null)
                    {
                        shell.Background = new SolidColorBrush(Color.FromArgb(0, 0xFF, 0xFF, 0xFF));
                        if (glass)
                        {
                            shell.BorderBrush = new SolidColorBrush(bd);
                            shell.BorderThickness = new Thickness(1);
                        }
                        else
                        {
                            shell.BorderBrush = EdgeHighlight();
                            shell.BorderThickness = new Thickness(1.2);
                        }
                    }
                    return;
                }
            }
        }
        catch { }
    }
}
