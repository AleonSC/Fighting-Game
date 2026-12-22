using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace SquareUp
{
    /// <summary>Finds this device's Tailscale address and the other devices on the tailnet.</summary>
    public static class Tailnet
    {
        public struct Device { public string Name; public IPAddress Address; }

        /// <summary>Tailscale hands out addresses in 100.64.0.0/10.</summary>
        public static bool InRange(IPAddress a)
        {
            if (a.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = a.GetAddressBytes();
            return b[0] == 100 && b[1] >= 64 && b[1] < 128;
        }

        /// <summary>This device's Tailscale address, or null when Tailscale is not connected.</summary>
        public static IPAddress LocalAddress()
        {
            IPAddress found = null;
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus == OperationalStatus.Down) continue;
                    bool named = (n.Name + n.Description).IndexOf("tailscale", StringComparison.OrdinalIgnoreCase) >= 0;
                    foreach (var u in n.GetIPProperties().UnicastAddresses)
                        if (InRange(u.Address)) { if (named) return u.Address; found = found ?? u.Address; }
                }
            }
            catch (Exception) { }
            return found;
        }

        static readonly string[] Tools =
        {
            @"C:\Program Files\Tailscale\tailscale.exe", "/Applications/Tailscale.app/Contents/MacOS/Tailscale",
            "/usr/bin/tailscale", "/usr/local/bin/tailscale", "/opt/homebrew/bin/tailscale",
        };

        /// <summary>Online computers, from the tailscale command. Empty if it is unavailable: typing an address still works.</summary>
        public static Task<List<Device>> FindDevices() => Task.Run(() =>
        {
            foreach (var tool in Tools)
            {
                if (!System.IO.File.Exists(tool)) continue;
                try
                {
                    var info = new ProcessStartInfo(tool, "status") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                    info.EnvironmentVariables["TAILSCALE_BE_CLI"] = "1"; // the Mac app doubles as the command
                    using (var p = Process.Start(info))
                    {
                        var read = p.StandardOutput.ReadToEndAsync();
                        if (!read.Wait(4000)) { p.Kill(); continue; }
                        return Parse(read.Result, LocalAddress());
                    }
                }
                catch (Exception) { }
            }
            return new List<Device>();
        });

        /// <summary>Lines look like: 100.101.102.103  laptop  alice@  windows  active; direct ...</summary>
        public static List<Device> Parse(string status, IPAddress self)
        {
            var list = new List<Device>();
            foreach (var line in status.Split('\n'))
            {
                var c = line.Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                if (c.Length < 4 || !IPAddress.TryParse(c[0], out var ip) || !InRange(ip) || ip.Equals(self)) continue;
                if (c[3] == "iOS" || c[3] == "android" || c[3] == "tvOS" || c[1].EndsWith(".mullvad.ts.net")) continue;
                if (Array.IndexOf(c, "offline", 4) >= 0 || Array.IndexOf(c, "offline,", 4) >= 0) continue;
                list.Add(new Device { Name = c[1].Split('.')[0], Address = ip });
            }
            return list;
        }

        /// <summary>Turns a typed address or MagicDNS name into an address on the tailnet, or null.</summary>
        public static Task<IPAddress> Resolve(string text) => Task.Run(() =>
        {
            text = text.Trim();
            if (IPAddress.TryParse(text, out var ip)) return InRange(ip) ? ip : null;
            try { foreach (var a in Dns.GetHostAddresses(text)) if (InRange(a)) return a; } catch (Exception) { }
            return null;
        });
    }
}
