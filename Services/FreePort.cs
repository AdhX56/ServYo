using System.Net;
using System.Net.Sockets;

namespace SimpleFtp.Services;

// Picks random, high ("far") TCP ports that are free right now, so the Randomize (R) button never hands back a port
// that is already in use by this or another program. "Far" = the private / dynamic range (20000-60000), well away
// from the common service ports, which keeps clashes very unlikely in the first place.
static class FreePort
{
    static readonly Random rng = new();
    const int Low = 20000, High = 60000;

    // True only if the port can actually be bound right now (nothing else is listening on it).
    public static bool IsFree(int port)
    {
        try
        {
            using var l = new TcpListener(IPAddress.Any, port);
            l.Start();
            l.Stop();
            return true;
        }
        catch { return false; }
    }

    // A random free port in the far range, avoiding the given ports. On the (near impossible) chance nothing free is
    // found after many tries, returns a random value in range anyway so the button always does something.
    public static int Random(params int[] avoid)
    {
        for (int i = 0; i < 300; i++)
        {
            int p = rng.Next(Low, High + 1);
            if (Array.IndexOf(avoid, p) < 0 && IsFree(p)) return p;
        }
        int f = rng.Next(Low, High + 1);
        while (Array.IndexOf(avoid, f) >= 0) f = rng.Next(Low, High + 1);
        return f;
    }

    // A pair of distinct free far ports for FTP and SFTP.
    public static (int ftp, int sftp) RandomPair()
    {
        int ftp = Random();
        int sftp = Random(ftp);
        return (ftp, sftp);
    }
}
