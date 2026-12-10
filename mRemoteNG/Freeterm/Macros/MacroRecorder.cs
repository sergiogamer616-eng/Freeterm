using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace mRemoteNG.Freeterm.Macros
{
    /// <summary>
    /// Records what is typed into one terminal window. While recording, a low-level keyboard
    /// hook sees every key press; only those made while the terminal has the keyboard are
    /// kept, and nothing is ever blocked or changed. Create, start and stop it on the UI thread.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class MacroRecorder : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_CAPITAL = 0x14;
        private const int VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LMENU = 0xA4, VK_RMENU = 0xA5;

        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct GUITHREADINFO
        {
            public int cbSize;
            public uint flags;
            public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
            public RECT rcCaret;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookExW(int idHook, HookProc callback, IntPtr module, uint threadId);

        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string moduleName);

        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        private static extern bool IsChild(IntPtr parent, IntPtr window);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int virtualKey);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint threadId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ToUnicodeEx(uint virtualKey, uint scanCode, byte[] keyState, StringBuilder buffer, int bufferSize, uint flags, IntPtr layout);

        private readonly IntPtr _terminal;
        private readonly List<MacroStep> _steps = new();
        private readonly StringBuilder _text = new();
        private readonly HookProc _callback; // kept in a field: the hook holds no reference the collector can see
        private IntPtr _hook;

        public MacroRecorder(IntPtr terminalWindow)
        {
            _terminal = terminalWindow;
            _callback = OnKey;
        }

        public bool IsRecording => _hook != IntPtr.Zero;

        /// <summary>Number of keystrokes kept so far.</summary>
        public int KeyCount { get; private set; }

        public void Start()
        {
            if (IsRecording) return;
            using Process process = Process.GetCurrentProcess();
            using ProcessModule module = process.MainModule;
            _hook = SetWindowsHookExW(WH_KEYBOARD_LL, _callback, GetModuleHandleW(module?.ModuleName), 0);
            if (_hook == IntPtr.Zero)
                throw new InvalidOperationException("Windows refused the keyboard hook (error " + Marshal.GetLastWin32Error() + ").");
        }

        /// <summary>Stops recording and returns what was typed.</summary>
        public List<MacroStep> Stop()
        {
            if (_hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }

            FlushText();
            return new List<MacroStep>(_steps);
        }

        private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (code >= 0 && (wParam.ToInt64() == WM_KEYDOWN || wParam.ToInt64() == WM_SYSKEYDOWN) && TerminalHasKeyboard())
                {
                    KBDLLHOOKSTRUCT key = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                    Record(key.vkCode, key.scanCode);
                }
            }
            catch (Exception)
            {
                // A hook must never throw into Windows; a key that cannot be read is simply not recorded.
            }

            return CallNextHookEx(_hook, code, wParam, lParam);
        }

        private bool TerminalHasKeyboard()
        {
            if (GetForegroundWindow() == _terminal) return true;
            GUITHREADINFO info = new() { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
            if (!GetGUIThreadInfo(0, ref info)) return false;
            return info.hwndFocus == _terminal || (info.hwndFocus != IntPtr.Zero && IsChild(_terminal, info.hwndFocus));
        }

        private static bool Down(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

        private void Record(uint virtualKey, uint scanCode)
        {
            bool control = Down(VK_CONTROL), alt = Down(VK_MENU);
            // Right Alt (AltGr) arrives as Ctrl+Alt and produces characters such as | @ # on many layouts.
            bool altGr = control && alt;

            MacroKey? special = SpecialKey(virtualKey);
            if (special.HasValue && !alt)
            {
                Add(MacroStep.Press(special.Value));
                return;
            }

            if (control && !altGr)
            {
                if (virtualKey is >= 0x41 and <= 0x5A) Add(MacroStep.Ctrl((char)virtualKey));
                return;
            }

            if (alt && !altGr) return; // Alt combinations belong to the window, not to the shell.

            byte[] state = new byte[256];
            foreach (int modifier in new[] { VK_SHIFT, VK_LSHIFT, VK_RSHIFT, VK_CONTROL, VK_LCONTROL, VK_RCONTROL, VK_MENU, VK_LMENU, VK_RMENU })
                if (Down(modifier)) state[modifier] = 0x80;
            if ((GetKeyState(VK_CAPITAL) & 1) != 0) state[VK_CAPITAL] = 1;

            uint thread = GetWindowThreadProcessId(_terminal, out _);
            StringBuilder buffer = new(8);
            // Flag 4 leaves the keyboard's dead-key state alone, so accents typed for real still work.
            int count = ToUnicodeEx(virtualKey, scanCode, state, buffer, buffer.Capacity, 4, GetKeyboardLayout(thread));
            if (count <= 0) return;
            for (int i = 0; i < count && i < buffer.Length; i++)
            {
                char c = buffer[i];
                if (c < 0x20 || c == 0x7F) continue;
                _text.Append(c);
                KeyCount++;
            }
        }

        private static MacroKey? SpecialKey(uint virtualKey) => virtualKey switch
        {
            0x0D => MacroKey.Enter, 0x09 => MacroKey.Tab, 0x1B => MacroKey.Escape, 0x08 => MacroKey.Backspace,
            0x2E => MacroKey.Delete, 0x2D => MacroKey.Insert, 0x26 => MacroKey.Up, 0x28 => MacroKey.Down,
            0x25 => MacroKey.Left, 0x27 => MacroKey.Right, 0x24 => MacroKey.Home, 0x23 => MacroKey.End,
            0x21 => MacroKey.PageUp, 0x22 => MacroKey.PageDown,
            >= 0x70 and <= 0x7B => MacroKey.F1 + (int)(virtualKey - 0x70),
            _ => null,
        };

        private void Add(MacroStep step)
        {
            FlushText();
            _steps.Add(step);
            KeyCount++;
        }

        private void FlushText()
        {
            if (_text.Length == 0) return;
            _steps.Add(MacroStep.Type(_text.ToString()));
            _text.Clear();
        }

        public void Dispose()
        {
            if (_hook == IntPtr.Zero) return;
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
