using JinnTiles.Native;

namespace JinnTiles.Core;

/// <summary>Reports when the user starts and stops dragging any window, and when focus changes.</summary>
internal sealed class WindowEvents : IDisposable
{
    readonly Win32.WinEventProc _proc; // Held in a field so the GC cannot collect the callback.
    readonly nint[] _hooks;

    public event Action<nint>? DragStarted;
    public event Action<nint>? DragEnded;
    public event Action? ForegroundChanged;

    public WindowEvents()
    {
        _proc = OnEvent;
        nint Hook(uint from, uint to) => Win32.SetWinEventHook(from, to, 0, _proc, 0, 0, Win32.WINEVENT_SKIPOWNPROCESS);
        _hooks = [Hook(Win32.EVENT_SYSTEM_MOVESIZESTART, Win32.EVENT_SYSTEM_MOVESIZEEND), Hook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND)];
    }

    void OnEvent(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0) return;
        switch (evt)
        {
            case Win32.EVENT_SYSTEM_MOVESIZESTART: DragStarted?.Invoke(hwnd); break;
            case Win32.EVENT_SYSTEM_MOVESIZEEND: DragEnded?.Invoke(hwnd); break;
            case Win32.EVENT_SYSTEM_FOREGROUND: ForegroundChanged?.Invoke(); break;
        }
    }

    public void Dispose() { foreach (var h in _hooks) Win32.UnhookWinEvent(h); }
}
