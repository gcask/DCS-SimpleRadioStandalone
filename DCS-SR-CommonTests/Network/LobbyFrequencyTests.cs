using System.Collections.Generic;
using System.Globalization;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

[TestClass]
[DoNotParallelize] // the settings are shared
public class LobbyFrequencyTests
{
    [TestMethod]
    [DataRow("en-US")]
    [DataRow("de-DE")]
    public void LobbyFrequenciesAreTheSameInEveryLanguage(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        var settings = SyncedServerSettings.Instance;
        var key = ServerSettingsKeys.GLOBAL_LOBBY_FREQUENCIES.ToString();
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            settings.Decode(new Dictionary<string, string> { [key] = "" });
            settings.Decode(new Dictionary<string, string> { [key] = "248.22, 30" });

            CollectionAssert.AreEqual(new[] { 248.22e6, 30e6 }, settings.GlobalFrequencies);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
            settings.Decode(new Dictionary<string, string> { [key] = "" });
        }
    }
}
