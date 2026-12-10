using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;

namespace mRemoteNG.Freeterm.Toolbox
{
    /// <summary>Turns "192.168.1.0/24", "192.168.1.10-50", "10.0.0.1-10.0.0.20" or one address into a list of IPv4 addresses.</summary>
    public static class IpRange
    {
        public const int MaxAddresses = 4096;

        public static List<IPAddress> Parse(string text)
        {
            text = (text ?? string.Empty).Trim();
            if (text.Length == 0) throw new FormatException("The range is empty.");

            uint first, last;
            int slash = text.IndexOf('/');
            int dash = text.IndexOf('-');
            if (slash > 0)
            {
                uint address = ToUInt(text[..slash]);
                if (!int.TryParse(text[(slash + 1)..], out int bits) || bits < 0 || bits > 32)
                    throw new FormatException("The prefix must be between 0 and 32.");
                uint mask = bits == 0 ? 0 : uint.MaxValue << (32 - bits);
                first = address & mask;
                last = first | ~mask;
                // The network and broadcast addresses of a normal subnet are not hosts.
                if (bits <= 30) { first++; last--; }
            }
            else if (dash > 0)
            {
                first = ToUInt(text[..dash]);
                string end = text[(dash + 1)..].Trim();
                last = end.Contains('.') ? ToUInt(end) : (first & 0xFFFFFF00) | ParseOctet(end);
            }
            else
            {
                first = last = ToUInt(text);
            }

            if (last < first) throw new FormatException("The end of the range is before its start.");
            if ((ulong)last - first + 1 > MaxAddresses) throw new FormatException($"The range holds more than {MaxAddresses} addresses.");

            List<IPAddress> result = new();
            for (uint value = first; ; value++)
            {
                result.Add(new IPAddress(new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value }));
                if (value == last) break;
            }

            return result;
        }

        private static uint ParseOctet(string text) =>
            uint.TryParse(text, out uint value) && value <= 255 ? value : throw new FormatException($"\"{text}\" is not a number between 0 and 255.");

        private static uint ToUInt(string text)
        {
            if (!IPAddress.TryParse(text.Trim(), out IPAddress address) || address.AddressFamily != AddressFamily.InterNetwork)
                throw new FormatException($"\"{text.Trim()}\" is not an IPv4 address.");
            byte[] b = address.GetAddressBytes();
            return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }
    }
}
