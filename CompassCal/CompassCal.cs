using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace CompassCal
{
    internal class CompassCal
    {
        private static string SettingsFilePath = "CompassCal.ini";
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

            int status = await WebScraper.Initialize(settings.Username, settings.Password);

            Console.WriteLine("Initializing server...");
            var server = new SimpleWebServer(settings);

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

            Thread.Sleep(-1);
            //TODO keep alive, periodically checking upstream for updates

            server.Dispose();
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
