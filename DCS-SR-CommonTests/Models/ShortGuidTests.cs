using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Models;

[TestClass]
public class ShortGuidTests
{
    [TestMethod]
    public void TryDecode_ReadsWhatEncodeWrites()
    {
        for (var i = 0; i < 100; i++)
        {
            var guid = Guid.NewGuid();
            Assert.IsTrue(ShortGuid.TryDecode(ShortGuid.Encode(guid), out var decoded));
            Assert.AreEqual(guid, decoded);
            Assert.AreEqual(ShortGuid.Decode(ShortGuid.Encode(guid)), decoded);
        }
    }

    // Ids come from other people's programs, and the server passes them on as they are.
    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("not a guid")]
    [DataRow("!!!!!!!!!!!!!!!!!!!!!!")]
    [DataRow("AAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void AnInvalidIdIsAnUnknownClient(string id)
    {
        Assert.IsFalse(ShortGuid.TryDecode(id, out _));
        Assert.IsFalse(ConnectedClientsSingleton.Instance.TryGetValue(id, out _));
        Assert.IsFalse(ConnectedClientsSingleton.Instance.TryRemove(id, out _));
    }
}
