using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CompassCal
{
    public enum LogSeverity
    {
        Information = 0,
        Warning = 1,
        Error = 2,
    }
    internal static class SharedTools
    {
        public static event Action<string, LogSeverity> OnLogWarning = (string message, LogSeverity severity) => { };

        public static void LogWarning(string ComponentName, string message, LogSeverity LogSeverity = LogSeverity.Warning)
        {
            string ThreadName = System.Threading.Thread.CurrentThread.Name;
            if (!string.IsNullOrEmpty(ThreadName))
            {
                message = $"({ThreadName}) " + message;
            }
            LogSeverity = (LogSeverity)Math.Max(0, Math.Min((int)LogSeverity, 2));
            string msgType = Enum.GetName(typeof(LogSeverity), LogSeverity);
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            message = $"{timestamp} [{msgType}] {ComponentName} - {message}";
            Console.WriteLine(message);
            System.Diagnostics.Debug.WriteLine(message);
            OnLogWarning(message, LogSeverity);
        }
        public static void ForceDisconnect(this System.Net.Sockets.Socket socket)
        {
            socket.Shutdown(System.Net.Sockets.SocketShutdown.Both);
            socket.Close();
        }
        public static void HandleUnexpectedException(Exception e, LogSeverity? severity = null, [CallerFilePath] string callerFilePath = "")
        {
            if (severity.HasValue)
            {
                string callingClassName = Path.GetFileNameWithoutExtension(callerFilePath);
                LogWarning(callingClassName, e.Message, severity.Value);
            }
#if DEBUG
            if (!System.Diagnostics.Debugger.IsAttached)
            {
                System.Diagnostics.Debugger.Launch();
            }
            System.Diagnostics.Debugger.Break();
#endif
        }
    }
    internal static class SharedConstants
    {
        public static readonly Encoding UTF8 = Encoding.UTF8;

        public static readonly ushort DefaultPort = 8008;
    }
    public static class IPAddressExtensions
    {
        public static string ToCommonString(this IPAddress addr)
        {
            if (addr.IsIPv4MappedToIPv6)
            {
                addr = addr.MapToIPv4();
            }
            return (addr.AddressFamily == AddressFamily.InterNetworkV6)
                            ? "[" + addr.ToString() + "]" : addr.ToString();
        }
        public static string ToCommonString(this IPEndPoint ep)
        {
            return ep.Address.ToCommonString() + ':' + ep.Port;
        }
    }
    internal class SimpleWebServer
    {
        private const string CRLF = "\r\n";

        public EndPoint LocalEndPoint => listenerSocket?.LocalEndPoint;


        public volatile string ErrorMessage = null;//Note: this gets updated in the listenerThread
        /// <summary>
        /// If not null, contains a fatal exception that was thrown on a child Thread
        /// </summary>
        public volatile Exception FatalException = null;

        private readonly Socket listenerSocket;
        private readonly int listenPort;
        protected readonly int overduetimeout;
        internal bool useAllowList;
        public readonly IPFilter AllowList;
        public readonly IPFilter BlockList;

        public SimpleWebServer(WebCalSettings settings)
        {
            this.listenPort = settings.ListenPort;
            this.overduetimeout = settings.OverdueTimeout;
            this.useAllowList = settings.UseAllowList;
            this.AllowList = settings.AllowList;
            this.BlockList = settings.BlockList;
            bool initializing = true;
            int retries = 0;
            while (initializing)
            {
                try
                {
                    // Create a listener socket that can accept both IPv4 and IPv6 connections
                    listenerSocket = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp);

                    // Set the socket to accept both IPv4 and IPv6 connections
                    listenerSocket.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.IPv6Only, false);

                    // Bind the socket to any address and the specified port
                    listenerSocket.Bind(new IPEndPoint(IPAddress.IPv6Any, listenPort));
                    listenerSocket.Listen(10); // Listen for incoming connections, with a specified backlog
                    initializing = false;
                }
                catch (Exception)
                {
                    if (settings.MaxAdjustListenPortOnBindFail > retries++)
                    {
                        Console.WriteLine($"Port {listenPort} is already in use. Trying {listenPort + 1} instead.");
                        listenPort++;
                    }
                    else
                    {
                        //ErrorMessage = e.Message;
                        ErrorMessage = $"Failed to bind a port after {retries} tr{(retries == 1 ? "y" : "ies")}. Ports number {listenPort - retries + 1} to {listenPort} are already in use. Exiting.";
                        return;
                    }
                }
            }
            _ = StartAcceptTcpClients();
        }
        private async Task StartAcceptTcpClients()
        {
            try
            {
                while (!disposing)
                {
                    //Note: AcceptTcpClient blocks until a connection is made
                    //Note: apparently tcpListener.AcceptTcpClient(); is so blocking, if it's in a Thread, it even blocks calls to that thread's .Abort() method 
                    //TcpClient client = tcpListener.AcceptTcpClient();
                    Socket client = await Task.Factory.StartNew(() => listenerSocket.Accept());
                    new Thread(() =>
                    {
                        try
                        {
                            IPEndPoint remoteEndpoint = (IPEndPoint)client.RemoteEndPoint;
                            if (BlockList.Contains(remoteEndpoint.Address)
                                || (useAllowList && !AllowList.Contains(remoteEndpoint.Address))
                                    )
                            {
                                client.ForceDisconnect();
                                return;
                            }
                            OnNewClientConnect(client);
                        }
                        catch (Exception e)
                        {
                            //TODO handle exception
                            Console.WriteLine(e);
                        }
                        finally
                        {
                            client.Close();
                        }
                    }).Start();
                }
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.Interrupted && disposing)
            {
                // Expected when _listener.Stop() or _listener.Close() is called during shutdown
            }
            catch (Exception e) { FatalException = e; }
        }
        private void OnNewClientConnect(Socket client)
        {
            client.NoDelay = true;
            Guid uuid = Guid.NewGuid();
            bool isLoopback = IPAddress.IsLoopback(((IPEndPoint)client.RemoteEndPoint).Address);
            try
            {
                //Console.WriteLine($"Incoming connection from {client.RemoteEndPoint}...");
                using (NetworkStream stream = new NetworkStream(client))
                {
                    stream.ReadTimeout = overduetimeout;
                    stream.WriteTimeout = overduetimeout;
                    using (BinaryNetworkReader reader = new BinaryNetworkReader(stream))
                    using (BinaryNetworkWriter writer = new BinaryNetworkWriter(stream))
                    {
                        try
                        {
                            Thread.Sleep(100);//wait to see if there's any data
                            if (client.Available > 0)
                            {
                                string request = SharedConstants.UTF8.GetString(reader.ReadBytes(client.Available));
                                string[] lines = request.Split(new string[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                                if (lines.Length > 0)
                                {
                                    string[] line1 = lines[0].Split(' ');

                                    if (line1.Length >= 3)
                                    {
                                        string method = line1[0];
                                        string uri = line1[1];
                                        string protocol = line1[2];

                                        Dictionary<string, string> parseHeaders(IEnumerable<string> headerLines)
                                        {
                                            var h = headerLines.Select(line => line.Split(new char[] { ':' }, 2));
                                            Dictionary<string, string> headerDict = new Dictionary<string, string>();
                                            foreach (string[] entry in h)
                                            {
                                                string k = entry[0];
                                                string v = entry.Length > 1 ? entry[1] : "";
                                                if (v.StartsWith(" "))
                                                {
                                                    v = v.Substring(1);
                                                }
                                                if (headerDict.TryGetValue(k, out string headerval) && headerval.Length > 0)
                                                {
                                                    headerDict[k] += ", " + headerval;
                                                }
                                                else
                                                {
                                                    headerDict[k] = v;
                                                }
                                            }
                                            return headerDict;
                                        }

                                        var headers = parseHeaders(lines.Skip(1).TakeWhile(line => line.Length > 0));

                                        if (headers.TryGetValue("Upgrade", out string ug) && ug.Equals("websocket")
                                                && headers.TryGetValue("Sec-WebSocket-Key", out string wskey))
                                        {
                                            /*writer.Write(SharedConstants.UTF8.GetBytes("HTTP/1.1 101 Switching Protocols" + CRLF
                                                + "Connection: Upgrade" + CRLF
                                                + $"Date: {DateTime.UtcNow:R}{CRLF}"
                                                + "Upgrade: websocket" + CRLF
                                                + "Sec-WebSocket-Accept: " + Convert.ToBase64String(
                                                    System.Security.Cryptography.SHA1.Create().ComputeHash(
                                                        SharedConstants.UTF8.GetBytes(wskey + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"
                                                        )
                                                    )
                                                ) + CRLF
                                                + CRLF));
                                            Stopwatch timeoutTimer = Stopwatch.StartNew();
                                            bool closing = false;
                                            while (client.Connected && !disposing && !closing)
                                            {
                                                if (timeoutTimer.ElapsedMilliseconds > 5000)
                                                {
                                                    break;//terminate connection
                                                }
                                                if (client.Available <= 0)
                                                {
                                                    Thread.Sleep(10);
                                                    continue;
                                                }
                                                timeoutTimer.Restart();
                                                string message = DecodeWebSocketMessage(reader.ReadBytes(client.Available), out closing, out bool ping);
                                                if (closing)
                                                {
                                                    break;
                                                }
                                                else if (ping)
                                                {
                                                    SendWebSocketMessage(writer, message, opcode: 0xA);
                                                }
                                                else if (message.Length > 0)
                                                {
                                                    SendWebSocketMessage(writer, message + WebSocketReplyMessageSeparator + GenerateWebResponse(method, message, isLoopback: isLoopback, includeHttpHeaders: false));
                                                }
                                            }
                                            if (client.Connected)
                                            {
                                                //send close message
                                                short closeStatus = (short)(disposing ? 1001 : 1000);
                                                byte[] bytes = BitConverter.GetBytes(IPAddress.HostToNetworkOrder((short)closeStatus));
                                                SendWebSocketMessage(writer, "", opcode: 0x8, bytes);
                                            }*/
                                        }
                                        else
                                        {
                                            //Console.WriteLine($"Web browser {method} {uri} from {client.RemoteEndPoint}. Sending response...");
                                            writer.Write(SharedConstants.UTF8.GetBytes(GenerateWebResponse(method, uri, isLoopback: isLoopback, includeHttpHeaders: true, closing: true)));
                                            writer.Flush();
                                            //Console.WriteLine($"Responded to {method} {uri} from {client.RemoteEndPoint}. Terminating connection.");
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception e)
                        {
                            if (e is not IOException)
                            {
                                Console.WriteLine(e);
                            }
                        }
                        finally
                        {
                            reader.Close();
                            writer.Close();
                            stream.Close();
                        }
                    }
                }
            }
            catch (Exception e)
            {
                //TODO handle exception
                Console.WriteLine(e);
            }
            finally
            {
                client.Close();
                client.Dispose();
            }
        }

        private struct UriResource
        {
            public readonly string ContentType;
            public readonly Func<bool, string> Generator;
            public UriResource(string contentType, Func<bool, string> generator)
            {
                ContentType = contentType;
                Generator = generator;
            }
        }
        private Dictionary<string, UriResource> uriProviders;
        private string GenerateWebResponse(string method, string uri, bool isLoopback, bool closing = false, bool includeHttpHeaders = true)
        {
            // see https://datatracker.ietf.org/doc/html/rfc2616

            string statusText = "200 OK";
            string title = nameof(CompassCal);

            if (uri.StartsWith("/"))
            {
                uri = uri.Substring(1);
            }

            if (uriProviders == null)
            {
                uriProviders = new Dictionary<string, UriResource>(){
                    {"favicon.ico", new UriResource("image/png", static (_)=>"") },
                    {"calendar.ics", new UriResource("text/calendar; charset=utf-8", static (loopback)=>{
                        return CompassCal.GetCalendar().ToString();
                    }) },
                };
            }
            string body;
            string contentType;
            try
            {
                if (uriProviders.TryGetValue(uri, out var provider))
                {
                    body = provider.Generator(isLoopback);
                    contentType = provider.ContentType;
                }
                else
                {
                    _ = CompassCal.GetCalendar();
                    string lastUpdatedHtml = CompassCal.LastUpdated is DateTime updated
                        ? $"<p>Last Updated: <time datetime=\"{updated:o}\">{updated:yyyy-MM-dd 'at' HH:mm}</time></p>"
                        : "";
                    var lastError = CompassCal.LastError;
                    string errorHtml = lastError is not null
                        ? "<h2>Last Scrape Error</h2><pre>" + WebUtility.HtmlEncode(lastError.ToString()) + "</pre>"
                        : "<p>Status: OK</p>";

                    body = $"<!DOCTYPE html>{CRLF}<html lang=\"en\">" +
                    $"<head>" +
                    $"<meta name=\"generator\" content=\"CompassCal via https://github.com\" />" +
                    $"<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />" +
                    $"<meta name=\"color-scheme\" content=\"dark light\" />" +
                    $"<title>{title}</title>" +
                    $"<style>" +
                    #region webinterface_style
                    $@"" +
                    #endregion webinterface_style
                    $"</style>" +
                    $"</head>" +
                    $"<body>" +
                    $"<h1>{title}</h1>" +
                    $"<p><a href=\"/calendar.ics\">calendar.ics</a></p>" +
                    lastUpdatedHtml +
                    errorHtml +
                    $"</body>" +
                    $"</html>";
                    contentType = "text/html; charset=utf-8";
                }
            }
            catch (Exception ex)
            {
                statusText = "500 Internal Server Error";
                body = $"<!DOCTYPE html>{CRLF}<html lang=\"en\">" +
                $"<head>" +
                $"<meta name=\"color-scheme\" content=\"dark light\" />" +
                $"<title>500 - {title}</title>" +
                $"</head>" +
                $"<body>" +
                $"<h1>500 Internal Server Error</h1>" +
                $"<pre>{WebUtility.HtmlEncode(ex.ToString())}</pre>" +
                $"</body>" +
                $"</html>";
                contentType = "text/html; charset=utf-8";
            }
            if (!includeHttpHeaders)
            {
                return body;
            }

            string[] headersArr = new string[]{
                $"Date: {DateTime.UtcNow:R}",
                $"Cache-Control: no-store, no-cache, must-revalidate, max-age=0",
                $"Pragma: no-cache",
                $"Content-Type: {contentType}",
                $"Content-Length: {SharedConstants.UTF8.GetByteCount(body)}",
            };
            if (closing)
            {
                headersArr = headersArr.Append("Connection: close").ToArray();
            }
            string headers = string.Join(CRLF, headersArr) + CRLF;

            return $"HTTP/1.1 {statusText}{CRLF}{headers}{CRLF}{body}";
        }

        public event Action OnDispose = () => { };
        private bool disposed = false;
        /// <summary>
        /// used to tell notify the child threads to stop
        /// </summary>
        private volatile bool disposing = false;
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
        protected virtual void Dispose(bool disposing)
        {
            if (!disposed)
            {
                if (disposing)
                {
                    // Dispose managed resources here

                    this.disposing = true;//let child threads know it's disposing time
                    OnDispose();
                    Thread.Sleep(1000);//try to wait for child threads to stop on their own
                    if (listenerSocket.Connected)
                    {
                        listenerSocket.Shutdown(SocketShutdown.Both);
                    }
                    //foreach (Socket client in ConnectedClients)
                    //{
                    //    client.Close();
                    //    client.Dispose();
                    //}
                    listenerSocket.Close();
                    listenerSocket.Dispose();
                }

                // Dispose unmanaged resources here

                disposed = true;
            }
        }
        ~SimpleWebServer()
        {
            Dispose(false);
        }

    }
}