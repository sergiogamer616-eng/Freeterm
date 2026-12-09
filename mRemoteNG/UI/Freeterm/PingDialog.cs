using System;
using System.Drawing;
using System.Net.NetworkInformation;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>Sends four pings to a host and lists the replies.</summary>
    [SupportedOSPlatform("windows")]
    public sealed class PingDialog : Form
    {
        private const int Attempts = 4;
        private const int TimeoutMs = 2000;

        private readonly string _host;
        private readonly TextBox _output = new();
        private readonly Button _close = new();
        private bool _closed;

        public PingDialog(string host)
        {
            _host = host ?? string.Empty;
            FreetermPalette palette = FreetermPalette.Current();

            Text = string.Format(FreetermStrings.PingTitle, _host);
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(460, 240);
            Padding = new Padding(14);
            BackColor = palette.Back;
            ForeColor = palette.Text;

            _output.Multiline = true;
            _output.ReadOnly = true;
            _output.Dock = DockStyle.Fill;
            _output.ScrollBars = ScrollBars.Vertical;
            _output.Font = new Font("Consolas", 10F, FontStyle.Regular, GraphicsUnit.Point);
            palette.StyleInput(_output);

            _close.Text = FreetermStrings.Close;
            _close.AutoSize = true;
            _close.Padding = new Padding(14, 6, 14, 6);
            _close.DialogResult = DialogResult.Cancel;
            palette.StyleButton(_close);

            FlowLayoutPanel buttons = new()
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(0, 10, 0, 0),
            };
            buttons.Controls.Add(_close);

            Controls.Add(_output);
            Controls.Add(buttons);
            CancelButton = _close;
            AcceptButton = _close;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { Themes.ThemeManager.getInstance().ApplyThemeToTitleBar(this); } catch (Exception) { /* cosmetic */ }
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                await RunAsync();
            }
            catch (Exception ex)
            {
                Append(string.Format(FreetermStrings.PingError, ex.Message));
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _closed = true;
            base.OnFormClosed(e);
        }

        private async Task RunAsync()
        {
            int received = 0;
            using Ping ping = new();
            for (int i = 0; i < Attempts && !_closed; i++)
            {
                try
                {
                    PingReply reply = await ping.SendPingAsync(_host, TimeoutMs);
                    if (reply.Status == IPStatus.Success)
                    {
                        received++;
                        Append(string.Format(FreetermStrings.PingReply, reply.Address, reply.RoundtripTime));
                    }
                    else
                    {
                        Append(string.Format(FreetermStrings.PingFailed, reply.Status));
                    }
                }
                catch (PingException ex)
                {
                    Append(string.Format(FreetermStrings.PingError, ex.InnerException?.Message ?? ex.Message));
                }

                if (i < Attempts - 1) await Task.Delay(700);
            }

            Append(string.Empty);
            Append(string.Format(FreetermStrings.PingSummary, received, Attempts));
        }

        private void Append(string line)
        {
            if (_closed || IsDisposed) return;
            _output.AppendText(line + Environment.NewLine);
        }
    }
}
