using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// The subset of msgpack Neovim's RPC uses, written here rather than depended upon: the
    /// wire format is small, and a codec dependency would be the package's only one.
    /// Integers decode to <c>long</c> (or <c>ulong</c> above <c>long.MaxValue</c>), floats to
    /// <c>double</c>, arrays to <c>object[]</c>, maps to <c>Dictionary&lt;object,object&gt;</c>.
    /// </summary>
    internal static class MsgPack
    {
        internal static byte[] Encode(object value)
        {
            var ms = new MemoryStream();
            Encode(value, ms);
            return ms.ToArray();
        }

        internal static void Encode(object value, Stream s)
        {
            switch (value)
            {
                case null: s.WriteByte(0xC0); return;
                case bool b: s.WriteByte(b ? (byte)0xC3 : (byte)0xC2); return;
                case sbyte v: EncodeInt(v, s); return;
                case byte v: EncodeUInt(v, s); return;
                case short v: EncodeInt(v, s); return;
                case ushort v: EncodeUInt(v, s); return;
                case int v: EncodeInt(v, s); return;
                case uint v: EncodeUInt(v, s); return;
                case long v: EncodeInt(v, s); return;
                case ulong v: EncodeUInt(v, s); return;
                case float v: s.WriteByte(0xCB); WriteBE(s, BitConverter.DoubleToInt64Bits(v), 8); return;
                case double v: s.WriteByte(0xCB); WriteBE(s, BitConverter.DoubleToInt64Bits(v), 8); return;
                case string str: EncodeString(str, s); return;
                case byte[] bin: EncodeBin(bin, s); return;
                case MsgPackExt ext: EncodeExt(ext, s); return;
                case IDictionary dict: EncodeMap(dict, s); return;
                case IList list: EncodeArray(list, s); return;
                default: throw new ArgumentException("msgpack cannot encode " + value.GetType().Name);
            }
        }

        private static void EncodeInt(long v, Stream s)
        {
            if (v >= 0) { EncodeUInt((ulong)v, s); return; }
            if (v >= -32) { s.WriteByte((byte)v); return; }
            if (v >= sbyte.MinValue) { s.WriteByte(0xD0); s.WriteByte((byte)(sbyte)v); return; }
            if (v >= short.MinValue) { s.WriteByte(0xD1); WriteBE(s, v, 2); return; }
            if (v >= int.MinValue) { s.WriteByte(0xD2); WriteBE(s, v, 4); return; }
            s.WriteByte(0xD3); WriteBE(s, v, 8);
        }

        private static void EncodeUInt(ulong v, Stream s)
        {
            if (v <= 127) { s.WriteByte((byte)v); return; }
            if (v <= byte.MaxValue) { s.WriteByte(0xCC); s.WriteByte((byte)v); return; }
            if (v <= ushort.MaxValue) { s.WriteByte(0xCD); WriteBE(s, (long)v, 2); return; }
            if (v <= uint.MaxValue) { s.WriteByte(0xCE); WriteBE(s, (long)v, 4); return; }
            s.WriteByte(0xCF); WriteBE(s, unchecked((long)v), 8);
        }

        private static void EncodeString(string str, Stream s)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(str);
            int n = utf8.Length;
            if (n <= 31) s.WriteByte((byte)(0xA0 | n));
            else if (n <= byte.MaxValue) { s.WriteByte(0xD9); s.WriteByte((byte)n); }
            else if (n <= ushort.MaxValue) { s.WriteByte(0xDA); WriteBE(s, n, 2); }
            else { s.WriteByte(0xDB); WriteBE(s, n, 4); }
            s.Write(utf8, 0, n);
        }

        private static void EncodeBin(byte[] bin, Stream s)
        {
            int n = bin.Length;
            if (n <= byte.MaxValue) { s.WriteByte(0xC4); s.WriteByte((byte)n); }
            else if (n <= ushort.MaxValue) { s.WriteByte(0xC5); WriteBE(s, n, 2); }
            else { s.WriteByte(0xC6); WriteBE(s, n, 4); }
            s.Write(bin, 0, n);
        }

        private static void EncodeExt(MsgPackExt ext, Stream s)
        {
            int n = ext.Data.Length;
            switch (n)
            {
                case 1: s.WriteByte(0xD4); break;
                case 2: s.WriteByte(0xD5); break;
                case 4: s.WriteByte(0xD6); break;
                case 8: s.WriteByte(0xD7); break;
                case 16: s.WriteByte(0xD8); break;
                default:
                    if (n <= byte.MaxValue) { s.WriteByte(0xC7); s.WriteByte((byte)n); }
                    else if (n <= ushort.MaxValue) { s.WriteByte(0xC8); WriteBE(s, n, 2); }
                    else { s.WriteByte(0xC9); WriteBE(s, n, 4); }
                    break;
            }
            s.WriteByte((byte)ext.Type);
            s.Write(ext.Data, 0, n);
        }

        private static void EncodeArray(IList list, Stream s)
        {
            int n = list.Count;
            if (n <= 15) s.WriteByte((byte)(0x90 | n));
            else if (n <= ushort.MaxValue) { s.WriteByte(0xDC); WriteBE(s, n, 2); }
            else { s.WriteByte(0xDD); WriteBE(s, n, 4); }
            foreach (object item in list) Encode(item, s);
        }

        private static void EncodeMap(IDictionary dict, Stream s)
        {
            int n = dict.Count;
            if (n <= 15) s.WriteByte((byte)(0x80 | n));
            else if (n <= ushort.MaxValue) { s.WriteByte(0xDE); WriteBE(s, n, 2); }
            else { s.WriteByte(0xDF); WriteBE(s, n, 4); }
            foreach (DictionaryEntry e in dict) { Encode(e.Key, s); Encode(e.Value, s); }
        }

        private static void WriteBE(Stream s, long v, int bytes)
        {
            for (int i = bytes - 1; i >= 0; i--) s.WriteByte((byte)(v >> (8 * i)));
        }

        // ---------- decode ----------

        internal static object Decode(byte[] buf, ref int offset)
        {
            int pos = offset;
            object value = Read(buf, ref pos);   // throws MsgPackIncompleteException without touching offset
            offset = pos;
            return value;
        }

        private static object Read(byte[] buf, ref int pos)
        {
            byte tag = Byte(buf, ref pos);
            if (tag <= 0x7F) return (long)tag;
            if (tag >= 0xE0) return (long)(sbyte)tag;
            if ((tag & 0xF0) == 0x80) return ReadMap(buf, ref pos, tag & 0x0F);
            if ((tag & 0xF0) == 0x90) return ReadArray(buf, ref pos, tag & 0x0F);
            if ((tag & 0xE0) == 0xA0) return ReadString(buf, ref pos, tag & 0x1F);

            switch (tag)
            {
                case 0xC0: return null;
                case 0xC2: return false;
                case 0xC3: return true;
                case 0xC4: return ReadBytes(buf, ref pos, (int)UInt(buf, ref pos, 1));
                case 0xC5: return ReadBytes(buf, ref pos, (int)UInt(buf, ref pos, 2));
                case 0xC6: return ReadBytes(buf, ref pos, (int)UInt(buf, ref pos, 4));
                case 0xC7: return ReadExt(buf, ref pos, (int)UInt(buf, ref pos, 1));
                case 0xC8: return ReadExt(buf, ref pos, (int)UInt(buf, ref pos, 2));
                case 0xC9: return ReadExt(buf, ref pos, (int)UInt(buf, ref pos, 4));
                case 0xCA: return (double)BitConverter.ToSingle(BigEndianBytes(buf, ref pos, 4), 0);
                case 0xCB: return BitConverter.Int64BitsToDouble((long)UInt(buf, ref pos, 8));
                case 0xCC: return (long)UInt(buf, ref pos, 1);
                case 0xCD: return (long)UInt(buf, ref pos, 2);
                case 0xCE: return (long)UInt(buf, ref pos, 4);
                case 0xCF: { ulong u = UInt(buf, ref pos, 8); return u <= long.MaxValue ? (object)(long)u : u; }
                case 0xD0: return (long)(sbyte)Byte(buf, ref pos);
                case 0xD1: return (long)(short)UInt(buf, ref pos, 2);
                case 0xD2: return (long)(int)UInt(buf, ref pos, 4);
                case 0xD3: return unchecked((long)UInt(buf, ref pos, 8));
                case 0xD4: return ReadExt(buf, ref pos, 1);
                case 0xD5: return ReadExt(buf, ref pos, 2);
                case 0xD6: return ReadExt(buf, ref pos, 4);
                case 0xD7: return ReadExt(buf, ref pos, 8);
                case 0xD8: return ReadExt(buf, ref pos, 16);
                case 0xD9: return ReadString(buf, ref pos, (int)UInt(buf, ref pos, 1));
                case 0xDA: return ReadString(buf, ref pos, (int)UInt(buf, ref pos, 2));
                case 0xDB: return ReadString(buf, ref pos, (int)UInt(buf, ref pos, 4));
                case 0xDC: return ReadArray(buf, ref pos, (int)UInt(buf, ref pos, 2));
                case 0xDD: return ReadArray(buf, ref pos, (int)UInt(buf, ref pos, 4));
                case 0xDE: return ReadMap(buf, ref pos, (int)UInt(buf, ref pos, 2));
                case 0xDF: return ReadMap(buf, ref pos, (int)UInt(buf, ref pos, 4));
                default: throw new InvalidDataException("unknown msgpack tag 0x" + tag.ToString("X2"));
            }
        }

        private static byte Byte(byte[] buf, ref int pos)
        {
            if (pos >= buf.Length) throw new MsgPackIncompleteException();
            return buf[pos++];
        }

        private static ulong UInt(byte[] buf, ref int pos, int bytes)
        {
            if (pos + bytes > buf.Length) throw new MsgPackIncompleteException();
            ulong v = 0;
            for (int i = 0; i < bytes; i++) v = (v << 8) | buf[pos++];
            return v;
        }

        private static byte[] BigEndianBytes(byte[] buf, ref int pos, int n)
        {
            byte[] slice = ReadBytes(buf, ref pos, n);
            if (BitConverter.IsLittleEndian) Array.Reverse(slice);
            return slice;
        }

        private static byte[] ReadBytes(byte[] buf, ref int pos, int n)
        {
            if (pos + n > buf.Length) throw new MsgPackIncompleteException();
            var slice = new byte[n];
            Array.Copy(buf, pos, slice, 0, n);
            pos += n;
            return slice;
        }

        private static string ReadString(byte[] buf, ref int pos, int n)
        {
            if (pos + n > buf.Length) throw new MsgPackIncompleteException();
            string s = Encoding.UTF8.GetString(buf, pos, n);
            pos += n;
            return s;
        }

        private static MsgPackExt ReadExt(byte[] buf, ref int pos, int n)
        {
            sbyte type = (sbyte)Byte(buf, ref pos);
            return new MsgPackExt(type, ReadBytes(buf, ref pos, n));
        }

        private static object[] ReadArray(byte[] buf, ref int pos, int n)
        {
            var items = new object[n];
            for (int i = 0; i < n; i++) items[i] = Read(buf, ref pos);
            return items;
        }

        private static Dictionary<object, object> ReadMap(byte[] buf, ref int pos, int n)
        {
            var map = new Dictionary<object, object>(n);
            for (int i = 0; i < n; i++) { object k = Read(buf, ref pos); map[k] = Read(buf, ref pos); }
            return map;
        }
    }
}
