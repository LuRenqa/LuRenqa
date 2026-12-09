using System;
using Avalonia.Controls;
using Avalonia.Platform;

namespace AIGirlsHubNext;

/// <summary>窗口/任务栏图标（来自 Assets/app.ico）。</summary>
public static class Icons
{
    private static WindowIcon? _cached;

    public static WindowIcon? Load()
    {
        if (_cached is not null) return _cached;
        try
        {
            _cached = new WindowIcon(AssetLoader.Open(new Uri("avares://AIGirlsHubNext/Assets/app.ico")));
        }
        catch { }
        return _cached;
    }
}
