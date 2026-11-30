using System.Net;
using System.Net.Sockets;

namespace MiddleCsharp.Events.Tests;

internal static class TestPorts
{
    /// <summary>
    /// Reserves a free loopback port and closes it, so connecting to the returned port
    /// is expected to fail. Used to simulate an unavailable Redis without Docker.
    /// </summary>
    public static int FindUnused()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }
}
