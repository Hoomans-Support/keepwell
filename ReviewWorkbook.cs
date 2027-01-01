using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace researchcopilot
{
    // ---------- A small .xlsx writer (no Excel needed), the counterpart of Xlsx.cs ----------

    public class XCell
    {
        public string Text { get; set; }
        public double? Number { get; set; }
        public int Style { get; set; }
        public static XCell T(string text, int style = 0) => new XCell { Text = text ?? "", Style = style };
        public static XCell N(double n, int style = XlsxWriter.Center) => new XCell { Number = n, Style = style };
        public static XCell Empty(int style = 0) => new XCell { Text = "", Style = style };
    }

    public class XSheet
    {
        public string Name { get; set; }
        public List<List<XCell>> Rows { get; set; } = new List<List<XCell>>();
        public List<double> Widths { get; set; } = new List<double>();
        // Rows and columns kept in view while scrolling (header row, account columns).
        public int FreezeRows { get; set; }
        public int FreezeColumns { get; set; }
    }

    public static class XlsxWriter
    {
        // Cell styles (indexes into styles.xml's cellXfs).
        public const int Normal = 0, Header = 1, Fired = 2, Discuss = 3, TierTop = 4, TierMid = 5, TierHuman = 6, Wrap = 7, Center = 8, Title = 9, Muted = 10, Money = 11;

        public static void Save(string path, List<XSheet> sheets)
        {
            var full = PipelineSteps.Resolve(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            if (File.Exists(full)) File.Delete(full);
            using var zip = ZipFile.Open(full, ZipArchiveMode.Create);
            void Put(string name, string xml)
            {
                using var w = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                w.Write(xml);
            }

            var ct = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>"
                + "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (var i = 1; i <= sheets.Count; i++)
                ct.Append("<Override PartName=\"/xl/worksheets/sheet").Append(i).Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            Put("[Content_Types].xml", ct.Append("</Types>").ToString());

            Put("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");

            var wb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" "
                + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><bookViews><workbookView activeTab=\"0\"/></bookViews><sheets>");
            var rels = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (var i = 1; i <= sheets.Count; i++)
            {
                wb.Append("<sheet name=\"").Append(X(sheets[i - 1].Name)).Append("\" sheetId=\"").Append(i).Append("\" r:id=\"rId").Append(i).Append("\"/>");
                rels.Append("<Relationship Id=\"rId").Append(i).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet").Append(i).Append(".xml\"/>");
            }
            rels.Append("<Relationship Id=\"rId").Append(sheets.Count + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            Put("xl/workbook.xml", wb.Append("</sheets></workbook>").ToString());
            Put("xl/_rels/workbook.xml.rels", rels.Append("</Relationships>").ToString());
            Put("xl/styles.xml", Styles);
            for (var i = 1; i <= sheets.Count; i++) Put("xl/worksheets/sheet" + i + ".xml", Sheet(sheets[i - 1], i == 1));
        }

        static string Sheet(XSheet sheet, bool selected)
        {
            var s = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" "
                + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheetViews><sheetView workbookViewId=\"0\"").Append(selected ? " tabSelected=\"1\"" : "").Append(">");
            if (sheet.FreezeRows > 0 || sheet.FreezeColumns > 0)
            {
                var pane = sheet.FreezeRows > 0 && sheet.FreezeColumns > 0 ? "bottomRight" : sheet.FreezeRows > 0 ? "bottomLeft" : "topRight";
                s.Append("<pane").Append(sheet.FreezeColumns > 0 ? " xSplit=\"" + sheet.FreezeColumns + "\"" : "").Append(sheet.FreezeRows > 0 ? " ySplit=\"" + sheet.FreezeRows + "\"" : "")
                 .Append(" topLeftCell=\"").Append(Col(sheet.FreezeColumns)).Append(sheet.FreezeRows + 1).Append("\" activePane=\"").Append(pane).Append("\" state=\"frozen\"/>");
            }
            s.Append("</sheetView></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/>");
            if (sheet.Widths.Count > 0)
            {
                s.Append("<cols>");
                for (var c = 0; c < sheet.Widths.Count; c++)
                    s.Append("<col min=\"").Append(c + 1).Append("\" max=\"").Append(c + 1).Append("\" width=\"").Append(sheet.Widths[c].ToString(CultureInfo.InvariantCulture)).Append("\" customWidth=\"1\"/>");
                s.Append("</cols>");
            }
            s.Append("<sheetData>");
            for (var r = 0; r < sheet.Rows.Count; r++)
            {
                s.Append("<row r=\"").Append(r + 1).Append("\">");
                for (var c = 0; c < sheet.Rows[r].Count; c++)
                {
                    var cell = sheet.Rows[r][c];
                    var at = Col(c) + (r + 1);
                    var style = cell.Style != 0 ? " s=\"" + cell.Style + "\"" : "";
                    if (cell.Number != null)
                        s.Append("<c r=\"").Append(at).Append("\"").Append(style).Append("><v>").Append(cell.Number.Value.ToString("R", CultureInfo.InvariantCulture)).Append("</v></c>");
                    else if (!string.IsNullOrEmpty(cell.Text))
                        s.Append("<c r=\"").Append(at).Append("\"").Append(style).Append(" t=\"inlineStr\"><is><t xml:space=\"preserve\">").Append(X(cell.Text)).Append("</t></is></c>");
                    else if (cell.Style != 0)
                        s.Append("<c r=\"").Append(at).Append("\"").Append(style).Append("/>");
                }
                s.Append("</row>");
            }
            return s.Append("</sheetData></worksheet>").ToString();
        }

        public static string Col(int index)
        {
            var name = "";
            for (var n = index + 1; n > 0; n = (n - 1) / 26) name = (char)('A' + (n - 1) % 26) + name;
            return name;
        }

        static string X(string s) => SecurityElement.Escape(s ?? "");

        // Fonts: 0 normal, 1 bold, 2 bold 14, 3 italic grey. Fills: 0/1 required, 2 header blue, 3 red, 4 amber, 5 light yellow, 6 grey.
        const string Styles = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">"
            + "<fonts count=\"4\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font>"
            + "<font><b/><sz val=\"14\"/><color rgb=\"FF2F4B8F\"/><name val=\"Calibri\"/></font><font><i/><sz val=\"10\"/><color rgb=\"FF595959\"/><name val=\"Calibri\"/></font></fonts>"
            + "<fills count=\"7\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>"
            + "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFD9E1F2\"/><bgColor indexed=\"64\"/></patternFill></fill>"
            + "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFF8CBCB\"/><bgColor indexed=\"64\"/></patternFill></fill>"
            + "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFFE2A8\"/><bgColor indexed=\"64\"/></patternFill></fill>"
            + "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFFF5D1\"/><bgColor indexed=\"64\"/></patternFill></fill>"
            + "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFE4E4E4\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>"
            + "<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border>"
            + "<border><left/><right/><top/><bottom style=\"thin\"><color rgb=\"FF8EA0C8\"/></bottom><diagonal/></border></borders>"
            + "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>"
            + "<cellXfs count=\"12\">"
            + "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment vertical=\"top\"/></xf>"                                          // 0 normal
            + "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"top\" wrapText=\"1\"/></xf>" // 1 header
            + "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"4\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"top\"/></xf>"     // 2 fired rule
            + "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"5\" borderId=\"0\" xfId=\"0\" applyFill=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"top\"/></xf>"                    // 3 discussion point
            + "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"3\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\"><alignment vertical=\"top\"/></xf>"                           // 4 top tier
            + "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"4\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\"><alignment vertical=\"top\"/></xf>"                           // 5 middle tier
            + "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"6\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\"><alignment vertical=\"top\"/></xf>"                           // 6 needs a person
            + "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment vertical=\"top\" wrapText=\"1\"/></xf>"                                           // 7 wrap
            + "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"top\"/></xf>"                                    // 8 center
            + "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>"                                                                                                 // 9 title
            + "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment vertical=\"top\" wrapText=\"1\"/></xf>"                            // 10 muted
            + "<xf numFmtId=\"3\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" applyAlignment=\"1\"><alignment vertical=\"top\"/></xf>"                                   // 11 money #,##0
            + "</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>";
    }

    // ---------- The review workbook ----------

    // The business's view of a review: one sheet per quarter (newest first), one row per account, each fired rule's points
    // in its own column and highlighted, discussion points marked, and "last quarter -> now". Past quarters are copied as
    // they were recorded, never recomputed. The new quarter's sheet keeps the history columns (Account, Name, Reviewed on,
    // Tier, Points, Rules fired), so next quarter the robot compares against this file.
    public static class ReviewWorkbook
    {
        public class Totals
        {
            public Dictionary<string, int> Accounts { get; set; } = new Dictionary<string, int>();
            public Dictionary<string, long> AnnualBillingIdr { get; set; } = new Dictionary<string, long>();
            public long FlaggedAnnualBillingIdr { get; set; }
        }

        public static Totals Count(List<BriefInput> inputs)
        {
            var t = new Totals();
            var quiet = inputs.FirstOrDefault()?.Book?.Tiers.LastOrDefault()?.Name;
            foreach (var i in inputs)
            {
                var tier = i.Result.Tier;
                t.Accounts[tier] = t.Accounts.TryGetValue(tier, out var n) ? n + 1 : 1;
                var annual = (i.Crm?.MonthlyBillingIdr ?? 0) * 12;
                t.AnnualBillingIdr[tier] = (t.AnnualBillingIdr.TryGetValue(tier, out var b) ? b : 0) + annual;
                if (i.Result.Status == RiskResult.Scored && tier != quiet) t.FlaggedAnnualBillingIdr += annual;
            }
            return t;
        }

        public static List<XSheet> Build(List<BriefInput> inputs, string quarter, string historyPath)
        {
            var book = inputs.First().Book;
            var sheets = new List<XSheet> { QuarterSheet(inputs, quarter, book) };

            // Past quarters exactly as recorded, newest first.
            var tables = Xlsx.ReadTables(historyPath);
            foreach (var past in tables.Keys.Where(k => k.Length == 7 && k.Substring(4, 2) == "-Q" && string.CompareOrdinal(k, quarter) < 0).OrderByDescending(k => k, StringComparer.Ordinal))
            {
                var rows = tables[past];
                var headers = rows.Count > 0 ? rows[0].Keys.ToList() : new List<string> { "Account", "Name", "Reviewed on", "Tier", "Points", "Rules fired" };
                var sheet = new XSheet { Name = past, FreezeRows = 1, Widths = headers.Select(h => h == "Name" ? 30.0 : h == "Tier" ? 16 : 13).ToList() };
                sheet.Rows.Add(headers.Select(h => XCell.T(h, XlsxWriter.Header)).ToList());
                foreach (var row in rows)
                    sheet.Rows.Add(headers.Select(h =>
                    {
                        var v = row.TryGetValue(h, out var x) ? x : "";
                        if (h == "Tier") return XCell.T(v, TierStyle(book, v));
                        return h == "Points" && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? XCell.N(d) : XCell.T(v);
                    }).ToList());
                sheets.Add(sheet);
            }

            sheets.Add(SummarySheet(inputs, quarter));
            sheets.Add(RulesSheet(book));
            return sheets;
        }

        static XSheet QuarterSheet(List<BriefInput> inputs, string quarter, Playbook book)
        {
            var rules = book.Rules.Select(r => r.Id).ToList();
            var headers = new List<string> { "Account", "Name", "Account manager", "Reviewed on", "Trigger", "Tier", "Points", "Rules fired", "Last quarter → now" }
                .Concat(rules).Concat(new[] { "Monthly billing (IDR)", "Next step" }).ToList();
            var sheet = new XSheet { Name = quarter, FreezeRows = 1, FreezeColumns = 2 };
            sheet.Widths.AddRange(new double[] { 11, 28, 17, 12, 24, 16, 8, 24, 46 });
            sheet.Widths.AddRange(rules.Select(_ => 6.0));
            sheet.Widths.AddRange(new double[] { 16, 60 });
            sheet.Rows.Add(headers.Select(h => XCell.T(h, XlsxWriter.Header)).ToList());

            foreach (var i in inputs)
            {
                var r = i.Result;
                var scored = r.Status == RiskResult.Scored;
                var row = new List<XCell>
                {
                    XCell.T(r.AccountId), XCell.T(r.Name), XCell.T(r.Manager), XCell.T(i.PreparedOn), XCell.T(i.Trigger),
                    XCell.T(r.Tier, TierStyle(book, r.Tier)),
                    scored ? XCell.N(r.Points) : XCell.Empty(),
                    // Scored rules only: discussion points never count as movement next quarter.
                    XCell.T(string.Join(", ", r.Hits.Where(h => !h.IsDiscussion).Select(h => h.Rule))),
                    XCell.T(Movement(i))
                };
                foreach (var id in rules)
                {
                    var hit = r.Hits.FirstOrDefault(h => h.Rule == id);
                    row.Add(hit == null ? XCell.Empty() : hit.IsDiscussion ? XCell.T("talk", XlsxWriter.Discuss) : XCell.N(hit.Points, XlsxWriter.Fired));
                }
                row.Add(i.Crm != null ? XCell.N(i.Crm.MonthlyBillingIdr, XlsxWriter.Money) : XCell.Empty());
                row.Add(XCell.T(NextStep(i, book), XlsxWriter.Wrap));
                sheet.Rows.Add(row);
            }
            return sheet;
        }

        // "Up: No action (15) → Retention case (75)"
        public static string Movement(BriefInput i)
        {
            var r = i.Result;
            var now = r.Status == RiskResult.Scored ? r.Tier + " (" + r.Points + ")" : "a person checks it";
            var c = i.Change;
            if (c == null || c.Direction == ReviewChange.First || c.BeforeTier == null) return r.Status == RiskResult.Scored ? "First review: " + now : "Needs a person";
            var word = c.Direction == ReviewChange.Up ? "Up" : c.Direction == ReviewChange.Down ? "Down" : "Same tier";
            return word + ": " + c.BeforeTier + " (" + c.BeforePoints + ") → " + now;
        }

        public static string NextStep(BriefInput i, Playbook book)
        {
            var r = i.Result;
            if (r.Status != RiskResult.Scored) return "A person checks it: " + string.Join(" ", r.Problems);
            if (r.Tier == book.Tiers.Last().Name) return "Recorded, no call. " + r.Action + ".";
            return "Brief to " + r.Manager + ". " + r.Action + ".";
        }

        static int TierStyle(Playbook book, string tier)
        {
            if (tier == AccountRisk.NeedsHumanTier) return XlsxWriter.TierHuman;
            if (book.Tiers.Count > 0 && tier == book.Tiers[0].Name) return XlsxWriter.TierTop;
            if (book.Tiers.Count > 1 && tier != book.Tiers.Last().Name) return XlsxWriter.TierMid;
            return XlsxWriter.Normal;
        }

        static XSheet SummarySheet(List<BriefInput> inputs, string quarter)
        {
            var book = inputs.First().Book;
            var t = Count(inputs);
            var sheet = new XSheet { Name = "Summary", Widths = { 26, 12, 24, 70 } };
            sheet.Rows.Add(new List<XCell> { XCell.T("Account Risk Review " + quarter, XlsxWriter.Title) });
            sheet.Rows.Add(new List<XCell> { XCell.T("Prepared by the review robot on " + inputs.First().PreparedOn + ". Rules, points and tiers are the commercial team's playbook; the robot only applies them.", XlsxWriter.Muted) });
            sheet.Rows.Add(new List<XCell>());
            sheet.Rows.Add(new List<XCell> { XCell.T("Tier", XlsxWriter.Header), XCell.T("Accounts", XlsxWriter.Header), XCell.T("Annual billing (IDR)", XlsxWriter.Header), XCell.T("What happens", XlsxWriter.Header) });
            foreach (var tier in book.Tiers.Select(x => x.Name).Append(AccountRisk.NeedsHumanTier))
            {
                if (!t.Accounts.ContainsKey(tier) && tier == AccountRisk.NeedsHumanTier) continue;
                var action = tier == AccountRisk.NeedsHumanTier ? "A person checks the data (sales operations or the account manager); checked again next run." : book.Tiers.First(x => x.Name == tier).Action;
                sheet.Rows.Add(new List<XCell> { XCell.T(tier, TierStyle(book, tier)), XCell.N(t.Accounts.TryGetValue(tier, out var n) ? n : 0),
                    XCell.N(t.AnnualBillingIdr.TryGetValue(tier, out var b) ? b : 0, XlsxWriter.Money), XCell.T(action, XlsxWriter.Wrap) });
            }
            sheet.Rows.Add(new List<XCell>());
            sheet.Rows.Add(new List<XCell> { XCell.T("Annual billing in accounts that need a call", XlsxWriter.Header), XCell.Empty(XlsxWriter.Header),
                XCell.N(t.FlaggedAnnualBillingIdr, XlsxWriter.Money), XCell.T("Monthly billing × 12, from Arunika Accounts.", XlsxWriter.Muted) });
            sheet.Rows.Add(new List<XCell>());
            sheet.Rows.Add(new List<XCell> { XCell.T("How to read the quarter sheet", XlsxWriter.Header) });
            foreach (var line in new[]
            {
                "Each row is one account. R1, R2, … are the playbook's rules (see the Rules sheet).",
                "A number in a rule column: the rule fired and gave those points (highlighted). \"talk\": a 0-point discussion point for the call.",
                "Last quarter → now compares with the previous quarter's sheet, which is kept exactly as it was recorded.",
                "Tier colours: red = " + book.Tiers[0].Name.ToLowerInvariant() + ", amber = the middle tier(s), grey = a person checks it."
            }) sheet.Rows.Add(new List<XCell> { XCell.T(line) });
            return sheet;
        }

        static XSheet RulesSheet(Playbook book)
        {
            var sheet = new XSheet { Name = "Rules", FreezeRows = 1, Widths = { 7, 24, 9, 8, 8, 16, 50 } };
            sheet.Rows.Add(new[] { "Rule", "Signal", "Test", "Value", "Points", "At least tier", "Why" }.Select(h => XCell.T(h, XlsxWriter.Header)).ToList());
            var words = new Dictionary<string, string> { ["<="] = "at most", ["<"] = "under", [">="] = "at least", [">"] = "over", ["="] = "is" };
            foreach (var r in book.Rules)
                sheet.Rows.Add(new List<XCell> { XCell.T(r.Id), XCell.T(r.Signal), XCell.T(words.TryGetValue(r.Test, out var w) ? w : r.Test), XCell.T(r.Value),
                    XCell.N(r.Points, r.Points == 0 ? XlsxWriter.Discuss : XlsxWriter.Center), XCell.T(r.AtLeastTier), XCell.T(r.Why, XlsxWriter.Wrap) });
            return sheet;
        }
    }
}
