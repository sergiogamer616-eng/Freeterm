using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace mRemoteNG.Freeterm.Macros
{
    /// <summary>
    /// Replays a macro into a terminal window by posting it the same messages the keyboard
    /// would: characters as WM_CHAR, navigation and function keys as WM_KEYDOWN/WM_KEYUP.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class MacroPlayer
    {
        private const uint WM_KEYDOWN = 0x0100;
        private const uint WM_KEYUP = 0x0101;
        private const uint WM_CHAR = 0x0102;

        /// <summary>Pause after each Enter, so the remote program is ready for what comes next.</summary>
        public const int DelayAfterEnterMs = 250;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKeyW(uint code, uint mapType);

        /// <summary>The virtual key code that stands for a macro key.</summary>
        public static int VirtualKey(MacroKey key) => key switch
        {
            MacroKey.Enter => 0x0D, MacroKey.Tab => 0x09, MacroKey.Escape => 0x1B, MacroKey.Backspace => 0x08,
            MacroKey.Delete => 0x2E, MacroKey.Insert => 0x2D, MacroKey.Up => 0x26, MacroKey.Down => 0x28,
            MacroKey.Left => 0x25, MacroKey.Right => 0x27, MacroKey.Home => 0x24, MacroKey.End => 0x23,
            MacroKey.PageUp => 0x21, MacroKey.PageDown => 0x22,
            _ => 0x70 + (key - MacroKey.F1),
        };

        private static bool IsExtended(MacroKey key) => key is MacroKey.Delete or MacroKey.Insert or MacroKey.Up or MacroKey.Down
            or MacroKey.Left or MacroKey.Right or MacroKey.Home or MacroKey.End or MacroKey.PageUp or MacroKey.PageDown;

        /// <summary>Plays the steps into the window. Blocks while it runs: call it from a worker thread.</summary>
        public static void Play(IntPtr window, IReadOnlyList<MacroStep> steps, CancellationToken cancel)
        {
            foreach (MacroStep step in steps)
            {
                cancel.ThrowIfCancellationRequested();
                if (!IsWindow(window)) throw new InvalidOperationException("The terminal was closed while the macro was running.");

                switch (step.Kind)
                {
                    case MacroStepKind.Text:
                        foreach (char c in step.Text ?? string.Empty)
                        {
                            Post(window, WM_CHAR, c, 0);
                            // A short breath every character keeps long texts in order on slow links.
                            Thread.Sleep(2);
                        }

                        break;
                    case MacroStepKind.Control:
                        Post(window, WM_CHAR, step.Letter - 64, 0);
                        break;
                    case MacroStepKind.Key:
                        PressKey(window, step.Key);
                        if (step.Key == MacroKey.Enter) Sleep(DelayAfterEnterMs, cancel);
                        break;
                    case MacroStepKind.Wait:
                        Sleep(step.Milliseconds, cancel);
                        break;
                }
            }
        }

        private static void PressKey(IntPtr window, MacroKey key)
        {
            int virtualKey = VirtualKey(key);
            long scan = MapVirtualKeyW((uint)virtualKey, 0) & 0xFF;
            long down = 1 | (scan << 16) | (IsExtended(key) ? 1L << 24 : 0);
            long up = down | (1L << 30) | (1L << 31);
            Post(window, WM_KEYDOWN, virtualKey, down);
            Post(window, WM_KEYUP, virtualKey, up);
        }

        private static void Post(IntPtr window, uint message, int wParam, long lParam)
        {
            if (!PostMessageW(window, message, new IntPtr(wParam), new IntPtr(lParam)))
                throw new InvalidOperationException("The terminal did not accept the keystrokes.");
        }

        private static void Sleep(int milliseconds, CancellationToken cancel)
        {
            if (milliseconds > 0 && cancel.WaitHandle.WaitOne(milliseconds)) cancel.ThrowIfCancellationRequested();
        }
    }
}
