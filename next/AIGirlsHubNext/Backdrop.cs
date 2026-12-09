using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AIGirlsHubNext;

/// <summary>界面背景：透明=玻璃/磨砂；黑/白=纯色；其余=对应角色立绘做背景。</summary>
public static class Backdrop
{
    /// <summary>iOS 液态玻璃的彩虹描边（近似：多色线性渐变 + 细高光）。</summary>
    private static IBrush Rainbow() => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#FF5F6D"), 0.00),
            new GradientStop(Color.Parse("#FFC371"), 0.18),
            new GradientStop(Color.Parse("#FFE066"), 0.34),
            new GradientStop(Color.Parse("#6BCB77"), 0.50),
            new GradientStop(Color.Parse("#4D96FF"), 0.66),
            new GradientStop(Color.Parse("#B983FF"), 0.82),
            new GradientStop(Color.Parse("#FF5F6D"), 1.00),
        },
    };

    public static void Apply(Image img, Border veil, string uiBackground, Border? shell = null, bool glass = true, bool lightShell = true)
    {
        try
        {
            if (shell is not null)
            {
                shell.BoxShadow = new BoxShadows(new BoxShadow
                {
                    OffsetX = 0, OffsetY = 10, Blur = 34, Spread = 0,
                    Color = Color.FromArgb(56, 0, 0, 0),
                });
            }

            switch (uiBackground)
            {
                case "none":
                    img.IsVisible = false;
                    if (shell is not null)
                    {
                        if (glass)
                        {
                            shell.Background = SolidColorBrush.Parse("#59FFFFFF");
                            shell.BorderBrush = SolidColorBrush.Parse("#33FFFFFF");
                            shell.BorderThickness = new Thickness(1);
                        }
                        else
                        {
                            // 关掉高斯模糊：更透的玻璃 + 彩虹描边（液态玻璃观感）
                            shell.Background = SolidColorBrush.Parse("#14FFFFFF");
                            shell.BorderBrush = Rainbow();
                            shell.BorderThickness = new Thickness(2.2);
                        }
                    }
                    veil.Background = SolidColorBrush.Parse("#00000000");
                    return;

                case "black":
                    img.IsVisible = false;
                    if (shell is not null)
                    {
                        shell.Background = SolidColorBrush.Parse("#E60B1220");
                        shell.BorderBrush = SolidColorBrush.Parse("#26FFFFFF");
                        shell.BorderThickness = new Thickness(1);
                    }
                    veil.Background = SolidColorBrush.Parse("#E60B1220");
                    return;

                case "white":
                    img.IsVisible = false;
                    if (shell is not null)
                    {
                        shell.Background = SolidColorBrush.Parse("#E6FFFFFF");
                        shell.BorderBrush = SolidColorBrush.Parse("#22000000");
                        shell.BorderThickness = new Thickness(1);
                    }
                    veil.Background = SolidColorBrush.Parse("#E6FFFFFF");
                    return;

                default:
                    var bmp = PetAssets.LoadEsports(uiBackground, 1200);
                    if (bmp is null) { img.IsVisible = false; veil.Background = SolidColorBrush.Parse("#00000000"); return; }
                    img.Source = bmp;
                    // 等比完整显示：不裁头去尾
                    img.Stretch = Stretch.Uniform;
                    img.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
                    img.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
                    img.IsVisible = true;
                    veil.Background = SolidColorBrush.Parse(lightShell ? "#26FFFFFF" : "#40102038");
                    if (shell is not null)
                    {
                        shell.Background = SolidColorBrush.Parse("#00FFFFFF");
                        if (glass)
                        {
                            shell.BorderBrush = SolidColorBrush.Parse("#33FFFFFF");
                            shell.BorderThickness = new Thickness(1);
                        }
                        else
                        {
                            shell.BorderBrush = Rainbow();
                            shell.BorderThickness = new Thickness(1.6);
                        }
                    }
                    return;
            }
        }
        catch { }
    }
}
