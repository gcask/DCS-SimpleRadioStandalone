using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Providers;

[TestClass]
public class AmbientEffectNameTests
{
    [TestMethod]
    [DataRow("F15", "f15.wav")]
    [DataRow("ah-64_d", "ah-64_d.wav")]
    [DataRow(@"\\example\share\sound", "examplesharesound.wav")]
    [DataRow("../../sound", "sound.wav")]
    [DataRow(@"C:\sound", "csound.wav")]
    public void ACockpitSoundIsOnlyEverAFileOfOurs(string name, string expected)
    {
        Assert.AreEqual(expected, CachedAudioEffectProvider.Instance.GetAmbientEffect(name).FileName);
    }
}
