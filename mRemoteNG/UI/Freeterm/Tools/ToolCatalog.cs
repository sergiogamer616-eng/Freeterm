using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Freeterm.Toolbox;
using mRemoteNG.UI.Forms;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    internal sealed record ToolEntry(string Section, string Name, string Glyph, Action Open);

    /// <summary>
    /// Freeterm's tools, grouped in sections, for the toolbar menu and the Tools panel.
    /// Only tools that work are listed.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class ToolCatalog
    {
        private const string PortScanPluginId = "mRp.PortScan";

        public static List<ToolEntry> All()
        {
            string system = FreetermStrings.ToolSectionSystem;
            string office = FreetermStrings.ToolSectionOffice;
            string network = FreetermStrings.ToolSectionNetwork;

            List<ToolEntry> tools = new()
            {
                new(system, FreetermStrings.ToolPackages, "", () => ShowList("packages", Packages)),
                new(system, string.Format(FreetermStrings.ToolXDesktop, "Jwm"), "", () => StartXDesktop("jwm")),
                new(system, string.Format(FreetermStrings.ToolXDesktop, "Twm"), "", () => StartXDesktop("twm")),
                new(system, FreetermStrings.ToolHardware, "", () => ShowList("hardware", Hardware)),
                new(system, FreetermStrings.ToolProcesses, "", () => ShowList("processes", Processes)),
                new(system, FreetermStrings.ToolCmdAdmin, "", () => RunElevated("cmd.exe")),
                new(system, FreetermStrings.ToolPowerShellAdmin, "", () => RunElevated("powershell.exe")),
                new(system, FreetermStrings.XServer, "", ToggleXServer),
                new(system, FreetermStrings.PasswordManager, "", () => ToolForm.ShowSingle("passwords", () => new PasswordManagerForm())),

                new(office, FreetermStrings.ToolTextEditor, "", () => new TextEditorForm().Show(FrmMain.Default)),
                new(office, FreetermStrings.ToolDiff, "", () => ToolForm.ShowSingle("diff", () => new DiffForm())),
                new(office, FreetermStrings.ToolAscii, "", () => ShowList("ascii", AsciiTable)),

                new(network, FreetermStrings.ToolNetworkServices, "", () => ToolForm.ShowSingle("servers", () => new ServersForm())),
                new(network, FreetermStrings.ToolTunnels, "", () => ToolForm.ShowSingle("tunnels", () => new TunnelsForm())),
                new(network, FreetermStrings.ToolKeyGen, "", () => ToolForm.ShowSingle("keygen", () => new KeyGenForm())),
                new(network, FreetermStrings.ToolOpenPorts, "", () => ShowList("ports", OpenPorts)),
                new(network, FreetermStrings.ToolWakeOnLan, "", () => ToolForm.ShowSingle("wol", () => new WakeOnLanForm())),
                new(network, FreetermStrings.ToolNetworkScanner, "", () => ShowList("netscan", NetworkScanner)),
            };

            // Listed after the port scanner, like the menu this one follows.
            ToolEntry capture = new(network, FreetermStrings.ToolPacketCapture, "", () => ToolForm.ShowSingle("capture", () => new PacketCaptureForm()));


            try
            {
                if (Runtime.PluginService.GetToolsMenuPlugins().Any(plugin => plugin.Id == PortScanPluginId))
                    tools.Add(new(network, FreetermStrings.ToolPortScanner, "", () => Runtime.PluginService.ShowToolWindow(PortScanPluginId)));
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Freeterm tools: looking for the port scanner failed.", ex);
            }

            tools.Add(capture);
            return tools;
        }

        /// <summary>Starts or stops the X server, or explains how to get it when it is not installed.</summary>
        public static void ToggleXServer()
        {
            IWin32Window owner = FrmMain.Default;
            if (mRemoteNG.Freeterm.XServerLauncher.FindExecutable() == null)
            {
                DialogResult answer = MessageBox.Show(owner, FreetermStrings.XServerMissing, FreetermStrings.XServer, MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
                if (answer == DialogResult.OK)
                    Process.Start(new ProcessStartInfo(mRemoteNG.Freeterm.XServerLauncher.DownloadPage) { UseShellExecute = true })?.Dispose();
                return;
            }

            bool running = mRemoteNG.Freeterm.XServerLauncher.IsRunning;
            if (running) mRemoteNG.Freeterm.XServerLauncher.Stop();
            else mRemoteNG.Freeterm.XServerLauncher.Start();
            MessageBox.Show(owner, running ? FreetermStrings.XServerStopped : FreetermStrings.XServerStarted, FreetermStrings.XServer, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>Runs a tool and reports a failure instead of letting it take the application down.</summary>
        public static void Launch(ToolEntry tool)
        {
            try
            {
                tool.Open();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace($"Freeterm tools: \"{tool.Name}\" failed.", ex);
                MessageBox.Show(FrmMain.Default, ex.Message, tool.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void ShowList(string key, Func<ListToolDefinition> definition) =>
            ToolForm.ShowSingle(key, () => new ListToolForm(definition()));

        private static void RunElevated(string program)
        {
            try
            {
                Process.Start(new ProcessStartInfo(program) { UseShellExecute = true, Verb = "runas" })?.Dispose();
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                // The user answered "No" to the Windows elevation prompt: nothing to report.
            }
        }

        private static void StartXDesktop(string windowManager)
        {
            IWin32Window owner = FrmMain.Default;
            if (mRemoteNG.Freeterm.XServerLauncher.FindExecutable() == null)
            {
                ToggleXServer(); // explains that VcXsrv is missing and offers its download page
                return;
            }

            if (!mRemoteNG.Freeterm.XDesktop.IsInstalledInWsl(windowManager))
            {
                MessageBox.Show(owner, string.Format(FreetermStrings.XDesktopNeedsWsl, windowManager), FreetermStrings.XServer, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            mRemoteNG.Freeterm.XDesktop.Start(windowManager);
        }

        #region Listing tools

        private static string RunWinget(string arguments, CancellationToken cancel)
        {
            ProcessStartInfo info = new("winget.exe", arguments)
            {
                UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };
            using Process winget = Process.Start(info) ?? throw new InvalidOperationException("winget could not be started.");
            using CancellationTokenRegistration stop = cancel.Register(() => { try { winget.Kill(true); } catch (Exception) { /* already gone */ } });
            string output = winget.StandardOutput.ReadToEnd();
            winget.WaitForExit(60000);
            cancel.ThrowIfCancellationRequested();
            return output;
        }

        private static ListToolDefinition Packages() => new()
        {
            Title = FreetermStrings.ToolPackages,
            InputLabel = FreetermStrings.PackagesSearch,
            Columns = new[] { (FreetermStrings.SftpName, 300), ("Id", 250), (FreetermStrings.PackagesVersion, 110), (FreetermStrings.PackagesSource, 80) },
            Load = (input, add, cancel) =>
            {
                // With nothing typed the list is what is installed; with text it is a search of the catalogue.
                // No quotes, and no backslash that could swallow the closing one.
                string query = input.Replace("\"", string.Empty).Trim().TrimEnd('\\');
                string arguments = query.Length == 0
                    ? "list --accept-source-agreements --disable-interactivity"
                    : $"search \"{query}\" --accept-source-agreements --disable-interactivity";
                string output;
                try { output = RunWinget(arguments, cancel); }
                catch (Win32Exception) { throw new InvalidOperationException(FreetermStrings.PackagesNoWinget); }
                foreach (WingetPackage package in WingetParser.Parse(output))
                    add(new[] { package.Name, package.Id, package.Version, package.Source });
            },
            RowActions = new (string, Func<string[], bool>)[]
            {
                (FreetermStrings.PackagesInstall, row => RunWingetVisible("install", row[1])),
                (FreetermStrings.PackagesUpgrade, row => RunWingetVisible("upgrade", row[1])),
                (FreetermStrings.PackagesUninstall, row => RunWingetVisible("uninstall", row[1])),
            },
        };

        // Installs and removals run in a console the user can see: winget shows licences, progress and its own prompts there.
        private static bool RunWingetVisible(string verb, string id)
        {
            if (!WingetParser.IsSafeId(id)) throw new InvalidOperationException(FreetermStrings.PackagesBadId);
            Process.Start(new ProcessStartInfo("cmd.exe", $"/k winget {verb} --id {id} --exact") { UseShellExecute = true })?.Dispose();
            return false;
        }

        private static ListToolDefinition Hardware() => new()
        {
            Title = FreetermStrings.ToolHardware,
            Columns = new[] { (FreetermStrings.ToolColClass, 150), (FreetermStrings.ToolColDevice, 330), (FreetermStrings.ToolColManufacturer, 170), (FreetermStrings.ToolColStatus, 70) },
            Load = (_, add, cancel) =>
            {
                using ManagementObjectSearcher searcher = new("SELECT Name, PNPClass, Manufacturer, Status FROM Win32_PnPEntity");
                using ManagementObjectCollection devices = searcher.Get();
                foreach (ManagementBaseObject device in devices)
                {
                    cancel.ThrowIfCancellationRequested();
                    using (device)
                    {
                        string name = device["Name"] as string;
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        add(new[] { device["PNPClass"] as string ?? string.Empty, name, device["Manufacturer"] as string ?? string.Empty, device["Status"] as string ?? string.Empty });
                    }
                }
            },
        };

        private static ListToolDefinition Processes() => new()
        {
            Title = FreetermStrings.ToolProcesses,
            Columns = new[] { (FreetermStrings.ToolColProcess, 200), ("PID", 70), (FreetermStrings.ToolColMemory, 90), (FreetermStrings.ToolColStarted, 130), (FreetermStrings.ToolColWindow, 240) },
            Load = (_, add, cancel) =>
            {
                foreach (Process process in Process.GetProcesses())
                {
                    cancel.ThrowIfCancellationRequested();
                    using (process)
                    {
                        string started = string.Empty;
                        // Protected system processes refuse to say when they started.
                        try { started = process.StartTime.ToString("yyyy-MM-dd HH:mm"); } catch (Exception) { /* not readable */ }
                        string title = string.Empty;
                        try { title = process.MainWindowTitle; } catch (Exception) { /* not readable */ }
                        add(new[] { process.ProcessName, process.Id.ToString(), (process.WorkingSet64 / (1024.0 * 1024.0)).ToString("0.0"), started, title });
                    }
                }
            },
            RowActions = new (string, Func<string[], bool>)[] { (FreetermStrings.ToolEndProcess, EndProcess) },
        };

        private static bool EndProcess(string[] row)
        {
            if (!int.TryParse(row[1], out int pid)) return false;
            string question = string.Format(FreetermStrings.ToolEndProcessConfirm, row[0], pid);
            if (MessageBox.Show(question, FreetermStrings.ToolEndProcess, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK)
                return false;
            using Process process = Process.GetProcessById(pid);
            process.Kill();
            process.WaitForExit(2000);
            return true;
        }

        private static ListToolDefinition OpenPorts() => new()
        {
            Title = FreetermStrings.ToolOpenPorts,
            Columns = new[] { (FreetermStrings.ToolColProtocol, 80), (FreetermStrings.ToolColAddress, 200), (FreetermStrings.Port, 80), ("PID", 70), (FreetermStrings.ToolColProcess, 220) },
            Load = (_, add, cancel) =>
            {
                ProcessStartInfo info = new("netstat.exe", "-ano")
                {
                    UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
                };
                string output;
                using (Process netstat = Process.Start(info) ?? throw new InvalidOperationException("netstat could not be started."))
                {
                    output = netstat.StandardOutput.ReadToEnd();
                    netstat.WaitForExit(15000);
                }

                Dictionary<int, string> names = new();
                foreach (OpenPort port in NetstatParser.Parse(output))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (!names.TryGetValue(port.ProcessId, out string name))
                    {
                        try { using Process process = Process.GetProcessById(port.ProcessId); name = process.ProcessName; }
                        catch (Exception) { name = string.Empty; }
                        names[port.ProcessId] = name;
                    }

                    add(new[] { port.Protocol, port.Address, port.Port.ToString(), port.ProcessId.ToString(), name });
                }
            },
        };

        private static ListToolDefinition AsciiTable() => new()
        {
            Title = FreetermStrings.ToolAscii,
            Width = 520,
            Columns = new[] { ("Dec", 60), ("Hex", 60), ("Oct", 60), (FreetermStrings.ToolColChar, 70), (FreetermStrings.ToolColDescription, 220) },
            Load = (_, add, _) =>
            {
                string[] control =
                {
                    "NUL", "SOH", "STX", "ETX", "EOT", "ENQ", "ACK", "BEL", "BS", "TAB", "LF", "VT", "FF", "CR", "SO", "SI",
                    "DLE", "DC1", "DC2", "DC3", "DC4", "NAK", "SYN", "ETB", "CAN", "EM", "SUB", "ESC", "FS", "GS", "RS", "US",
                };
                for (int code = 0; code < 256; code++)
                {
                    string shown = code < 32 ? control[code] : code == 127 ? "DEL" : code is >= 128 and < 160 ? string.Empty : ((char)code).ToString();
                    string description = code < 32 || code == 127 ? FreetermStrings.ToolAsciiControl : code == 32 ? FreetermStrings.ToolAsciiSpace : code >= 128 ? "Latin-1" : string.Empty;
                    add(new[] { code.ToString(), code.ToString("X2"), Convert.ToString(code, 8).PadLeft(3, '0'), shown, description });
                }
            },
        };

        private static ListToolDefinition NetworkScanner() => new()
        {
            Title = FreetermStrings.ToolNetworkScanner,
            InputLabel = FreetermStrings.ToolRange,
            InputDefault = GuessLocalRange(),
            LoadOnOpen = false,
            Columns = new[] { (FreetermStrings.ToolColAddress, 130), (FreetermStrings.ToolColHostName, 260), ("MAC", 140), (FreetermStrings.ToolColTime, 80) },
            Load = (input, add, cancel) =>
            {
                List<IPAddress> addresses = IpRange.Parse(input);
                ParallelOptions options = new() { MaxDegreeOfParallelism = 64, CancellationToken = cancel };
                Parallel.ForEach(addresses, options, address =>
                {
                    using Ping ping = new();
                    PingReply reply;
                    try { reply = ping.Send(address, 800); }
                    catch (PingException) { return; }
                    if (reply.Status != IPStatus.Success) return;

                    string name = string.Empty;
                    try { name = Dns.GetHostEntry(address).HostName; }
                    catch (SocketException) { /* no reverse name */ }
                    add(new[] { address.ToString(), name, MacOf(address), reply.RoundtripTime.ToString() });
                });
            },
        };

        private static string GuessLocalRange()
        {
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties properties = nic.GetIPProperties();
                    if (properties.GatewayAddresses.Count == 0) continue;
                    foreach (UnicastIPAddressInformation unicast in properties.UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] b = unicast.Address.GetAddressBytes();
                        return $"{b[0]}.{b[1]}.{b[2]}.0/24";
                    }
                }
            }
            catch (NetworkInformationException) { /* fall back to the example below */ }

            return "192.168.1.0/24";
        }

        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int SendARP(uint destIp, uint srcIp, byte[] macAddr, ref int physicalAddrLen);

        // The MAC is only known for hosts on the same network segment; elsewhere the column stays empty.
        private static string MacOf(IPAddress address)
        {
            try
            {
                byte[] mac = new byte[6];
                int length = mac.Length;
                uint destination = BitConverter.ToUInt32(address.GetAddressBytes(), 0);
                if (SendARP(destination, 0, mac, ref length) != 0 || length < 6) return string.Empty;
                return string.Join(":", mac.Select(b => b.ToString("X2")));
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        #endregion
    }
}
