using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Tasks;

namespace CompassCal
{
    internal class CompassCal
    {
        private static string SettingsFilePath = "CompassCal.ini";
        private static string calFName = "calDump.json";
        private static readonly TimeSpan CAL_CACHE_DURATION = TimeSpan.FromHours(1);
        private static readonly TimeSpan CAL_ERROR_RETRY_DELAY = TimeSpan.FromMinutes(15);
        private static DateTime? _lastErrorTimeUtc;
        private static Func<Calendar> _getCalendar;
        public static Func<Calendar> GetCalendar => _getCalendar;
        private static object _calCacheLock = new();
        public static volatile Exception LastError;
        public static DateTime? LastUpdated => File.Exists(calFName) ? File.GetLastWriteTime(calFName) : null;
        static async Task Main(string[] prog_args)
        {
            Console.WriteLine($"{nameof(CompassCal)} web server starting...");

            Queue<string> queue = new Queue<string>();
            foreach (string item in prog_args)
            {
                queue.Enqueue(item);
            }


            //Note: to include spaces in the file path, enclose the entire path in double quotes ""
            while (queue.Count > 0)
            {
                string val;
                switch (val = queue.Dequeue().ToLower(CultureInfo.InvariantCulture))
                {
                case "--settings-file":
                    SettingsFilePath = queue.Dequeue();
                    break;
                case "--cal-cachefile":
                    calFName = queue.Dequeue();
                    break;
                default:
                    Console.WriteLine($"Invalid switch - \"{val}\"");
                    break;
                }
            }

            Console.WriteLine($"Loading settings from {SettingsFilePath}");
            var settings = IniTools.ReadSettingsFile(SettingsFilePath, new WebCalSettings());
            while (string.IsNullOrEmpty(settings.Username))
            {
                Console.Write("enter username: ");
                settings.Username = Console.ReadLine();
            }
            while (string.IsNullOrEmpty(settings.Password))
            {
                Console.Write("enter password: ");
                settings.Password = Console.ReadLine();
            }
            IniTools.WriteSettingsFile(SettingsFilePath, settings);
            SimpleWebServer server = null;
            try
            {
                int status = await WebScraper.Initialize();
                // check status
                if (status != 0)
                {
                    Console.Error.WriteLine($"WebScraper failed to initialize (exit code {status}). Exiting...");
                    return;
                }

                _getCalendar = () =>
                {
                    lock (_calCacheLock)
                    {
                        bool isCacheFresh = File.Exists(calFName) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(calFName)) < CAL_CACHE_DURATION;

                        bool isErrorCooldownActive = _lastErrorTimeUtc is DateTime errTime && (DateTime.UtcNow - errTime) < CAL_ERROR_RETRY_DELAY;

                        if (isCacheFresh || (isErrorCooldownActive && File.Exists(calFName)))
                        {
                            return Calendar.LoadFromJson(calFName);
                        }
                        if (isErrorCooldownActive && LastError is Exception prevErr)
                        {
                            // No cache file exists yet; rethrow the recent error
                            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(prevErr).Throw();
                        }


                        try
                        {
                            var myCalendar = WebScraper.ScrapeSchedule(settings.Username, settings.Password).GetAwaiter().GetResult();
                            myCalendar.DumpToJson(calFName);
                            LastError = null;
                            _lastErrorTimeUtc = null;
                            return myCalendar;
                        }
                        catch (Exception e)
                        {
                            Console.Error.WriteLine(e);
                            LastError = e;
                            _lastErrorTimeUtc = DateTime.UtcNow;

                            if (!File.Exists(calFName))
                                throw;
                            return Calendar.LoadFromJson(calFName);
                        }
                    }
                };

                Console.WriteLine("Initializing server...");
                server = new SimpleWebServer(settings);

                //Wait for the server netcode to finish initializing
                while (server.LocalEndPoint == null && server.FatalException == null)
                {
                    System.Threading.Thread.Sleep(1);
                }
                if (server.FatalException != null)
                {
                    Console.WriteLine(server.ErrorMessage);
                    Console.WriteLine(server.FatalException);
                }

                //Note: the following line can fail due to race conditions, since the listening thread might not be initialized yet; this is the reason of the above sleep
                Console.WriteLine("Listening on port " + ((System.Net.IPEndPoint)server.LocalEndPoint).Port);

                GetLocalIPAddresses();

                // keep alive until Ctrl+C so the finally block still runs on exit:
                var exitTcs = new TaskCompletionSource();
                Console.CancelKeyPress += (_, e) =>
                {
                    e.Cancel = true;
                    Console.WriteLine("\nShutting down...");
                    exitTcs.TrySetResult();
                };
                await exitTcs.Task;
            }
            finally
            {
                server?.Dispose();
                await WebScraper.DisposeAsync();
            }
        }

        private class IPAddressComparer : IComparer<IPAddress>
        {
            public int Compare(IPAddress addr1, IPAddress addr2)
            {
                if (addr1.AddressFamily != addr2.AddressFamily)
                {
                    return addr1.AddressFamily - addr2.AddressFamily;
                }
                byte[] addr1bytes = addr1.GetAddressBytes();
                byte[] addr2bytes = addr2.GetAddressBytes();
                if (addr1bytes.Length != addr2bytes.Length)
                {
                    throw new Exception($"Address byte length mismatch ({addr1bytes.Length} vs {addr2bytes.Length})");
                }
                for (int i = 0; i < addr1bytes.Length; ++i)
                {
                    int c = (int)addr1bytes[i] - (int)addr2bytes[i];
                    if (c != 0)
                    {
                        return c;
                    }
                }
                return 0;
            }
        };
        private static readonly IPAddressComparer AddressComparer = new IPAddressComparer();
        private const bool HIDE_LOOPBACK_ADDRS = true;
        private const bool HIDE_V6LINK_LOCAL = false;
        private static void GetLocalIPAddresses()
        {
            List<IPAddress> myIpAddresses = new List<IPAddress>();
            List<IPAddress> loopbackAddresses = new List<IPAddress>();

            // Get all network interfaces on the machine
            NetworkInterface[] networkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
            foreach (NetworkInterface networkInterface in networkInterfaces)
            {
                // Check if the network interface is up and operational
                if (networkInterface.OperationalStatus == OperationalStatus.Up)
                {
                    // Get the IP properties of the network interface
                    var unicastAddresses = networkInterface.GetIPProperties().UnicastAddresses;

                    // Add each unicast address to myIpAddresses
                    foreach (var unicastAddress in unicastAddresses)
                    {
                        var addr = unicastAddress.Address;
                        if (IPAddress.IsLoopback(addr))
                        {
                            loopbackAddresses.Add(addr);
                        }
                        if ((!HIDE_V6LINK_LOCAL || !addr.IsIPv6LinkLocal)
                                && (!HIDE_LOOPBACK_ADDRS || !IPAddress.IsLoopback(addr)))
                        {
                            myIpAddresses.Add(addr);
                        }
                    }
                    ;
                }
            }
            IEnumerable<string> IPAddressListToOrderedStrings(List<IPAddress> list)
            {
                return list.OrderBy(addr => addr, AddressComparer)
                        .Select(addr =>
                        {
                            if (addr.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                            {
                                return "[" + addr.ToString() + "]";
                            }
                            else
                            {
                                return addr.ToString();
                            }
                        });
            }
            void WriteListeningText(string addrType, List<IPAddress> addresses)
            {
                IEnumerable<string> ipStrings = IPAddressListToOrderedStrings(addresses);
                Console.WriteLine($"Listening on {addrType} address{(myIpAddresses.Count() == 1 ? "" : "es")}: {string.Join(", ", ipStrings)}");
            }
            if (myIpAddresses.Count() > 0)
            {
                WriteListeningText("Local IP", myIpAddresses);
            }
            else if (loopbackAddresses.Count() > 0)
            {
                //They should at least have loopback addresses
                WriteListeningText("loopback", loopbackAddresses);
            }
            else
            {
                Console.WriteLine("No network interfaces detected.");
            }
        }

    }
}
