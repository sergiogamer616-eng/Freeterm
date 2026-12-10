using System;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.Freeterm.Terminal;

namespace mRemoteNG.UI.Freeterm.Terminal
{
    /// <summary>
    /// The strip shown under a PuTTY terminal whose connection ended: PuTTY keeps its last text on
    /// screen but no longer listens, so Freeterm offers what to do next. R connects again and
    /// Enter closes the tab, by key while the strip has the focus or with its buttons.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class SessionStoppedBar : Panel
    {
        private readonly Button _reconnect = new();
        private readonly Button _close = new();
        private readonly Label _text = new();

        public event Action ReconnectRequested;
        public event Action CloseRequested;

        public SessionStoppedBar()
        {
            FreetermPalette palette = FreetermPalette.Current();
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Dock = DockStyle.Bottom;
            BackColor = palette.Surface;
            Font = new Font("Segoe UI", 9f);
            Padding = new Padding(10, 5, 10, 5);
            AccessibleName = "Session stopped";

            _close.Text = FreetermStrings.StoppedClose;
            _close.AccessibleName = _close.Text;
            _reconnect.Text = FreetermStrings.StoppedReconnect;
            _reconnect.AccessibleName = _reconnect.Text;
            foreach (Button button in new[] { _close, _reconnect })
            {
                button.AutoSize = true;
                button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                button.Padding = new Padding(8, 1, 8, 1);
                button.Dock = DockStyle.Right;
                button.Margin = new Padding(6, 0, 0, 0);
            }

            palette.StyleButton(_reconnect, primary: true);
            palette.StyleButton(_close);
            _reconnect.Click += (_, _) => ReconnectRequested?.Invoke();
            _close.Click += (_, _) => CloseRequested?.Invoke();

            _text.Text = FreetermStrings.TerminalStopped;
            _text.ForeColor = palette.Text;
            _text.Dock = DockStyle.Fill;
            _text.TextAlign = ContentAlignment.MiddleLeft;
            _text.AutoEllipsis = true;
            _text.Click += (_, _) => Focus();

            Controls.Add(_text);
            Controls.Add(_reconnect);
            Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8, BackColor = Color.Transparent });
            Controls.Add(_close);
            Height = _reconnect.GetPreferredSize(Size.Empty).Height + Padding.Vertical + 2;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
        }

        // Seen before any button gets the key, so Enter always closes and R always reconnects.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (StoppedSessionKeys.Decide(keyData))
            {
                case StoppedSessionAction.Reconnect:
                    ReconnectRequested?.Invoke();
                    return true;
                case StoppedSessionAction.Close:
                    CloseRequested?.Invoke();
                    return true;
                default:
                    return base.ProcessCmdKey(ref msg, keyData);
            }
        }
    }
}
