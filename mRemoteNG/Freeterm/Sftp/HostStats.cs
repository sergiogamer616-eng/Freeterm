using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace mRemoteNG.Freeterm.Sftp
{
    /// <summary>One reading of a Linux server's counters, taken with a single command.</summary>
    public sealed class HostSample
    {
        /// <summary>The command whose output <see cref="Parse"/> reads; its parts are separated by lines of dashes.</summary>
        public const string Command =
            "hostname; echo ---; head -n 1 /proc/stat; echo ---; grep -E '^(MemTotal|MemAvailable):' /proc/meminfo; echo ---; " +
            "cat /proc/net/dev; echo ---; cut -d' ' -f1 /proc/uptime; echo ---; id -un; who 2>/dev/null | wc -l; echo ---; " +
            "df -P -x devtmpfs -x squashfs -x overlay -x efivarfs 2>/dev/null | tail -n +2";

        public string Host { get; private set; } = string.Empty;
        public long CpuTotal { get; private set; }
        public long CpuIdle { get; private set; }
        public long MemoryTotalKb { get; private set; }
        public long MemoryAvailableKb { get; private set; }
        public long ReceivedBytes { get; private set; }
        public long SentBytes { get; private set; }
        public double UptimeSeconds { get; private set; }
        public string User { get; private set; } = string.Empty;
        public int Sessions { get; private set; }
        public List<(string Mount, int UsedPercent)> Disks { get; } = new();

        public bool HasData => CpuTotal > 0 && MemoryTotalKb > 0;

        public static HostSample Parse(string output)
        {
            HostSample sample = new();
            string[] parts = (output ?? string.Empty).Replace("\r", string.Empty).Split("---");
            string[] Lines(int part) => part < parts.Length ? parts[part].Split('\n', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
            static string[] Fields(string line) => line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

            sample.Host = Lines(0).FirstOrDefault()?.Trim() ?? string.Empty;

            // "cpu user nice system idle iowait irq softirq steal ...": idle time is idle plus iowait.
            string[] cpu = Lines(1).Select(Fields).FirstOrDefault(f => f.Length >= 5 && f[0] == "cpu");
            if (cpu != null)
            {
                long[] values = cpu.Skip(1).Select(v => long.TryParse(v, out long n) ? n : 0).ToArray();
                sample.CpuTotal = values.Take(8).Sum();
                sample.CpuIdle = values[3] + (values.Length > 4 ? values[4] : 0);
            }

            foreach (string[] f in Lines(2).Select(Fields))
            {
                if (f.Length < 2 || !long.TryParse(f[1], out long kb)) continue;
                if (f[0] == "MemTotal:") sample.MemoryTotalKb = kb;
                else if (f[0] == "MemAvailable:") sample.MemoryAvailableKb = kb;
            }

            foreach (string line in Lines(3))
            {
                int colon = line.IndexOf(':');
                if (colon < 0) continue;
                string name = line[..colon].Trim();
                string[] f = Fields(line[(colon + 1)..]);
                if (name == "lo" || f.Length < 9) continue;
                if (long.TryParse(f[0], out long received)) sample.ReceivedBytes += received;
                if (long.TryParse(f[8], out long sent)) sample.SentBytes += sent;
            }

            if (double.TryParse(Lines(4).FirstOrDefault(), NumberStyles.Float, CultureInfo.InvariantCulture, out double uptime)) sample.UptimeSeconds = uptime;

            string[] who = Lines(5);
            if (who.Length > 0) sample.User = who[0].Trim();
            if (who.Length > 1 && int.TryParse(who[1].Trim(), out int sessions)) sample.Sessions = sessions;

            foreach (string[] f in Lines(6).Select(Fields))
            {
                // "Filesystem 1024-blocks Used Available Capacity Mounted on"
                if (f.Length < 6 || !int.TryParse(f[4].TrimEnd('%'), out int percent)) continue;
                string mount = string.Join(" ", f.Skip(5));
                // Memory-backed and system mounts say nothing about the disks; /tmp is the one people watch.
                if (f[0] == "tmpfs" && mount != "/tmp") continue;
                if (mount.StartsWith("/run", StringComparison.Ordinal) || mount.StartsWith("/dev", StringComparison.Ordinal) ||
                    mount.StartsWith("/sys", StringComparison.Ordinal) || mount.StartsWith("/snap", StringComparison.Ordinal) ||
                    mount.StartsWith("/var/lib/docker", StringComparison.Ordinal)) continue;
                if (sample.Disks.All(d => d.Mount != mount)) sample.Disks.Add((mount, Math.Clamp(percent, 0, 100)));
            }

            return sample;
        }
    }

    /// <summary>What the status bar shows: the latest sample, plus the rates worked out from the one before it.</summary>
    public sealed class HostStatus
    {
        public HostSample Sample { get; init; }
        public double CpuPercent { get; init; }
        public double UploadMbps { get; init; }
        public double DownloadMbps { get; init; }

        public static HostStatus Between(HostSample previous, HostSample current, double seconds)
        {
            double cpu = 0, up = 0, down = 0;
            if (previous != null && seconds > 0)
            {
                long total = current.CpuTotal - previous.CpuTotal, idle = current.CpuIdle - previous.CpuIdle;
                if (total > 0) cpu = Math.Clamp(100.0 * (total - idle) / total, 0, 100);
                // Counters restart from zero when an interface is reset: a negative difference is no traffic.
                up = Math.Max(0, current.SentBytes - previous.SentBytes) * 8 / 1e6 / seconds;
                down = Math.Max(0, current.ReceivedBytes - previous.ReceivedBytes) * 8 / 1e6 / seconds;
            }

            return new HostStatus { Sample = current, CpuPercent = cpu, UploadMbps = up, DownloadMbps = down };
        }

        public string Memory => string.Format(CultureInfo.InvariantCulture, "{0:0.00} GB / {1:0.00} GB",
            (Sample.MemoryTotalKb - Sample.MemoryAvailableKb) / 1048576.0, Sample.MemoryTotalKb / 1048576.0);

        public string Uptime
        {
            get
            {
                TimeSpan up = TimeSpan.FromSeconds(Sample.UptimeSeconds);
                return up.TotalDays >= 1 ? $"{(int)up.TotalDays} d" : up.TotalHours >= 1 ? $"{(int)up.TotalHours} h" : $"{(int)up.TotalMinutes} min";
            }
        }
    }
}
