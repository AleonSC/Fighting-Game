using System;
using System.Net;
using System.Net.Sockets;

namespace SquareUp
{
    public interface ITransport : IDisposable
    {
        void Send(IPEndPoint to, byte[] data, int length);
        bool TryReceive(byte[] buffer, out int length, out IPEndPoint from);
    }

    /// <summary>
    /// Non-blocking UDP. Bound to one address: given the Tailscale address, only devices on
    /// the tailnet can reach it, and Tailscale encrypts the traffic.
    /// </summary>
    public class UdpTransport : ITransport
    {
        public const int DefaultPort = 47777;
        readonly Socket socket;
        public IPEndPoint Local => (IPEndPoint)socket.LocalEndPoint;

        public UdpTransport(IPAddress bind, int port = DefaultPort)
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try { socket.Blocking = false; socket.Bind(new IPEndPoint(bind, port)); }
            catch { socket.Dispose(); throw; }
        }

        public void Send(IPEndPoint to, byte[] data, int length)
        {
            try { socket.SendTo(data, 0, length, SocketFlags.None, to); }
            catch (SocketException) { } // lost packets are resent anyway
        }

        public bool TryReceive(byte[] buffer, out int length, out IPEndPoint from)
        {
            length = 0; from = null;
            for (int tries = 0; tries < 32; tries++)
            {
                EndPoint any = new IPEndPoint(IPAddress.Any, 0);
                try
                {
                    if (socket.Available == 0) return false;
                    length = socket.ReceiveFrom(buffer, ref any);
                    from = (IPEndPoint)any; return true;
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock) { return false; }
                catch (SocketException) { } // Windows reports an unreachable peer, or an oversized packet, here: skip it
            }
            return false;
        }

        public void Dispose() => socket.Dispose();
    }
}
