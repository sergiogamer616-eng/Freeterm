using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Renci.SshNet;

namespace mRemoteNG.Freeterm.Sftp
{
    /// <summary>Load, memory and disk use of a Linux server, read from one command's output.</summary>
    public sealed class RemoteStats
    {
        /// <summary>The command whose output <see cref="Parse"/> reads. Each part is separated by a line of dashes.</summary>
        public const string Command =
            "cat /proc/loadavg 2>/dev/null; echo ---; nproc 2>/dev/null; echo ---; " +
            "grep -E '^(MemTotal|MemAvailable):' /proc/meminfo 2>/dev/null; echo ---; df -P / 2>/dev/null | tail -n 1";

        public double? Load { get; private set; }
        public int? Processors { get; private set; }
        public long? MemoryTotalKb { get; private set; }
        public long? MemoryAvailableKb { get; private set; }
        public int? DiskUsedPercent { get; private set; }

        public bool HasData => Load.HasValue || MemoryTotalKb.HasValue || DiskUsedPercent.HasValue;

        public static RemoteStats Parse(string output)
        {
            RemoteStats stats = new();
            string[] parts = (output ?? string.Empty).Replace("\r", string.Empty).Split("---");

            if (parts.Length > 0)
            {
                string[] load = parts[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (load.Length > 0 && double.TryParse(load[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) stats.Load = value;
            }

            if (parts.Length > 1 && int.TryParse(parts[1].Trim(), out int processors) && processors > 0) stats.Processors = processors;

            if (parts.Length > 2)
            {
                foreach (string line in parts[2].Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] fields = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (fields.Length < 2 || !long.TryParse(fields[1], out long kilobytes)) continue;
                    if (fields[0] == "MemTotal:") stats.MemoryTotalKb = kilobytes;
                    else if (fields[0] == "MemAvailable:") stats.MemoryAvailableKb = kilobytes;
                }
            }

            if (parts.Length > 3)
            {
                // "Filesystem 1024-blocks Used Available Capacity Mounted on": the capacity is the fifth field.
                string[] fields = parts[3].Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length >= 5 && int.TryParse(fields[4].TrimEnd('%'), out int percent) && percent is >= 0 and <= 100) stats.DiskUsedPercent = percent;
            }

            return stats;
        }

        /// <summary>One short line: "CPU 12 %  ·  RAM 3.1/7.8 GB  ·  / 61 %". Parts that could not be read are left out.</summary>
        public string Describe()
        {
            System.Collections.Generic.List<string> parts = new();
            if (Load.HasValue)
            {
                parts.Add(Processors.HasValue
                    ? string.Format(CultureInfo.InvariantCulture, "CPU {0:0} %", Math.Min(100, Load.Value * 100 / Processors.Value))
                    : string.Format(CultureInfo.InvariantCulture, "load {0:0.00}", Load.Value));
            }

            if (MemoryTotalKb.HasValue && MemoryAvailableKb.HasValue)
            {
                double total = MemoryTotalKb.Value / 1048576.0, used = (MemoryTotalKb.Value - MemoryAvailableKb.Value) / 1048576.0;
                parts.Add(string.Format(CultureInfo.InvariantCulture, "RAM {0:0.0}/{1:0.0} GB", used, total));
            }

            if (DiskUsedPercent.HasValue) parts.Add($"/ {DiskUsedPercent.Value} %");
            return string.Join("  ·  ", parts);
        }
    }

    /// <summary>Asks a server for its load every few seconds over its own SSH connection.</summary>
    public sealed class RemoteMonitor : IDisposable
    {
        private readonly CancellationTokenSource _cancel = new();

        /// <param name="report">Receives the statistics, or an error text and null statistics when monitoring stops. Called on a worker thread.</param>
        public RemoteMonitor(SftpEndpoint endpoint, KnownHostsStore knownHosts, Action<RemoteStats, string> report, int intervalMs = 3000)
        {
            CancellationToken cancel = _cancel.Token;
            Task.Run(() =>
            {
                try
                {
                    using SshClient client = SshConnector.Connect(endpoint, knownHosts, info => new SshClient(info));
                    while (!cancel.IsCancellationRequested)
                    {
                        using SshCommand command = client.CreateCommand(RemoteStats.Command);
                        command.CommandTimeout = TimeSpan.FromSeconds(10);
                        RemoteStats stats = RemoteStats.Parse(command.Execute());
                        if (cancel.IsCancellationRequested) break;
                        if (!stats.HasData)
                        {
                            report(null, "The server does not offer /proc: monitoring needs a Linux server.");
                            return;
                        }

                        report(stats, null);
                        if (cancel.WaitHandle.WaitOne(intervalMs)) break;
                    }
                }
                catch (Exception ex)
                {
                    if (!cancel.IsCancellationRequested) report(null, ex.Message);
                }
            });
        }

        public void Dispose() => _cancel.Cancel();
    }
}
