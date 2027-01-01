using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace researchcopilot
{
    // Reads the cell text of an .xlsx file without Excel (the file is a zip of XML, like the Word QRE),
    // so the playbook can be checked in tests and on a machine without Office.
    // Each sheet comes back as a table: one dictionary per row, keyed by the first row's headers.
    public static class Xlsx
    {
        static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";

        public static Dictionary<string, List<Dictionary<string, string>>> ReadTables(string path)
        {
            // Shared read: the commercial team often has the playbook open in Excel while the robot runs, and Excel
            // locks the file. This reads the last saved version, which is what counts.
            using var stream = new System.IO.FileStream(PipelineSteps.Resolve(path), System.IO.FileMode.Open, System.IO.FileAccess.Read,
                System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var shared = ReadShared(zip);
            var rels = Load(zip, "xl/_rels/workbook.xml.rels").Root.Elements(Rel + "Relationship")
                .ToDictionary(e => (string)e.Attribute("Id"), e => (string)e.Attribute("Target"));

            var tables = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
            foreach (var sheet in Load(zip, "xl/workbook.xml").Root.Element(S + "sheets").Elements(S + "sheet"))
            {
                var target = rels[(string)sheet.Attribute(R + "id")];
                var entry = target.StartsWith("/") ? target.TrimStart('/') : "xl/" + target;
                tables[((string)sheet.Attribute("name")).Trim()] = ToTable(ReadGrid(Load(zip, entry), shared));
            }
            return tables;
        }

        static XDocument Load(ZipArchive zip, string name)
        {
            var entry = zip.GetEntry(name) ?? throw new InvalidOperationException("Not a valid .xlsx file: missing " + name);
            using var stream = entry.Open();
            return XDocument.Load(stream);
        }

        static List<string> ReadShared(ZipArchive zip)
        {
            if (zip.GetEntry("xl/sharedStrings.xml") == null) return new List<string>();
            // Plain strings are <si><t>; formatted ones are runs <si><r><t>. Phonetic hints (<rPh>) are skipped.
            return Load(zip, "xl/sharedStrings.xml").Root.Elements(S + "si")
                .Select(si => string.Concat(si.Elements(S + "t").Concat(si.Elements(S + "r").Elements(S + "t")).Select(t => t.Value)))
                .ToList();
        }

        static List<SortedDictionary<int, string>> ReadGrid(XDocument sheet, List<string> shared)
        {
            var rows = new List<SortedDictionary<int, string>>();
            foreach (var row in sheet.Root.Element(S + "sheetData").Elements(S + "row"))
            {
                var cells = new SortedDictionary<int, string>();
                var next = 0;
                foreach (var c in row.Elements(S + "c"))
                {
                    var col = c.Attribute("r") != null ? ColumnIndex((string)c.Attribute("r")) : next;
                    next = col + 1;
                    cells[col] = CellText(c, shared);
                }
                rows.Add(cells);
            }
            return rows;
        }

        static string CellText(XElement c, List<string> shared)
        {
            var type = (string)c.Attribute("t");
            var v = c.Element(S + "v")?.Value;
            switch (type)
            {
                case "s": return v == null ? "" : shared[int.Parse(v, CultureInfo.InvariantCulture)];
                case "inlineStr": return string.Concat(c.Descendants(S + "t").Select(t => t.Value));
                case "b": return v == "1" ? "TRUE" : "FALSE";
                case "str":
                case "e": return v ?? "";
            }
            if (v == null) return "";
            // Excel stores 0.1 as 0.10000000000000001; print the shortest form that reads back the same.
            return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
                ? d.ToString(CultureInfo.InvariantCulture) : v;
        }

        static int ColumnIndex(string cellRef)
        {
            var n = 0;
            foreach (var ch in cellRef)
            {
                if (!char.IsLetter(ch)) break;
                n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
            }
            return n - 1;
        }

        static List<Dictionary<string, string>> ToTable(List<SortedDictionary<int, string>> grid)
        {
            var table = new List<Dictionary<string, string>>();
            var headerRow = grid.FindIndex(r => r.Values.Any(v => !string.IsNullOrWhiteSpace(v)));
            if (headerRow < 0) return table;
            var headers = grid[headerRow].Where(kv => !string.IsNullOrWhiteSpace(kv.Value))
                .ToDictionary(kv => kv.Key, kv => kv.Value.Trim());

            foreach (var row in grid.Skip(headerRow + 1))
            {
                if (row.Values.All(string.IsNullOrWhiteSpace)) continue;
                var record = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var h in headers)
                    record[h.Value] = row.TryGetValue(h.Key, out var text) ? text.Trim() : "";
                table.Add(record);
            }
            return table;
        }
    }
}
