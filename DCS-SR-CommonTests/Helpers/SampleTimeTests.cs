using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Helpers;

[TestClass]
public class SampleTimeTests
{
    // One sample less in every buffer of a sound device is a gap that repeats hundreds of times a second.
    [TestMethod]
    [DataRow(16_000)]
    [DataRow(44_100)]
    [DataRow(48_000)]
    public void SamplesSurviveBeingTurnedIntoTime(int sampleRate)
    {
        for (var samples = 0; samples < 10_000; samples++)
        {
            Assert.AreEqual(samples, Constants.SamplesToTimeSpan(samples, sampleRate).TotalSamples(sampleRate));
        }
    }
}
