using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static OmniCard.Personal.Native;

namespace OmniCard.Personal;

/// <summary>One item of the tray menu; a null <see cref="Text"/> is a separator.</summary>
internal sealed record TrayMenuItem(string? Text, Action? OnClick = null, bool Checked = false, bool Enabled = true)
{
    public static readonly TrayMenuItem Separator = new((string?)null);
}

/// <summary>
/// The notification-area icon, on a hidden message-only window that owns the launcher's UI thread.
/// Everything that touches it runs on that thread: other threads hand work over with <see cref="Post"/>.
/// A left click raises <see cref="Clicked"/>; a right click shows the menu <see cref="BuildMenu"/> returns.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class TrayIcon : IDisposable
{
    private const uint CallbackMessage = WM_APP + 1;
    private const uint InvokeMessage = WM_APP + 2;
    private const uint IconId = 1;
    private const string WindowClass = "OmniCardPersonalTray";

    private static TrayIcon? s_current;

    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly nint _hwnd;
    private readonly nint _icon;
    private readonly uint _taskbarCreated;
    private string _tooltip;
    private bool _added;

    public event Action? Clicked;
    public Func<IReadOnlyList<TrayMenuItem>>? BuildMenu { get; set; }
    /// <summary>Errors from posted work and menu actions; the default shows a message box.</summary>
    public Action<Exception>? OnError { get; set; }

    public TrayIcon(string tooltip)
    {
        if (s_current is not null)
            throw new InvalidOperationException("Only one tray icon per process.");
        s_current = this;
        _tooltip = tooltip;
        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");

        var instance = GetModuleHandleW(null);
        fixed (char* className = WindowClass)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = instance,
                lpszClassName = className,
            };
            if (RegisterClassExW(&wc) == 0)
                throw new InvalidOperationException($"RegisterClassEx failed ({Marshal.GetLastPInvokeError()}).");
            _hwnd = CreateWindowExW(0, className, className, 0, 0, 0, 0, 0, HWND_MESSAGE, 0, instance, 0);
        }
        if (_hwnd == 0)
            throw new InvalidOperationException($"CreateWindowEx failed ({Marshal.GetLastPInvokeError()}).");

        _icon = LoadOwnIcon();
        Add();
    }

    /// <summary>Runs the message loop until <see cref="Quit"/>.</summary>
    public void Run()
    {
        MSG msg;
        while (GetMessageW(&msg, 0, 0, 0) > 0)
        {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
    }

    /// <summary>Ends <see cref="Run"/>. Call on the UI thread (or through <see cref="Post"/>).</summary>
    public void Quit() => PostQuitMessage(0);

    /// <summary>Runs <paramref name="action"/> on the UI thread. Safe from any thread.</summary>
    public void Post(Action action)
    {
        _posted.Enqueue(action);
        PostMessageW(_hwnd, InvokeMessage, 0, 0);
    }

    public void SetTooltip(string tooltip)
    {
        _tooltip = tooltip;
        var data = NewData(NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIconW(NIM_MODIFY, &data);
    }

    /// <summary>A Windows notification from the tray icon.</summary>
    public void ShowNotification(string title, string text, bool isError = false)
    {
        var data = NewData(NIF_INFO);
        CopyTo(text, data.szInfo, 256);
        CopyTo(title, data.szInfoTitle, 64);
        data.dwInfoFlags = isError ? NIIF_ERROR : NIIF_INFO;
        Shell_NotifyIconW(NIM_MODIFY, &data);
    }

    /// <summary>A message box in front of everything (the launcher has no window of its own).</summary>
    public int MessageBox(string text, uint type) =>
        MessageBoxW(0, text, Text.AppName, type | MB_SETFOREGROUND | MB_TOPMOST);

    public void Dispose()
    {
        if (_added)
        {
            var data = NewData(0);
            Shell_NotifyIconW(NIM_DELETE, &data);
            _added = false;
        }
        if (_icon != 0)
            DestroyIcon(_icon);
        DestroyWindow(_hwnd);
        s_current = null;
    }

    private void Add()
    {
        var data = NewData(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        _added = Shell_NotifyIconW(NIM_ADD, &data);
    }

    private NOTIFYICONDATAW NewData(uint flags)
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = _hwnd,
            uID = IconId,
            uFlags = flags,
            uCallbackMessage = CallbackMessage,
            hIcon = _icon,
        };
        CopyTo(_tooltip, data.szTip, 128);
        return data;
    }

    private static nint LoadOwnIcon()
    {
        nint large = 0, small = 0;
        var path = Environment.ProcessPath;
        if (path is not null)
            ExtractIconExW(path, 0, &large, &small, 1);
        if (large != 0 && small != 0)
            DestroyIcon(large);
        return small != 0 ? small : large;
    }

    private void ShowMenu()
    {
        var items = BuildMenu?.Invoke() ?? [];
        var menu = CreatePopupMenu();
        try
        {
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.Text is null)
                    AppendMenuW(menu, MF_SEPARATOR, 0, null);
                else
                    AppendMenuW(menu, MF_STRING | (item.Checked ? MF_CHECKED : 0) | (item.Enabled ? 0 : MF_GRAYED),
                        (nuint)(i + 1), item.Text);
            }
            if (items.Count > 0 && items[0].Text is not null)
                SetMenuDefaultItem(menu, 1, 0);

            POINT point;
            GetCursorPos(&point);
            // Without this the menu doesn't close when the user clicks elsewhere (documented Win32 quirk).
            SetForegroundWindow(_hwnd);
            var chosen = TrackPopupMenuEx(menu, TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY, point.X, point.Y, _hwnd, 0);
            PostMessageW(_hwnd, WM_NULL, 0, 0);
            if (chosen > 0 && chosen <= items.Count)
                items[chosen - 1].OnClick?.Invoke();
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private void Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            if (OnError is not null)
                OnError(ex);
            else
                MessageBox(ex.Message, MB_OK | MB_ICONERROR);
        }
    }

    private nint Handle(uint msg, nint wParam, nint lParam)
    {
        if (msg == CallbackMessage)
        {
            switch ((uint)(lParam & 0xFFFF))
            {
                case WM_LBUTTONUP:
                case NIN_BALLOONUSERCLICK:
                    Guarded(() => Clicked?.Invoke());
                    break;
                case WM_RBUTTONUP:
                case WM_CONTEXTMENU:
                    Guarded(ShowMenu);
                    break;
            }
            return 0;
        }
        if (msg == InvokeMessage)
        {
            while (_posted.TryDequeue(out var action))
                Guarded(action);
            return 0;
        }
        if (msg == _taskbarCreated && _taskbarCreated != 0)
        {
            // Explorer restarted: the icon is gone until added again.
            Add();
            return 0;
        }
        return DefWindowProcW(_hwnd, msg, wParam, lParam);
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            var current = s_current;
            if (current is not null && current._hwnd == hwnd)
                return current.Handle(msg, wParam, lParam);
        }
        catch
        {
            // Never let an exception cross into Win32.
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}
