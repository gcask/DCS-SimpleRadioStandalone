using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Settings;

[TestClass]
[DoNotParallelize] // the settings are shared
public class ProfileChangeTests
{
    private readonly Dictionary<ProfileSettingsKeys, object> _heard = [];

    // Radios and voices keep a copy of what they use, and only hear about it this way.
    [TestMethod]
    public void AnotherProfileTellsEveryoneItsSettings()
    {
        var store = GlobalSettingsStore.Instance.ProfileSettingsStore;
        store.AddNewProfile("quiet");
        try
        {
            store.CurrentProfileName = "quiet";
            store.SetClientSettingBool(ProfileSettingsKeys.NATOTone, false);
            store.SetClientSettingFloat(ProfileSettingsKeys.Radio3Channel, -1);
            store.OnSettingChanged += Listen;

            store.CurrentProfileName = "default";
            Assert.AreEqual(true, _heard[ProfileSettingsKeys.NATOTone]);
            Assert.AreEqual(0f, _heard[ProfileSettingsKeys.Radio3Channel]);

            store.CurrentProfileName = "quiet";
            Assert.AreEqual(false, _heard[ProfileSettingsKeys.NATOTone]);
            Assert.AreEqual(-1f, _heard[ProfileSettingsKeys.Radio3Channel]);
        }
        finally
        {
            store.OnSettingChanged -= Listen;
            store.CurrentProfileName = "default";
        }
    }

    private void Listen(object store, ObservableSettingsStore<ProfileSettingsKeys>.SettingChangedEventArgs change)
    {
        _heard[change.Key] = change.Value;
    }
}
