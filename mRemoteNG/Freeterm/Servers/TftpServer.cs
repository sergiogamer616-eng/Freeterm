using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace mRemoteNG.Freeterm.Servers
{
    /// <summary>
    /// A TFTP server (RFC 1350, 512-byte blocks) for one folder. Clients can read files and
    /// write new ones; an existing file is never overwritten.
    /// </summary>
    public sealed class TftpServer : FileServerBase
    {
        private const int BlockSize = 512;
        private const int Retries = 5;
        private const int TimeoutMs = 2000;
        private UdpClient _socket;

        public override string Name => "TFTP";
        public override int DefaultPort => 69;

        protected override int Open(int port, CancellationToken cancel)
        {
            UdpClient socket = new(new IPEndPoint(IPAddress.Any, port));
            _socket = socket;
            Task.Run(async () =>
            {
                while (!cancel.IsCancellationRequested)
                {
                    UdpReceiveResult request;
                    try { request = await socket.ReceiveAsync(cancel); }
                    catch (OperationCanceledException) { break; }
                    catch (ObjectDisposedException) { break; }
                    catch (SocketException) { continue; } // an ICMP error from an earlier client
                    byte[] packet = request.Buffer;
                    IPEndPoint client = request.RemoteEndPoint;
                    _ = Task.Run(() => Transfer(packet, client, cancel));
                }
            });
            return ((IPEndPoint)socket.Client.LocalEndPoint).Port;
        }

        protected override void Close() => _socket?.Dispose();

        private void Transfer(byte[] request, IPEndPoint client, CancellationToken cancel)
        {
            // Each transfer answers from its own port, as the protocol requires.
            using UdpClient socket = new(new IPEndPoint(IPAddress.Any, 0));
            socket.Client.ReceiveTimeout = TimeoutMs;
            try
            {
                if (request.Length < 4 || request[0] != 0 || (request[1] != 1 && request[1] != 2))
                {
                    SendError(socket, client, 4, "Illegal TFTP operation");
                    return;
                }

                string[] fields = Encoding.ASCII.GetString(request, 2, request.Length - 2).Split('\0');
                string name = fields[0];
                string local = Resolve(name);
                bool write = request[1] == 2;
                if (local == null || Directory.Exists(local))
                {
                    SendError(socket, client, 2, "Access violation");
                    Report($"{client.Address} {(write ? "PUT" : "GET")} {name} -> refused");
                    return;
                }

                if (write) Receive(socket, client, local, name, cancel);
                else Send(socket, client, local, name, cancel);
            }
            catch (Exception ex)
            {
                Report($"{client.Address} -> {ex.Message}");
            }
        }

        private void Send(UdpClient socket, IPEndPoint client, string local, string name, CancellationToken cancel)
        {
            if (!File.Exists(local))
            {
                SendError(socket, client, 1, "File not found");
                Report($"{client.Address} GET {name} -> not found");
                return;
            }

            using FileStream file = new(local, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            byte[] packet = new byte[4 + BlockSize];
            ushort block = 1;
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                int read = ReadFull(file, packet, 4, BlockSize);
                packet[0] = 0; packet[1] = 3; packet[2] = (byte)(block >> 8); packet[3] = (byte)block;
                if (!Exchange(socket, client, packet, 4 + read, 4, block)) throw new TimeoutException($"GET {name}: the client stopped answering.");
                if (read < BlockSize) break;
                block++;
            }

            Report($"{client.Address} GET {name}");
        }

        private void Receive(UdpClient socket, IPEndPoint client, string local, string name, CancellationToken cancel)
        {
            if (File.Exists(local))
            {
                SendError(socket, client, 6, "File already exists");
                Report($"{client.Address} PUT {name} -> already exists");
                return;
            }

            bool complete = false;
            try
            {
                byte[] ack = { 0, 4, 0, 0 };
                ushort expected = 1;
                // The file is closed before the last acknowledgement goes out, so the client can use it at once.
                using (FileStream file = new(local, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                while (true)
                {
                    cancel.ThrowIfCancellationRequested();
                    byte[] data = null;
                    for (int attempt = 0; attempt < Retries && data == null; attempt++)
                    {
                        socket.Send(ack, ack.Length, client);
                        data = ReceiveFrom(socket, client, 3, expected);
                    }

                    if (data == null) throw new TimeoutException($"PUT {name}: the client stopped sending.");
                    file.Write(data, 4, data.Length - 4);
                    ack[2] = (byte)(expected >> 8); ack[3] = (byte)expected;
                    if (data.Length - 4 < BlockSize) break;
                    expected++;
                }

                socket.Send(ack, ack.Length, client);
                complete = true;
                Report($"{client.Address} PUT {name}");
            }
            finally
            {
                // Half a file looks complete in a folder listing.
                if (!complete) try { File.Delete(local); } catch (IOException) { /* reported by the original error */ }
            }
        }

        // Sends a packet until the matching acknowledgement arrives.
        private static bool Exchange(UdpClient socket, IPEndPoint client, byte[] packet, int length, byte wantedOpcode, ushort block)
        {
            for (int attempt = 0; attempt < Retries; attempt++)
            {
                socket.Send(packet, length, client);
                if (ReceiveFrom(socket, client, wantedOpcode, block) != null) return true;
            }

            return false;
        }

        // The next packet of the wanted kind and block from this client, or null on timeout.
        private static byte[] ReceiveFrom(UdpClient socket, IPEndPoint client, byte opcode, ushort block)
        {
            long deadline = Environment.TickCount64 + TimeoutMs;
            while (Environment.TickCount64 < deadline)
            {
                IPEndPoint from = null;
                byte[] packet;
                try { packet = socket.Receive(ref from); }
                catch (SocketException) { return null; }
                if (!from.Equals(client) || packet.Length < 4 || packet[1] != opcode) continue;
                if (((packet[2] << 8) | packet[3]) == block) return packet;
            }

            return null;
        }

        private static int ReadFull(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0) break;
                total += read;
            }

            return total;
        }

        private static void SendError(UdpClient socket, IPEndPoint client, byte code, string message)
        {
            byte[] text = Encoding.ASCII.GetBytes(message);
            byte[] packet = new byte[5 + text.Length];
            packet[1] = 5; packet[3] = code;
            Buffer.BlockCopy(text, 0, packet, 4, text.Length);
            try { socket.Send(packet, packet.Length, client); } catch (SocketException) { /* the client is gone */ }
        }
    }
}
