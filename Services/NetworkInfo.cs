using System.Net;
using System.Net.Sockets;

namespace SimpleFtp.Services;

sealed class NetworkInfo : INetworkInfo
{
    public string LocalIp()
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0);
            s.Connect("8.8.8.8", 80);
            return ((IPEndPoint)s.LocalEndPoint!).Address.ToString();
        }
        catch { return "127.0.0.1"; }
    }
}
