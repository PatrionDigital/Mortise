using System.Collections.Generic;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class MsgPackTests
    {
        private static object RoundTrip(object value)
        {
            byte[] bytes = MsgPack.Encode(value);
            int offset = 0;
            object back = MsgPack.Decode(bytes, ref offset);
            Assert.AreEqual(bytes.Length, offset, "decoder consumed the whole encoding");
            return back;
        }

        [Test] public void Nil() => Assert.IsNull(RoundTrip(null));
        [Test] public void Booleans() { Assert.AreEqual(true, RoundTrip(true)); Assert.AreEqual(false, RoundTrip(false)); }

        [TestCase(0L)] [TestCase(1L)] [TestCase(127L)] [TestCase(128L)] [TestCase(255L)] [TestCase(256L)]
        [TestCase(65535L)] [TestCase(65536L)] [TestCase(4294967295L)] [TestCase(4294967296L)]
        [TestCase(-1L)] [TestCase(-32L)] [TestCase(-33L)] [TestCase(-128L)] [TestCase(-129L)]
        [TestCase(-32768L)] [TestCase(-32769L)] [TestCase(-2147483648L)] [TestCase(-2147483649L)] [TestCase(long.MinValue)]
        public void Integers(long value) => Assert.AreEqual(value, RoundTrip(value));

        [Test] public void IntsOfEveryClrWidthEncodeAsLongs()
        {
            Assert.AreEqual(5L, RoundTrip(5));
            Assert.AreEqual(5L, RoundTrip((short)5));
            Assert.AreEqual(5L, RoundTrip((byte)5));
            Assert.AreEqual(5L, RoundTrip(5u));
        }

        [Test] public void Uint64AboveLongMaxComesBackAsUlong() =>
            Assert.AreEqual(ulong.MaxValue, RoundTrip(ulong.MaxValue));

        [Test] public void Doubles() { Assert.AreEqual(1.5, RoundTrip(1.5)); Assert.AreEqual(2.5, (double)RoundTrip(2.5f)); }

        [Test] public void Strings()
        {
            Assert.AreEqual("", RoundTrip(""));
            Assert.AreEqual("hello", RoundTrip("hello"));
            Assert.AreEqual("日本語", RoundTrip("日本語"));
            Assert.AreEqual(new string('x', 40), RoundTrip(new string('x', 40)));      // str8
            Assert.AreEqual(new string('x', 300), RoundTrip(new string('x', 300)));    // str16
            Assert.AreEqual(new string('x', 70000), RoundTrip(new string('x', 70000)));// str32
        }

        [Test] public void Binary() => CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, (byte[])RoundTrip(new byte[] { 1, 2, 3 }));

        [Test] public void Arrays()
        {
            var back = (object[])RoundTrip(new object[] { 1, "a", null, new object[] { true } });
            Assert.AreEqual(4, back.Length);
            Assert.AreEqual(1L, back[0]);
            Assert.AreEqual("a", back[1]);
            Assert.IsNull(back[2]);
            Assert.AreEqual(true, ((object[])back[3])[0]);
            Assert.AreEqual(20, ((object[])RoundTrip(new object[20])).Length);   // array16
        }

        [Test] public void Maps()
        {
            var back = (Dictionary<object, object>)RoundTrip(new Dictionary<string, object> { ["rgb"] = true, ["n"] = 3 });
            Assert.AreEqual(true, back["rgb"]);
            Assert.AreEqual(3L, back["n"]);
        }

        [Test] public void Ext()
        {
            var back = (MsgPackExt)RoundTrip(new MsgPackExt(0, new byte[] { 1 }));   // Neovim Buffer handle
            Assert.AreEqual(0, back.Type);
            CollectionAssert.AreEqual(new byte[] { 1 }, back.Data);
        }

        [Test] public void KnownBytes()
        {
            // ["nvim_get_api_info" request]: fixarray(4) [0, 1, "nvim_get_api_info", []]
            byte[] expected = { 0x94, 0x00, 0x01, 0xB1 }
                ;
            byte[] bytes = MsgPack.Encode(new object[] { 0, 1, "nvim_get_api_info", new object[0] });
            CollectionAssert.AreEqual(expected, new[] { bytes[0], bytes[1], bytes[2], bytes[3] });
            Assert.AreEqual(0x90, bytes[bytes.Length - 1]);
        }

        [Test] public void IncompleteBufferThrowsAndLeavesOffsetAlone()
        {
            byte[] whole = MsgPack.Encode(new object[] { "abc", 12345 });
            byte[] cut = new byte[whole.Length - 2];
            System.Array.Copy(whole, cut, cut.Length);
            int offset = 0;
            Assert.Throws<MsgPackIncompleteException>(() => MsgPack.Decode(cut, ref offset));
            Assert.AreEqual(0, offset);
        }

        [Test] public void DecodeAdvancesAcrossConsecutiveValues()
        {
            var ms = new System.IO.MemoryStream();
            MsgPack.Encode("a", ms); MsgPack.Encode(7, ms);
            byte[] bytes = ms.ToArray();
            int offset = 0;
            Assert.AreEqual("a", MsgPack.Decode(bytes, ref offset));
            Assert.AreEqual(7L, MsgPack.Decode(bytes, ref offset));
            Assert.AreEqual(bytes.Length, offset);
        }
    }
}
