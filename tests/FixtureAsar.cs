using System;
using System.Globalization;
using System.IO;
using System.Text;

internal static class FixtureAsar
{
    internal static byte[] Original()
    {
        return Pack("{\"files\":{\"package.json\":{\"size\":18,\"offset\":\"0\"}}}", "{\"name\":\"discord\"}");
    }

    internal static byte[] Shim(string path)
    {
        string js = "require(\"" + path.Replace("\\", "\\\\") + "\")";
        const string manifest = "{\n\t\"name\": \"discord\",\n\t\"main\": \"index.js\"\n}";
        string size = Encoding.UTF8.GetByteCount(js).ToString(CultureInfo.InvariantCulture);
        return Pack("{\"files\":{\"index.js\":{\"size\":" + size + ",\"offset\":\"0\"},\"package.json\":{\"size\":" +
            manifest.Length + ",\"offset\":\"" + size + "\"}}}", js + manifest);
    }

    private static byte[] Pack(string index, string body)
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            int padded = (index.Length + 3) & ~3;
            writer.Write(4);
            writer.Write(padded + 8);
            writer.Write(padded + 4);
            writer.Write(index.Length);
            writer.Write(Encoding.UTF8.GetBytes(index.PadRight(padded, '0') + body));
            return stream.ToArray();
        }
    }
}
