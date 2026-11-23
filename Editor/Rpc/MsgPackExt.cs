namespace PatrionDigital.Mortise.Editor
{
    /// <summary>A msgpack ext value. Neovim uses types 0/1/2 for Buffer/Window/Tabpage handles.</summary>
    internal readonly struct MsgPackExt
    {
        internal readonly sbyte Type;
        internal readonly byte[] Data;
        internal MsgPackExt(sbyte type, byte[] data) { Type = type; Data = data; }
    }

    internal sealed class MsgPackIncompleteException : System.Exception
    {
        internal MsgPackIncompleteException() : base("msgpack value is incomplete") { }
    }
}
