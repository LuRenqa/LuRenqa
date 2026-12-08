using System;
using System.Threading;

namespace AIGirlsHubNext.Core;

/// <summary>单实例：同名互斥体；第二次启动直接退出（后续可改成唤醒已有实例）。</summary>
public sealed class SingleInstance : IDisposable
{
    private Mutex? _mutex;

    public bool IsFirst { get; private set; }

    public SingleInstance(string name)
    {
        try
        {
            _mutex = new Mutex(true, name, out var createdNew);
            IsFirst = createdNew;
        }
        catch
        {
            IsFirst = true; // 拿不到互斥体时不阻止启动
        }
    }

    public void Dispose()
    {
        try
        {
            if (_mutex is null) return;
            if (IsFirst) _mutex.ReleaseMutex();
            _mutex.Dispose();
        }
        catch { }
        _mutex = null;
    }
}
