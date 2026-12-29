using System;
using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Providers;

[TestClass]
[DoNotParallelize] // the settings are shared
public class ClientEffectsPipelineTests
{
    private const int BufferLength = 480;

    [TestMethod]
    [DataRow(true, false, true)]
    [DataRow(false, false, false, DisplayName = "background noise is switched off")]
    [DataRow(true, true, false, DisplayName = "no effects on a lobby frequency")]
    public void NoiseIsOnlyThereWhenItShouldBe(bool backgroundNoise, bool noAudioEffects, bool expected)
    {
        var profile = GlobalSettingsStore.Instance.ProfileSettingsStore;
        profile.SetClientSettingBool(ProfileSettingsKeys.RadioBackgroundNoiseEffect, backgroundNoise);
        try
        {
            using var pipeline = new ClientEffectsPipeline();
            using var call = SilentCall(noAudioEffects);
            var noise = Enumerable.Repeat(1f, BufferLength).ToArray();
            var output = new float[BufferLength];
            pipeline.ProcessSegments(output, [call], noise, noise);

            Assert.AreEqual(expected, output.Any(sample => sample != 0));
        }
        finally
        {
            profile.SetClientSettingBool(ProfileSettingsKeys.RadioBackgroundNoiseEffect, true);
        }
    }

    [TestMethod]
    public void AnAMCallDoesNotStartWithAClick()
    {
        var interference = ServerSettingsKeys.IRL_RADIO_RX_INTERFERENCE.ToString();
        SyncedServerSettings.Instance.Decode(new Dictionary<string, string> { [interference] = "true" });
        try
        {
            using var pipeline = new ClientEffectsPipeline();
            for (var i = 0; i < 10; i++)
            {
                using var call = SilentCall();
                var output = new float[BufferLength];
                pipeline.ProcessSegments(output, [call], [], []);
                Assert.IsLessThan(0.01f, output.Max(Math.Abs));
            }
        }
        finally
        {
            SyncedServerSettings.Instance.Decode(new Dictionary<string, string> { [interference] = "false" });
        }
    }

    private static TransmissionFrame SilentCall(bool noAudioEffects = false)
    {
        var audio = new PooledArray<float>(BufferLength);
        audio.Span.Clear();
        return new TransmissionFrame
        {
            Guid = Guid.NewGuid(), Audio = audio,
            Receiver = new ClientAudioReceiver
            {
                Modulation = Modulation.AM, Frequency = 251e6, Volume = 1, Decryptable = true,
                ReceivedPowerDbm = RadioCalculator.DefaultReceivedPowerDbm, NoAudioEffects = noAudioEffects
            }
        };
    }
}
