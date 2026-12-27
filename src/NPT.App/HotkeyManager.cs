using System;
using System.Collections.Generic;
using System.Windows.Input;
using System.Windows.Interop;

namespace NPT.App;

/// <summary>以 RegisterHotKey 註冊全域熱鍵（遊戲在前景時也有效），訊息由隱藏的訊息視窗接收。</summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _handlers = new();
    private int _nextId = 1;

    public HotkeyManager()
    {
        var p = new HwndSourceParameters("NPT.Hotkeys") { WindowStyle = 0, ParentWindow = new IntPtr(-3) }; // HWND_MESSAGE
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
    }

    /// <returns>false 表示熱鍵已被其他程式佔用。</returns>
    public bool Register(ModifierKeys modifiers, Key key, Action handler)
    {
        uint mods = Native.MOD_NOREPEAT;
        if (modifiers.HasFlag(ModifierKeys.Control)) mods |= Native.MOD_CONTROL;
        if (modifiers.HasFlag(ModifierKeys.Shift)) mods |= Native.MOD_SHIFT;
        if (modifiers.HasFlag(ModifierKeys.Alt)) mods |= Native.MOD_ALT;

        int id = _nextId++;
        if (!Native.RegisterHotKey(_source.Handle, id, mods, (uint)KeyInterop.VirtualKeyFromKey(key)))
            return false;
        _handlers[id] = handler;
        return true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY && _handlers.TryGetValue(wParam.ToInt32(), out var h))
        {
            h();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _handlers.Keys) Native.UnregisterHotKey(_source.Handle, id);
        _handlers.Clear();
        _source.Dispose();
    }
}
