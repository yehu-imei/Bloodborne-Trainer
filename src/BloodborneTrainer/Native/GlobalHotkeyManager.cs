using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace BloodborneTrainer.Native;

public sealed class GlobalHotkeyManager : IDisposable
{
    public const int WM_HOTKEY = 0x0312;

    public const uint MOD_NONE = 0x0000;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly IntPtr _hwnd;
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _callbacks = new();
    private readonly List<(int id, uint mod, uint vk, Action cb)> _featureHotkeys = new();
    private bool _featureHotkeysRegistered;
    private int _nextId = 100;

    public const int MASTER_TOGGLE_ID = 9999;
    public bool HotkeysEnabled { get; private set; } = true;

    public GlobalHotkeyManager(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd) ?? throw new InvalidOperationException("Failed to obtain HwndSource.");
        _source.AddHook(WndProc);
    }

    public void RegisterMasterToggle(Action onMasterToggle)
    {
        _callbacks[MASTER_TOGGLE_ID] = onMasterToggle;
        // Ctrl + Shift + Home (VK_HOME = 0x24)
        RegisterHotKey(_hwnd, MASTER_TOGGLE_ID, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, 0x24);
    }

    public void AddFeatureHotkey(uint modifiers, uint vk, Action callback)
    {
        int id = _nextId++;
        _callbacks[id] = callback;
        _featureHotkeys.Add((id, modifiers | MOD_NOREPEAT, vk, callback));
        if (HotkeysEnabled)
            RegisterHotKey(_hwnd, id, modifiers | MOD_NOREPEAT, vk);
        _featureHotkeysRegistered = HotkeysEnabled;
    }

    public bool ToggleFeatureHotkeys()
    {
        HotkeysEnabled = !HotkeysEnabled;
        if (HotkeysEnabled && !_featureHotkeysRegistered)
        {
            foreach (var hk in _featureHotkeys)
                RegisterHotKey(_hwnd, hk.id, hk.mod, hk.vk);
            _featureHotkeysRegistered = true;
        }
        else if (!HotkeysEnabled && _featureHotkeysRegistered)
        {
            foreach (var hk in _featureHotkeys)
                UnregisterHotKey(_hwnd, hk.id);
            _featureHotkeysRegistered = false;
        }
        return HotkeysEnabled;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_callbacks.TryGetValue(id, out Action? cb))
            {
                cb.Invoke();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        _source.RemoveHook(WndProc);
        UnregisterHotKey(_hwnd, MASTER_TOGGLE_ID);
        foreach (var hk in _featureHotkeys)
            UnregisterHotKey(_hwnd, hk.id);
        _callbacks.Clear();
    }
}
