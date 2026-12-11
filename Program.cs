using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PiPLock;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, @"Local\PiPLock.Instance", out var first);
        if (!first) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new PiPLockContext());
    }
}

/// <summary>
/// A tray-only helper. It never injects code into the browser and only changes
/// top-level-window properties that Windows permits for another process.
/// </summary>
internal sealed class PiPLockContext : ApplicationContext
{
    private const int HotKeyId = 1;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint VkL = 0x4C;
    private const int GwlExStyle = -20;
    private const nint WsExTransparent = 0x00000020;
    private const nint WsExLayered = 0x00080000;
    private const nint WsExNoActivate = 0x08000000;
    private const nint LockStyleMask = WsExTransparent | WsExLayered | WsExNoActivate;
    private const uint LwaAlpha = 0x00000002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    private readonly NotifyIcon tray;
    private readonly HotKeyWindow hotKeyWindow;
    private readonly System.Windows.Forms.Timer guardTimer;
    private readonly ToolStripMenuItem statusItem;
    private readonly ToolStripMenuItem opacityMenu;
    private readonly ToolStripMenuItem startupItem;
    private int opacityPercent = 100;
    private const string SettingsKey = @"Software\PiPLock";
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private LockedWindow? locked;

    public PiPLockContext()
    {
        try
        {
            using var settings = Registry.CurrentUser.OpenSubKey(SettingsKey);
            if (settings?.GetValue("Opacity") is int saved && saved >= 10 && saved <= 100 && saved % 10 == 0) opacityPercent = saved;
        }
        catch (Exception) { /* Defaults remain usable. */ }
        var menu = new ContextMenuStrip();
        statusItem = new ToolStripMenuItem("No PiP locked") { Enabled = false };
        menu.Items.Add(statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Lock/Unlock (Ctrl+Alt+L)", null, (_, _) => ToggleLock());
        var choose = new ToolStripMenuItem("Choose detected PiP");
        choose.DropDownOpening += (_, _) => PopulateCandidates(choose);
        menu.Items.Add(choose);
        menu.Items.Add(new ToolStripSeparator());
        opacityMenu = new ToolStripMenuItem();
        for (int value = 100; value >= 10; value -= 10)
        {
            int percent = value;
            var item = new ToolStripMenuItem($"{percent}%" + (percent == 100 ? " (opaque)" : "")) { Tag = percent };
            item.Click += (_, _) => ChangeOpacity(percent);
            opacityMenu.DropDownItems.Add(item);
        }
        UpdateOpacityMenu();
        menu.Items.Add(opacityMenu);
        startupItem = new ToolStripMenuItem("Start with Windows");
        startupItem.Click += (_, _) => ToggleStartup();
        menu.Opening += (_, _) => RefreshStartup();
        RefreshStartup();
        menu.Items.Add(startupItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit (restore window)", null, (_, _) => ExitThread());

        tray = new NotifyIcon
        {
            Icon = SystemIcons.Shield,
            Text = "PiP Lock — Ctrl+Alt+L",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => ToggleLock();

        hotKeyWindow = new HotKeyWindow(ToggleLock);
        if (!Native.RegisterHotKey(hotKeyWindow.Handle, HotKeyId, ModControl | ModAlt, VkL))
            tray.ShowBalloonTip(5000, "PiP Lock", "Could not register the Ctrl+Alt+L hotkey. Another app may be using it.", ToolTipIcon.Warning);

        guardTimer = new System.Windows.Forms.Timer { Interval = 125 };
        guardTimer.Tick += (_, _) => EnforceLock();
        guardTimer.Start();
    }

    private void UpdateOpacityMenu()
    {
        opacityMenu.Text = $"PiP opacity: {opacityPercent}%";
        foreach (ToolStripMenuItem item in opacityMenu.DropDownItems)
            item.Checked = (int)item.Tag! == opacityPercent;
    }

    private void ChangeOpacity(int percent)
    {
        if (locked is { } state && !SetOpacity(state, percent))
        {
            tray.ShowBalloonTip(3000, "PiP Lock", "Could not change the opacity of this PiP window.", ToolTipIcon.Warning);
            return;
        }
        opacityPercent = percent;
        UpdateOpacityMenu();
        try
        {
            using var settings = Registry.CurrentUser.CreateSubKey(SettingsKey);
            settings.SetValue("Opacity", percent, RegistryValueKind.DWord);
        }
        catch (Exception) { tray.ShowBalloonTip(3000, "PiP Lock", "Could not save the opacity setting.", ToolTipIcon.Warning); }
    }

    private static string StartupCommand => $"\"{Environment.ProcessPath}\"";

    private void RefreshStartup()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupKey);
            startupItem.Checked = key?.GetValue("PiPLock") is string command && string.Equals(command, StartupCommand, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception) { startupItem.Checked = false; }
    }

    private void ToggleStartup()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(StartupKey);
            if (startupItem.Checked) key.DeleteValue("PiPLock", false);
            else key.SetValue("PiPLock", StartupCommand, RegistryValueKind.String);
            RefreshStartup();
        }
        catch (Exception) { tray.ShowBalloonTip(3000, "PiP Lock", "Could not change the startup setting.", ToolTipIcon.Warning); }
    }

    private void PopulateCandidates(ToolStripMenuItem menu)
    {
        menu.DropDownItems.Clear();
        var candidates = FindPiPWindows();
        if (candidates.Count == 0)
        {
            var emptyItem = menu.DropDownItems.Add("Open a Chrome or Edge PiP window first.");
            emptyItem.Enabled = false;
            return;
        }
        foreach (var candidate in candidates)
        {
            var item = menu.DropDownItems.Add($"{candidate.Browser}: {candidate.Title}");
            item.Click += (_, _) => Lock(candidate.Handle);
        }
    }

    private void ToggleLock()
    {
        if (locked is not null) { Unlock(); return; }
        var windows = FindPiPWindows();
        var foreground = Native.GetForegroundWindow();
        var target = windows.FirstOrDefault(w => w.Handle == foreground) ?? windows.FirstOrDefault();
        if (target is null)
        {
            tray.ShowBalloonTip(3000, "PiP Lock", "No Chrome/Edge PiP window found to lock.", ToolTipIcon.Info);
            return;
        }
        Lock(target.Handle);
    }

    private void Lock(nint handle)
    {
        if (locked?.Handle == handle) return;
        Unlock();
        if (!Native.IsWindow(handle) || !Native.GetWindowRect(handle, out var rect)) return;

        Native.GetWindowThreadProcessId(handle, out var pid);
        var oldExStyle = Native.GetWindowLongPtr(handle, GwlExStyle);
        LayeredAttributes? originalLayered = null;
        if ((oldExStyle & WsExLayered) != 0 && Native.GetLayeredWindowAttributes(handle, out var colorKey, out var alpha, out var flags))
            originalLayered = new LayeredAttributes(colorKey, alpha, flags);
        var state = new LockedWindow(handle, rect, oldExStyle, pid, Native.IsWindowEnabled(handle), originalLayered);
        // Layered + transparent is the documented mouse hit-test pass-through combination.
        // Do not overwrite pre-existing layered-window alpha/color-key settings.
        if (!ApplyInputLock(state))
        {
            Restore(state);
            tray.ShowBalloonTip(4000, "PiP Lock", "Could not block input. The window was restored.", ToolTipIcon.Warning);
            return;
        }
        locked = state;
        if (opacityPercent != 100 && !SetOpacity(state, opacityPercent))
            tray.ShowBalloonTip(3000, "PiP Lock", "This PiP window does not support opacity changes.", ToolTipIcon.Warning);
        statusItem.Text = "PiP locked — Ctrl+Alt+L to unlock";
        tray.ShowBalloonTip(2000, "PiP Lock", "Mouse input blocked and position/size locked.", ToolTipIcon.Info);
    }

    private static bool IsSameWindow(LockedWindow state) =>
        Native.IsWindow(state.Handle) && Native.GetWindowThreadProcessId(state.Handle, out var pid) != 0 && pid == state.ProcessId;

    private bool ApplyInputLock(LockedWindow state)
    {
        if (!IsSameWindow(state)) return false;
        var currentStyle = Native.GetWindowLongPtr(state.Handle, GwlExStyle);
        if ((currentStyle & LockStyleMask) != LockStyleMask)
        {
            Native.SetWindowLongPtr(state.Handle, GwlExStyle, currentStyle | LockStyleMask);
            if ((Native.GetWindowLongPtr(state.Handle, GwlExStyle) & LockStyleMask) != LockStyleMask) return false;
        }
        if ((currentStyle & WsExLayered) == 0 && !Native.SetLayeredWindowAttributes(state.Handle, 0, ToAlpha(opacityPercent), LwaAlpha)) return false;
        // Also prevent user keyboard and mouse input if the browser still has focus.
        if (Native.IsWindowEnabled(state.Handle)) Native.EnableWindow(state.Handle, false);
        return !Native.IsWindowEnabled(state.Handle);
    }

    private static byte ToAlpha(int percent) => (byte)Math.Round(255 * percent / 100.0);

    private static bool SetOpacity(LockedWindow state, int percent)
    {
        if (!IsSameWindow(state)) return false;
        if ((state.OriginalExStyle & WsExLayered) != 0)
        {
            if (state.OriginalLayered is not { } original) return false;
            var alpha = (original.Flags & LwaAlpha) != 0 ? (byte)Math.Round(original.Alpha * percent / 100.0) : ToAlpha(percent);
            return Native.SetLayeredWindowAttributes(state.Handle, original.ColorKey, alpha, original.Flags | LwaAlpha);
        }
        return Native.SetLayeredWindowAttributes(state.Handle, 0, ToAlpha(percent), LwaAlpha);
    }

    private static void Restore(LockedWindow state)
    {
        if (!IsSameWindow(state)) return;
        var currentStyle = Native.GetWindowLongPtr(state.Handle, GwlExStyle);
        Native.SetWindowLongPtr(state.Handle, GwlExStyle, (currentStyle & ~LockStyleMask) | (state.OriginalExStyle & LockStyleMask));
        if (state.OriginalLayered is { } original)
            Native.SetLayeredWindowAttributes(state.Handle, original.ColorKey, original.Alpha, original.Flags);
        if (state.WasEnabled) Native.EnableWindow(state.Handle, true);
    }

    private void EnforceLock()
    {
        if (locked is not { } state) return;
        if (!IsSameWindow(state)) { Unlock(false); return; }
        if (!ApplyInputLock(state)) { Unlock(false); tray.ShowBalloonTip(3000, "PiP Lock", "Input blocking could not be kept, so the lock was released.", ToolTipIcon.Warning); return; }
        if (Native.GetWindowRect(state.Handle, out var current) && current == state.Bounds) return;
        Native.SetWindowPos(state.Handle, 0, state.Bounds.Left, state.Bounds.Top,
            state.Bounds.Width, state.Bounds.Height, SwpNoZOrder | SwpNoActivate);
    }

    private void Unlock(bool notify = true)
    {
        if (locked is not { } state) return;
        Restore(state);
        locked = null;
        statusItem.Text = "No PiP locked";
        if (notify) tray.ShowBalloonTip(1500, "PiP Lock", "Unlocked and restored the original window style.", ToolTipIcon.Info);
    }

    private static List<PiPWindow> FindPiPWindows()
    {
        var results = new List<PiPWindow>();
        Native.EnumWindows((handle, _) =>
        {
            // PiP ownership differs between Chromium releases, so do not reject an owned top-level window.
            if (!Native.IsWindowVisible(handle)) return true;
            Native.GetWindowThreadProcessId(handle, out var pid);
            try
            {
                using var process = Process.GetProcessById((int)pid);
                var browser = process.ProcessName.ToLowerInvariant();
                if (browser is not ("chrome" or "msedge")) return true;
                var title = Native.WindowText(handle);
                if (title.Contains("picture-in-picture", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("picture in picture", StringComparison.OrdinalIgnoreCase) ||
                    title.Equals("pip", StringComparison.OrdinalIgnoreCase))
                    results.Add(new PiPWindow(handle, browser == "msedge" ? "Edge" : "Chrome", title));
            }
            catch (ArgumentException) { /* Process closed while enumerating. */ }
            return true;
        }, 0);
        return results;
    }

    protected override void ExitThreadCore()
    {
        guardTimer.Stop();
        Unlock(false);
        Native.UnregisterHotKey(hotKeyWindow.Handle, HotKeyId);
        hotKeyWindow.Dispose();
        tray.Visible = false;
        tray.Dispose();
        base.ExitThreadCore();
    }

    private sealed record LayeredAttributes(uint ColorKey, byte Alpha, uint Flags);
    private sealed record LockedWindow(nint Handle, Native.RECT Bounds, nint OriginalExStyle, uint ProcessId, bool WasEnabled, LayeredAttributes? OriginalLayered);
    private sealed record PiPWindow(nint Handle, string Browser, string Title);
}

internal sealed class HotKeyWindow : NativeWindow, IDisposable
{
    private const int WmHotKey = 0x0312;
    private readonly Action onHotKey;

    public HotKeyWindow(Action onHotKey)
    {
        this.onHotKey = onHotKey;
        CreateHandle(new CreateParams());
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotKey) onHotKey();
        base.WndProc(ref m);
    }

    public void Dispose() => DestroyHandle();
}

internal static class Native
{
    internal delegate bool EnumWindowsProc(nint hWnd, nint lParam);
    [StructLayout(LayoutKind.Sequential)] internal readonly record struct RECT(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hWnd);
    [DllImport("user32.dll")] internal static extern bool IsWindow(nint hWnd);
    [DllImport("user32.dll")] internal static extern bool IsWindowEnabled(nint hWnd);
    [DllImport("user32.dll")] internal static extern bool EnableWindow(nint hWnd, bool enable);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool SetLayeredWindowAttributes(nint hWnd, uint colorKey, byte alpha, uint flags);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool GetLayeredWindowAttributes(nint hWnd, out uint colorKey, out byte alpha, out uint flags);
    [DllImport("user32.dll")] internal static extern nint GetWindow(nint hWnd, uint command);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hWnd, char[] text, int maxCount);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hWnd, out RECT rect);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] internal static extern nint GetWindowLongPtr(nint hWnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] internal static extern nint SetWindowLongPtr(nint hWnd, int index, nint value);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint hWnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint hWnd, int id);

    internal static string WindowText(nint handle)
    {
        var buffer = new char[512];
        var length = GetWindowText(handle, buffer, buffer.Length);
        return length <= 0 ? string.Empty : new string(buffer, 0, length);
    }
}
