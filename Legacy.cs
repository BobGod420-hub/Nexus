using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

// Only import explicit scalar values, never executable actions or external relationships.
static class Legacy
{
    public static Profile Read(Stream input)
    {
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, true);
        if (zip.Entries.Count > 128 || zip.Entries.Sum(e => e.Length) > 8_000_000) throw new InvalidDataException("Archive too large");
        var rates = new HashSet<int>();
        var dpi = new HashSet<int>();
        foreach (var entry in zip.Entries.Where(e => e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2000000 });
            foreach (var node in XDocument.Load(reader).Descendants().Where(n => !n.HasElements))
            {
                if (!int.TryParse(node.Value, out var value)) continue;
                switch (node.Name.LocalName.ToLowerInvariant())
                {
                    case "pollingrate" when value is 125 or 500 or 1000: rates.Add(value); break;
                    case "dpi" when value is >= 100 and <= 18000: dpi.Add(value); break;
                }
            }
        }
        if (rates.Count != 1 && dpi.Count != 1) throw new InvalidDataException("No unambiguous supported DPI or PollingRate fields.");
        return new Profile { Polling = rates.Count == 1 ? (Rate)rates.Single() : Rate.Unchanged, Stages = dpi.Count == 1 ? dpi.Single().ToString() : "" };
    }
}
