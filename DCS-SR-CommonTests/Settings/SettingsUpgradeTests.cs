using System;
using System.IO;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Settings;

[TestClass]
[DoNotParallelize] // the folder of the settings is shared
public class SettingsUpgradeTests
{
    [TestMethod]
    [DataRow("Version=1\nIncomingAudioAGCTarget=14000", -8)]
    [DataRow("Version=1\nIncomingAudioAGCTarget=30000", -1)]
    [DataRow("Version=1", -8, DisplayName = "saved by a version without this setting")]
    [DataRow("Version=1\nIncomingAudioAGCTarget=0", -8)]
    public void TheLoudnessIsConverted(string settings, int expected)
    {
        var store = Load("[Client Settings]\n" + settings + "\n");

        Assert.AreEqual(expected, store.GetClientSettingInt(GlobalSettingsKeys.IncomingAudioAGCTarget));
    }

    private static GlobalSettingsStore Load(string file)
    {
        var folder = Directory.CreateTempSubdirectory("srs-settings");
        var before = GlobalSettingsStore.Path;
        try
        {
            GlobalSettingsStore.Path = folder.FullName + Path.DirectorySeparatorChar;
            File.WriteAllText(GlobalSettingsStore.Path + "global.cfg", file);
            return (GlobalSettingsStore)Activator.CreateInstance(typeof(GlobalSettingsStore), true);
        }
        finally
        {
            GlobalSettingsStore.Path = before;
        }
    }
}
