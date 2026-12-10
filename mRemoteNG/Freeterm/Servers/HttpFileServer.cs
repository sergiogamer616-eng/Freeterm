using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace mRemoteNG.Freeterm.Servers
{
    /// <summary>A read-only web server for one folder: GET and HEAD, with a listing for folders.</summary>
    public sealed class HttpFileServer : FileServerBase
    {
        private TcpListener _listener;

        public override string Name => "HTTP";
        public override int DefaultPort => 8080;

        protected override int Open(int port, CancellationToken cancel)
        {
            TcpListener listener = new(IPAddress.Any, port);
            listener.Start();
            _listener = listener;
            Task.Run(async () =>
            {
                while (!cancel.IsCancellationRequested)
                {
                    TcpClient client;
                    try { client = await listener.AcceptTcpClientAsync(cancel); }
                    catch (Exception) { break; }
                    _ = Task.Run(() => Serve(client));
                }
            });
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        protected override void Close() => _listener?.Stop();

        private void Serve(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 10000;
                    client.SendTimeout = 30000;
                    NetworkStream stream = client.GetStream();
                    string requestLine = ReadLine(stream);
                    if (requestLine == null) return;
                    // Headers are read and ignored; the request ends at the empty line.
                    for (int i = 0; i < 200; i++)
                    {
                        string header = ReadLine(stream);
                        if (string.IsNullOrEmpty(header)) break;
                    }

                    string[] parts = requestLine.Split(' ');
                    string who = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "?";
                    if (parts.Length < 2 || (parts[0] != "GET" && parts[0] != "HEAD"))
                    {
                        Send(stream, "405 Method Not Allowed", "text/plain", Encoding.ASCII.GetBytes("Only GET and HEAD are supported."), true);
                        return;
                    }

                    bool head = parts[0] == "HEAD";
                    string path = Uri.UnescapeDataString(parts[1].Split('?')[0]);
                    string local = Resolve(path);
                    if (local != null && Directory.Exists(local))
                    {
                        Send(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Listing(path, local)), !head);
                        Report($"{who} GET {path}");
                    }
                    else if (local != null && File.Exists(local))
                    {
                        using FileStream file = new(local, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        WriteHead(stream, "200 OK", ContentType(local), file.Length);
                        if (!head) file.CopyTo(stream);
                        Report($"{who} GET {path}");
                    }
                    else
                    {
                        Send(stream, "404 Not Found", "text/plain", Encoding.ASCII.GetBytes("Not found."), !head);
                        Report($"{who} GET {path} -> 404");
                    }
                }
                catch (Exception)
                {
                    // A client that goes away mid-request is not worth reporting.
                }
            }
        }

        private static string ReadLine(Stream stream)
        {
            StringBuilder line = new();
            while (line.Length < 8192)
            {
                int b = stream.ReadByte();
                if (b < 0) return line.Length == 0 ? null : line.ToString();
                if (b == '\n') return line.ToString().TrimEnd('\r');
                line.Append((char)b);
            }

            return null;
        }

        private static void WriteHead(Stream stream, string status, string contentType, long length)
        {
            string head = $"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\nContent-Length: {length}\r\nConnection: close\r\nX-Content-Type-Options: nosniff\r\n\r\n";
            byte[] bytes = Encoding.ASCII.GetBytes(head);
            stream.Write(bytes, 0, bytes.Length);
        }

        private static void Send(Stream stream, string status, string contentType, byte[] body, bool withBody)
        {
            WriteHead(stream, status, contentType, body.Length);
            if (withBody) stream.Write(body, 0, body.Length);
        }

        private static string Listing(string path, string local)
        {
            string shown = WebUtility.HtmlEncode(path);
            string basePath = path.EndsWith('/') ? path : path + "/";
            StringBuilder html = new();
            html.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>").Append(shown).Append("</title></head><body><h1>").Append(shown).Append("</h1><ul>");
            if (path.Trim('/').Length > 0) html.Append("<li><a href=\"../\">..</a></li>");
            foreach (string entry in Directory.EnumerateFileSystemEntries(local).OrderBy(e => e, StringComparer.OrdinalIgnoreCase))
            {
                string name = Path.GetFileName(entry) + (Directory.Exists(entry) ? "/" : string.Empty);
                string href = string.Join("/", basePath.Split('/').Select(Uri.EscapeDataString)) + Uri.EscapeDataString(name.TrimEnd('/')) + (name.EndsWith('/') ? "/" : string.Empty);
                html.Append("<li><a href=\"").Append(WebUtility.HtmlEncode(href)).Append("\">").Append(WebUtility.HtmlEncode(name)).Append("</a></li>");
            }

            return html.Append("</ul></body></html>").ToString();
        }

        private static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".html" or ".htm" => "text/html; charset=utf-8",
            ".txt" or ".log" or ".md" or ".cfg" or ".conf" or ".ini" or ".sh" or ".csv" => "text/plain; charset=utf-8",
            ".json" => "application/json",
            ".xml" => "application/xml",
            ".css" => "text/css",
            ".js" => "text/javascript",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".svg" => "image/svg+xml",
            ".pdf" => "application/pdf",
            ".zip" => "application/zip",
            _ => "application/octet-stream",
        };
    }
}
