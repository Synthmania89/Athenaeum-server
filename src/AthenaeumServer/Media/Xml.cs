using System.Xml;
using System.Xml.Linq;

namespace AthenaeumServer.Media;

/// <summary>
/// The XML that is inside books. A few say that they are written in XML 1.1, which .NET and the browsers refuse without reading further, and have nothing of
/// it but the number.
/// </summary>
public static class Xml
{
    public static XDocument Load(Stream source)
    {
        using var ms = new MemoryStream();
        source.CopyTo(ms);
        return Parse(ms.ToArray());
    }
    public static XDocument Load(string path) => Parse(File.ReadAllBytes(path));

    private static XDocument Parse(byte[] bytes)
    {
        bytes = Usual(bytes);
        try { return XDocument.Load(new MemoryStream(bytes)); }
        // Characters that have no place in XML, or a type of document that leads nowhere: what can be read is read.
        catch (XmlException)
        {
            using var r = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, CheckCharacters = false });
            return XDocument.Load(r);
        }
    }

    /// <summary>The same text, that says it is XML 1.0.</summary>
    public static byte[] Usual(byte[] b)
    {
        var head = System.Text.Encoding.Latin1.GetString(b, 0, Math.Min(b.Length, 120));
        var from = head.IndexOf("<?xml", StringComparison.Ordinal); var end = from < 0 ? -1 : head.IndexOf("?>", from, StringComparison.Ordinal);
        var at = end < 0 ? -1 : head.IndexOf("1.1", from, end - from, StringComparison.Ordinal);
        if (at < 0) return b;
        var copy = (byte[])b.Clone();
        copy[at + 2] = (byte)'0';
        return copy;
    }
}
