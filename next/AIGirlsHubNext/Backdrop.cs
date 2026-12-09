using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AIGirlsHubNext;

/// <summary>界面背景：透明=磨砂；黑/白=纯色；其余=对应角色立绘做背景。</summary>
public static class Backdrop
{
    public static void Apply(Image img, Border veil, string uiBackground, Border? shell = null, bool lightShell = true)
    {
        try
        {
            switch (uiBackground)
            {
                case "none":
                    img.IsVisible = false;
                    if (shell is not null) shell.Background = SolidColorBrush.Parse(lightShell ? "#59FFFFFF" : "#C0FFFFFF");
                    veil.Background = SolidColorBrush.Parse("#00000000");
                    return;
                case "black":
                    img.IsVisible = false;
                    if (shell is not null) shell.Background = SolidColorBrush.Parse("#F20B1220");
                    veil.Background = SolidColorBrush.Parse("#FF0B1220");
                    return;
                case "white":
                    img.IsVisible = false;
                    if (shell is not null) shell.Background = SolidColorBrush.Parse("#F2FFFFFF");
                    veil.Background = SolidColorBrush.Parse("#FFFFFFFF");
                    return;
                default:
                    var bmp = PetAssets.LoadEsports(uiBackground, 900);
                    if (bmp is null) { img.IsVisible = false; veil.Background = SolidColorBrush.Parse("#00000000"); return; }
                    img.Source = bmp;
                    img.IsVisible = true;
                    veil.Background = SolidColorBrush.Parse(lightShell ? "#B8F2F5FA" : "#C0102038");
                    if (shell is not null) shell.Background = SolidColorBrush.Parse(lightShell ? "#00FFFFFF" : "#00FFFFFF");
                    return;
            }
        }
        catch { }
    }
}
