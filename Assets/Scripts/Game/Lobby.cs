using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace SquareUp
{
    /// <summary>The online waiting room: while it is open, friends on your tailnet can call you and you can call them.</summary>
    public class Lobby : IDisposable
    {
        public NetGame Net { get; private set; }
        public IPAddress Address { get; private set; }
        public List<Tailnet.Device> Devices { get; private set; } = new List<Tailnet.Device>();
        public string Typed = "", Problem = "", Calling = "";
        public double CallingSince { get; private set; }

        readonly int fighter;
        Task<List<Tailnet.Device>> search; Task<IPAddress> resolve; double nextSearch, nextOpen;

        public Lobby(int fighterIndex, string lastTyped) { fighter = fighterIndex; Typed = lastTyped; }

        public void Update(double now)
        {
            if (Net == null) { if (now >= nextOpen) { nextOpen = now + 2; Open(); } return; }
            Net.Poll(now);
            if (search != null && search.IsCompleted) { if (search.Status == TaskStatus.RanToCompletion) Devices = search.Result; search = null; nextSearch = now + 5; }
            if (search == null && now >= nextSearch) search = Tailnet.FindDevices();
            if (resolve != null && resolve.IsCompleted)
            {
                var ip = resolve.Status == TaskStatus.RanToCompletion ? resolve.Result : null; resolve = null;
                if (ip == null) Problem = "That isn't a device on your tailnet."; else Call(Typed.Trim(), ip, now);
            }
        }

        void Open()
        {
            Address = Tailnet.LocalAddress();
            if (Address == null) { Problem = "Tailscale isn't connected. Open it and sign in, and this will carry on by itself."; return; }
            try { Net = new NetGame(new UdpTransport(Address), fighter); Problem = ""; }
            catch (SocketException) { Problem = $"Port {UdpTransport.DefaultPort} is in use. Is the game already open on this computer?"; }
        }

        public void Call(string name, IPAddress ip, double now)
        {
            if (Net == null) return;
            if (ip.Equals(Address)) { Problem = "That's this computer. Call your friend's."; return; }
            Problem = ""; Calling = name; CallingSince = now; Net.Call(new IPEndPoint(ip, UdpTransport.DefaultPort));
        }
        public void CallTyped() { if (Net != null && resolve == null && Typed.Trim() != "") { Problem = ""; resolve = Tailnet.Resolve(Typed); } }

        /// <summary>The opponent's device name, or their address if it isn't known.</summary>
        public string NameOf(IPEndPoint peer)
        {
            foreach (var d in Devices) if (d.Address.Equals(peer.Address)) return d.Name;
            return peer.Address.ToString();
        }
        public void Dispose() { Net?.Dispose(); Net = null; }
    }
}
