using System;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.Tools;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>Sends a Wake on LAN packet to a network card address.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class WakeOnLanForm : ToolForm
    {
        private readonly TextBox _mac = new();
        private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Value = WakeOnLan.DefaultPort, Width = 80 };
        private readonly Label _status = new() { AutoSize = true, Tag = "muted" };

        public WakeOnLanForm() : base(FreetermStrings.ToolWakeOnLan, 420, 170)
        {
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            _mac.PlaceholderText = "00:11:22:AA:BB:CC";
            Button send = MakeButton(FreetermStrings.WolSend, Send, primary: true);
            AcceptButton = send;

            Controls.Add(MakeBar(DockStyle.Bottom, send, MakeButton(FreetermStrings.Close, Close), _status));
            Controls.Add(MakeFieldGrid((FreetermStrings.WolMac, _mac), (FreetermStrings.Port, _port)));
        }

        private void Send()
        {
            try
            {
                WakeOnLan.Send(_mac.Text, (int)_port.Value);
                _status.Text = FreetermStrings.WolSent;
            }
            catch (Exception ex)
            {
                _status.Text = string.Empty;
                ShowError(ex);
            }
        }
    }
}
