using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>
    /// Captures network packets with Packet Monitor (pktmon), the capture tool that comes with
    /// Windows 10 and 11. Starting and stopping need administrator rights, so Windows asks each time.
    /// The result is a .pcapng file for Wireshark plus a text summary shown here.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class PacketCaptureForm : ToolForm
    {
        private const int MaxShownBytes = 2 * 1024 * 1024;

        // A capture outlives this window: closing it does not stop pktmon.
        private static string _activeCapture;

        private readonly Button _start, _stop, _openFolder;
        private readonly Label _status = new() { AutoSize = true, Tag = "muted", MaximumSize = new System.Drawing.Size(820, 0) };
        private readonly TextBox _summary = new()
        {
            Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill,
            Font = new System.Drawing.Font("Consolas", 9.5F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
        };
        private bool _busy;

        public PacketCaptureForm() : base(FreetermStrings.ToolPacketCapture, 880, 560)
        {
            _start = MakeButton(FreetermStrings.ToolStart, Start, primary: true);
            _stop = MakeButton(FreetermStrings.ToolStop, Stop);
            _openFolder = MakeButton(FreetermStrings.CaptureOpenFolder, () => Process.Start(new ProcessStartInfo(CaptureFolder) { UseShellExecute = true })?.Dispose());

            Panel summaryPanel = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 8) };
            summaryPanel.Controls.Add(_summary);
            Controls.Add(summaryPanel);
            Controls.Add(MakeBar(DockStyle.Top, _start, _stop, _openFolder));
            Controls.Add(MakeBar(DockStyle.Bottom, _status));
            _status.Text = _activeCapture != null ? FreetermStrings.CaptureRunning : FreetermStrings.CaptureHint;
            UpdateButtons();
        }

        private static string CaptureFolder
        {
            get
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Freeterm captures");
                Directory.CreateDirectory(folder);
                return folder;
            }
        }

        /// <summary>The pktmon arguments that start a capture of whole packets into a file.</summary>
        internal static string StartArguments(string etlPath) => $"start --capture --pkt-size 0 --file-name \"{etlPath}\"";

        /// <summary>The command line that stops the capture and converts it to .pcapng and to text.</summary>
        internal static string StopArguments(string etlPath) =>
            $"/c pktmon stop & pktmon etl2pcap \"{etlPath}\" --out \"{Path.ChangeExtension(etlPath, ".pcapng")}\" & pktmon etl2txt \"{etlPath}\" --out \"{Path.ChangeExtension(etlPath, ".txt")}\"";

        private void UpdateButtons()
        {
            _start.Enabled = !_busy && _activeCapture == null;
            _stop.Enabled = !_busy && _activeCapture != null;
        }

        // Runs a program as administrator and waits for it; false when the user refuses the Windows prompt.
        private static bool RunElevated(string program, string arguments)
        {
            try
            {
                using Process process = Process.Start(new ProcessStartInfo(program, arguments)
                {
                    UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
                });
                process?.WaitForExit();
                return true;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                return false;
            }
        }

        private void Start()
        {
            string etl = Path.Combine(CaptureFolder, $"capture-{DateTime.Now:yyyyMMdd-HHmmss}.etl");
            Run(() =>
            {
                if (!RunElevated("pktmon.exe", StartArguments(etl))) return FreetermStrings.CaptureRefused;
                _activeCapture = etl;
                return FreetermStrings.CaptureRunning;
            });
        }

        private void Stop()
        {
            string etl = _activeCapture;
            if (etl == null) return;
            Run(() =>
            {
                if (!RunElevated("cmd.exe", StopArguments(etl))) return FreetermStrings.CaptureRefused;
                _activeCapture = null;
                string pcap = Path.ChangeExtension(etl, ".pcapng"), text = Path.ChangeExtension(etl, ".txt");
                string summary = File.Exists(text) ? ReadStart(text) : string.Empty;
                Ui(() => _summary.Text = summary);
                return File.Exists(pcap) ? string.Format(FreetermStrings.CaptureSaved, pcap) : FreetermStrings.CaptureEmpty;
            });
        }

        private static string ReadStart(string path)
        {
            using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            byte[] buffer = new byte[(int)Math.Min(file.Length, MaxShownBytes)];
            int read = file.Read(buffer, 0, buffer.Length);
            return Encoding.UTF8.GetString(buffer, 0, read).Replace("\r\n", "\n").Replace("\n", "\r\n");
        }

        private void Run(Func<string> work)
        {
            _busy = true;
            _status.Text = FreetermStrings.ToolWorking;
            UpdateButtons();
            Task.Run(() =>
            {
                string result;
                try { result = work(); }
                catch (Exception ex) { result = string.Format(FreetermStrings.SftpFailed, ex.Message); }
                Ui(() =>
                {
                    _busy = false;
                    _status.Text = result;
                    UpdateButtons();
                });
            });
        }
    }
}
