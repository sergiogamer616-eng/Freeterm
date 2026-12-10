using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using mRemoteNG.App;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.UI.Forms;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>
    /// Ctrl + mouse wheel over a terminal changes its font size. PuTTY cannot be told a new font
    /// from outside, so the new size is written to a scratch saved session and loaded through
    /// PuTTY's own "Change Settings" dialog, which is driven off-screen.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class TerminalZoom : IDisposable
    {
        public const int MinSize = 6, MaxSize = 48;
        private const string ScratchSession = "Freeterm-zoom";
        private const int WH_MOUSE_LL = 14, WM_MOUSEWHEEL = 0x020A, VK_CONTROL = 0x11, GA_ROOT = 2, GA_ROOTOWNER = 3;
        private const uint WM_SYSCOMMAND = 0x0112, IDM_RECONF = 0x50;

        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public int X, Y;
            public uint MouseData, Flags, Time;
            public IntPtr ExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookExW(int id, HookProc callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string name);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, int flags);
        [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr window, StringBuilder name, int max);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);

        private readonly System.Windows.Forms.Form _owner;
        private readonly HookProc _callback;
        private readonly System.Windows.Forms.Timer _settle = new() { Interval = 220 };
        private readonly Dictionary<IntPtr, int> _sizes = new();
        private IntPtr _hook;
        private IntPtr _target;
        private int _pendingSteps;
        private bool _applying;

        public TerminalZoom(System.Windows.Forms.Form owner)
        {
            _owner = owner;
            _callback = OnMouse;
            // Several notches in a row become one change, applied when the wheel rests.
            _settle.Tick += (_, _) => { _settle.Stop(); Apply(); };
        }

        public void Start()
        {
            if (_hook != IntPtr.Zero) return;
            using Process process = Process.GetCurrentProcess();
            using ProcessModule module = process.MainModule;
            _hook = SetWindowsHookExW(WH_MOUSE_LL, _callback, GetModuleHandleW(module?.ModuleName), 0);
        }

        /// <summary>The size after turning the wheel: one point per notch, kept within sensible limits.</summary>
        public static int NextSize(int current, int notches) => Math.Clamp(current + notches, MinSize, MaxSize);

        private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (code >= 0 && wParam.ToInt64() == WM_MOUSEWHEEL && (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0)
                {
                    MSLLHOOKSTRUCT mouse = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                    IntPtr window = WindowFromPoint(new Point(mouse.X, mouse.Y));
                    if (IsOurTerminal(window))
                    {
                        short delta = (short)(mouse.MouseData >> 16);
                        if (window != _target) _pendingSteps = 0;
                        _target = window;
                        _pendingSteps += Math.Sign(delta);
                        _settle.Stop();
                        _settle.Start();
                        return new IntPtr(1); // the terminal must not also scroll
                    }
                }
            }
            catch (Exception)
            {
                // A hook must never throw into Windows.
            }

            return CallNextHookEx(_hook, code, wParam, lParam);
        }

        private bool IsOurTerminal(IntPtr window)
        {
            if (window == IntPtr.Zero || !_owner.IsHandleCreated) return false;
            // An embedded terminal keeps some of a top-level window's traits, so ask in every way Windows offers.
            IntPtr owner = _owner.Handle;
            if (GetAncestor(window, GA_ROOT) != owner && GetAncestor(window, GA_ROOTOWNER) != owner && !IsChild(owner, window)) return false;
            StringBuilder name = new(32);
            GetClassNameW(window, name, name.Capacity);
            return name.ToString().Equals("PuTTY", StringComparison.OrdinalIgnoreCase);
        }

        // The saved PuTTY session the terminal was started from; "Default Settings" when it cannot be told.
        private static string SourceSession(IntPtr terminal)
        {
            ConnectionInfo connection = FrmMain.Default.SelectedConnection;
            if (connection?.OpenConnections != null)
                foreach (ProtocolBase protocol in connection.OpenConnections)
                    if (protocol is PuttyBase putty && putty.PuttyHandle == terminal && !string.IsNullOrWhiteSpace(connection.PuttySession)) return RegistryName(connection.PuttySession);
            return RegistryName("Default Settings");
        }

        /// <summary>A session name as PuTTY writes it as a registry key: anything unusual becomes %XX.</summary>
        public static string RegistryName(string sessionName)
        {
            StringBuilder key = new();
            foreach (byte b in Encoding.UTF8.GetBytes(sessionName ?? string.Empty))
            {
                bool plain = b is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9'
                             || b == '-' || b == '_' || b == '+' || b == '~' || b == '@' || b == '(' || b == ')' || (b == '.' && key.Length > 0);
                if (plain) key.Append((char)b);
                else key.Append('%').Append(b.ToString("X2"));
            }

            return key.ToString();
        }

        private void Apply()
        {
            IntPtr terminal = _target;
            int steps = _pendingSteps;
            _pendingSteps = 0;
            if (terminal == IntPtr.Zero || steps == 0 || _applying) return;

            try
            {
                PuttySessionStore store = new();
                string source = SourceSession(terminal);
                if (!_sizes.TryGetValue(terminal, out int current))
                    current = store.Exists(source) ? store.Load(source).FontSize : new PuttyTerminalSettings().FontSize;
                int wanted = NextSize(current, steps);
                Note($"terminal {terminal}, session \"{source}\", size {current} -> {wanted}");
                if (wanted == current) return;

                if (store.Exists(source)) store.Copy(source, ScratchSession);
                PuttyTerminalSettings settings = store.Exists(ScratchSession) ? store.Load(ScratchSession) : new PuttyTerminalSettings();
                settings.FontSize = wanted;
                store.Save(ScratchSession, settings);

                _applying = true;
                Task.Run(() =>
                {
                    bool done = false;
                    try { done = LoadIntoTerminal(terminal, ScratchSession); Note(done ? "applied" : "not applied"); }
                    catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("Terminal zoom: PuTTY did not take the new font size.", ex); }
                    try
                    {
                        _owner.BeginInvoke(new Action(() =>
                        {
                            _applying = false;
                            if (done) _sizes[terminal] = wanted;
                        }));
                    }
                    catch (InvalidOperationException) { /* closing */ }
                });
            }
            catch (Exception ex)
            {
                _applying = false;
                Runtime.MessageCollector.AddExceptionStackTrace("Terminal zoom failed.", ex);
            }
        }

        // Opens PuTTY's "Change Settings" dialog, loads the saved session and applies it.
        private static bool LoadIntoTerminal(IntPtr terminal, string session)
        {
            GetWindowThreadProcessId(terminal, out uint processId);
            if (processId == 0) return false;
            PostMessageW(terminal, WM_SYSCOMMAND, new IntPtr(IDM_RECONF), IntPtr.Zero);

            Condition dialogCondition = new AndCondition(
                new PropertyCondition(AutomationElement.ProcessIdProperty, (int)processId),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window));
            AutomationElement dialog = null;
            for (int attempt = 0; attempt < 40 && dialog == null; attempt++)
            {
                Thread.Sleep(50);
                dialog = AutomationElement.RootElement.FindFirst(TreeScope.Children, dialogCondition);
            }

            if (dialog == null) { Note("PuTTY's settings dialog did not appear"); return false; }
            // Out of sight while it is driven; it closes itself when the settings are applied.
            IntPtr dialogWindow = new(dialog.Current.NativeWindowHandle);
            SetWindowPos(dialogWindow, IntPtr.Zero, -32000, -32000, 0, 0, 0x0001 | 0x0004 | 0x0010);

            bool applied = false;
            try
            {
                AutomationElement item = dialog.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, session));
                if (item != null && item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object select))
                {
                    ((SelectionItemPattern)select).Select();
                    if (Press(dialog, "Load") && Press(dialog, "Apply")) applied = true;
                    else Note("the Load or Apply button was not found");
                }
                else
                {
                    System.Collections.Generic.List<string> names = new();
                    foreach (AutomationElement element in dialog.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                        if (names.Count < 60) names.Add(element.Current.ControlType.ProgrammaticName.Replace("ControlType.", string.Empty) + ":" + element.Current.Name);
                    Note("the saved session was not in the dialog; it holds: " + string.Join(" | ", names));
                }
            }
            finally
            {
                if (!applied) Press(dialog, "Cancel");
            }

            return applied;
        }

        // Kept in the log: when zoom does nothing on someone's PC, this says which step gave up.
        private static void Note(string text) =>
            Runtime.MessageCollector.AddMessage(mRemoteNG.Messages.MessageClass.InformationMsg, "Terminal zoom: " + text, true);

        private static bool Press(AutomationElement dialog, string buttonName)
        {
            AutomationElement button = dialog.FindFirst(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.NameProperty, buttonName),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)));
            if (button == null || !button.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke)) return false;
            ((InvokePattern)invoke).Invoke();
            Thread.Sleep(80);
            return true;
        }

        public void Dispose()
        {
            _settle.Dispose();
            if (_hook == IntPtr.Zero) return;
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
