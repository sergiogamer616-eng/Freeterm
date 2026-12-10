using System;
using System.Collections.Generic;

namespace mRemoteNG.Freeterm.Toolbox
{
    public sealed record OpenPort(string Protocol, string Address, int Port, int ProcessId);

    /// <summary>Reads the listening ports out of the text printed by <c>netstat -ano</c>.</summary>
    public static class NetstatParser
    {
        public static List<OpenPort> Parse(string output)
        {
            List<OpenPort> ports = new();
            HashSet<string> seen = new();
            foreach (string raw in (output ?? string.Empty).Split('\n'))
            {
                string[] parts = raw.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 4) continue;
                string protocol = parts[0].ToUpperInvariant();
                bool tcp = protocol == "TCP", udp = protocol == "UDP";
                if (!tcp && !udp) continue;

                // TCP rows: proto local remote state pid. UDP rows have no state: proto local *:* pid.
                // The state word is translated by Windows, so a listener is recognised by its remote end.
                if (tcp && (parts.Length < 5 || !IsUnconnected(parts[2]))) continue;
                if (!int.TryParse(parts[^1], out int pid)) continue;
                if (!SplitEndpoint(parts[1], out string address, out int port)) continue;
                if (seen.Add($"{protocol}|{address}|{port}|{pid}")) ports.Add(new OpenPort(protocol, address, port, pid));
            }

            ports.Sort((x, y) => x.Port != y.Port ? x.Port.CompareTo(y.Port) : string.CompareOrdinal(x.Protocol, y.Protocol));
            return ports;
        }

        private static bool IsUnconnected(string remote) => remote is "0.0.0.0:0" or "[::]:0" or "*:*";

        public static bool SplitEndpoint(string endpoint, out string address, out int port)
        {
            address = string.Empty;
            port = 0;
            int colon = (endpoint ?? string.Empty).LastIndexOf(':');
            if (colon <= 0) return false;
            address = endpoint[..colon];
            return int.TryParse(endpoint[(colon + 1)..], out port) && port is > 0 and <= 65535;
        }
    }
}
