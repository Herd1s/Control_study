using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ControlLab.UnityPrototype
{
    /// <summary>Loopback-only static assets for the offline editor and Python worker.</summary>
    public sealed class PidLocalServer : IDisposable
    {
        readonly string root, prefix;
        readonly TcpListener listener;
        readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        public string Url { get; }

        public PidLocalServer(string directory)
        {
            root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!File.Exists(Path.Combine(root, "index.html"))) throw new FileNotFoundException("离线编程资源缺失，请重新安装软件。");
            prefix = "/" + Guid.NewGuid().ToString("N") + "/";
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + prefix + "index.html";
            _ = AcceptLoop();
        }

        async Task AcceptLoop()
        {
            while (!cancellation.IsCancellationRequested)
            {
                try { TcpClient client = await listener.AcceptTcpClientAsync().ConfigureAwait(false); _ = Serve(client); }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { if (cancellation.IsCancellationRequested) break; }
            }
        }

        async Task Serve(TcpClient client)
        {
            using (client)
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token))
            {
                deadline.CancelAfter(15000);
                try
                {
                    var stream = client.GetStream();
                    byte[] buffer = new byte[8192];
                    int used = 0;
                    string request = "";
                    while (!request.Contains("\r\n\r\n") && used < buffer.Length)
                    {
                        int count = await stream.ReadAsync(buffer, used, buffer.Length - used, deadline.Token).ConfigureAwait(false);
                        if (count == 0) return;
                        used += count;
                        request = Encoding.ASCII.GetString(buffer, 0, used);
                    }
                    string[] first = request.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0].Split(' ');
                    if (first.Length != 3 || (first[0] != "GET" && first[0] != "HEAD")) { await NotFound(stream); return; }
                    string path = Uri.UnescapeDataString(first[1].Split('?')[0]);
                    if (!path.StartsWith(prefix, StringComparison.Ordinal) || path.IndexOf('\0') >= 0) { await NotFound(stream); return; }
                    string relative = path.Substring(prefix.Length).Replace('/', Path.DirectorySeparatorChar);
                    string file = Path.GetFullPath(Path.Combine(root, relative));
                    if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) { await NotFound(stream); return; }
                    using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true))
                    {
                        string header = "HTTP/1.1 200 OK\r\nContent-Length: " + input.Length + "\r\nContent-Type: " + Mime(file)
                            + "\r\nCache-Control: no-cache\r\nCross-Origin-Opener-Policy: same-origin\r\nCross-Origin-Embedder-Policy: require-corp\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
                        byte[] head = Encoding.ASCII.GetBytes(header);
                        await stream.WriteAsync(head, 0, head.Length, deadline.Token).ConfigureAwait(false);
                        if (first[0] == "GET") await input.CopyToAsync(stream, 65536, deadline.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception error) when (error is IOException || error is SocketException || error is OperationCanceledException
                    || error is ArgumentException || error is UnauthorizedAccessException || error is IndexOutOfRangeException) { }
            }
        }

        static Task NotFound(NetworkStream stream)
        {
            byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            return stream.WriteAsync(header, 0, header.Length);
        }

        static string Mime(string file)
        {
            switch (Path.GetExtension(file).ToLowerInvariant())
            {
                case ".html": return "text/html; charset=utf-8";
                case ".js": case ".mjs": return "application/javascript; charset=utf-8";
                case ".css": return "text/css; charset=utf-8";
                case ".json": case ".map": return "application/json";
                case ".wasm": return "application/wasm";
                case ".svg": return "image/svg+xml";
                case ".woff": return "font/woff";
                case ".woff2": return "font/woff2";
                case ".ttf": return "font/ttf";
                default: return "application/octet-stream";
            }
        }

        public void Dispose()
        {
            if (cancellation.IsCancellationRequested) return;
            cancellation.Cancel();
            listener.Stop();
        }
    }
}
