using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

[TestClass]
[DoNotParallelize] // the settings are shared
public class HttpServerStopTests
{
    // Without the fix this ends the whole test run, as it did the server. Not every time, hence 50 times.
    [TestMethod]
    public void Stop_WhileWaitingForARequest()
    {
        var settings = ServerSettingsStore.Instance;
        settings.SetServerSetting(ServerSettingsKeys.HTTP_SERVER_PORT, FreePort().ToString());
        settings.SetServerSetting(ServerSettingsKeys.HTTP_SERVER_ENABLED, true);
        try
        {
            for (var i = 0; i < 50; i++)
            {
                var server = new HttpServer(new ConcurrentDictionary<string, SRClientBase>(), null);
                server.Start();
                server.Stop();
                Thread.Sleep(10);
            }
        }
        finally
        {
            settings.SetServerSetting(ServerSettingsKeys.HTTP_SERVER_ENABLED, false);
        }
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
