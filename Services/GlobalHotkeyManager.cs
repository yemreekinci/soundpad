using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Soundpad.Services;

/// <summary>
/// Manages system-wide Win32 hotkeys (RegisterHotKey) so sounds can be triggered
/// while gaming or talking on Discord without focusing the Soundpad window.
/// </summary>
public sealed class GlobalHotkeyManager : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private IntPtr _hwnd;
    private HwndSource? _hwndSource;
    private int _nextId = 1000;
    private readonly Dictionary<int, Action> _handlers = new();
    private bool _isSuspended;

    public void Attach(Window window)
    {
        var helper = new WindowInteropHelper(window);
        _hwnd = helper.EnsureHandle();
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);
    }

    public bool Register(uint modifiers, int virtualKey, Action callback)
    {
        if (_hwnd == IntPtr.Zero || virtualKey == 0) return false;

        int id = _nextId++;
        bool ok = RegisterHotKey(_hwnd, id, modifiers | MOD_NOREPEAT, (uint)virtualKey);
        if (ok)
        {
            _handlers[id] = callback;
        }
        return ok;
    }

    public void UnregisterAll()
    {
        if (_hwnd == IntPtr.Zero) return;
        foreach (var id in _handlers.Keys)
        {
            UnregisterHotKey(_hwnd, id);
        }
        _handlers.Clear();
        _nextId = 1000;
    }

    public void SetSuspended(bool suspended)
    {
        _isSuspended = suspended;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && !_isSuspended)
        {
            int id = wParam.ToInt32();
            if (_handlers.TryGetValue(id, out var action))
            {
                handled = true;
                action.Invoke();
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
        _hwnd = IntPtr.Zero;
    }
}
