using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The review workbook the business opens: this quarter on top with every fired rule highlighted in its own column,
    // discussion points marked, "last quarter -> now", the next step; last quarter copied exactly as recorded; a summary
    // with the billing at stake. Next quarter the robot reads this same file as its history.
    public class TestReviewWorkbook : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the 2026-Q4 review of all 12 accounts
            var inputs = DemoBriefs.Build("samples/account_risk/review_queue_demo.json", "samples/account_risk/responses");
            var path = PipelineSteps.Resolve("output/_test/review_workbook.xlsx");

            // WHEN the workbook is written
            XlsxWriter.Save(path, ReviewWorkbook.Build(inputs, "2026-Q4", DemoBriefs.History));
            var tables = Xlsx.ReadTables(path);

            // THEN it opens on the new quarter, then last quarter, the summary and the rules
            var names = SheetNames(path);
            testing.VerifyExpression(string.Join(",", names) == "2026-Q4,2026-Q3,Summary,Rules", "Sheets: " + string.Join(",", names));

            // AND the new quarter has one row per account, with the history columns the robot compares against next time
            var q4 = tables["2026-Q4"];
            var a41 = q4.Single(r => r["Account"] == "ENT-2041");
            testing.VerifyExpression(q4.Count == 12, "12 accounts expected, got " + q4.Count);
            testing.VerifyExpression(a41["Tier"] == "Retention case" && a41["Points"] == "75" && a41["Rules fired"] == "R1, R3, R4, R6" && a41["Trigger"] == "Complaint SD-58733",
                "ENT-2041 row: " + a41["Tier"] + " / " + a41["Points"] + " / " + a41["Rules fired"] + " / " + a41["Trigger"]);
            testing.VerifyExpression(a41["Last quarter → now"] == "Up: No action (15) → Retention case (75)", "Movement: " + a41["Last quarter → now"]);
            testing.VerifyExpression(a41["R1"] == "25" && a41["R6"] == "20" && a41["R10"] == "talk" && a41["R2"] == "", "Rule columns: R1 " + a41["R1"] + ", R6 " + a41["R6"] + ", R10 " + a41["R10"] + ", R2 '" + a41["R2"] + "'");
            testing.VerifyExpression(a41["Next step"].StartsWith("Brief to Dewi Lestari. Review call with the business unit director"), "Next step: " + a41["Next step"]);
            var a42 = q4.Single(r => r["Account"] == "ENT-2042");
            testing.VerifyExpression(a42["Next step"].StartsWith("Recorded, no call.") && a42["Last quarter → now"] == "Same tier: No action (0) → No action (0)", "ENT-2042: " + a42["Next step"] + " | " + a42["Last quarter → now"]);
            var a48 = q4.Single(r => r["Account"] == "ENT-2048");
            testing.VerifyExpression(a48["Tier"] == AccountRisk.NeedsHumanTier && a48["Next step"] == "A person checks it: " + DemoBriefs.NotInCrm + " " + DemoBriefs.NoResponse && a48["Points"] == "",
                "ENT-2048 should be for a person, no points: " + a48["Next step"]);

            // AND fired rules are highlighted, discussion points marked differently, and tiers coloured
            var styles = CellStyles(path, 1);
            var row41 = q4.IndexOf(a41) + 2;
            var headers = q4[0].Keys.ToList();
            string Cell(string header) => XlsxWriter.Col(headers.IndexOf(header)) + row41;
            testing.VerifyExpression(Style(styles, Cell("R1")) == XlsxWriter.Fired && Style(styles, Cell("R10")) == XlsxWriter.Discuss && Style(styles, Cell("R2")) == -1,
                "R1 should be highlighted, R10 marked as a discussion point, R2 left plain");
            testing.VerifyExpression(Style(styles, Cell("Tier")) == XlsxWriter.TierTop, "A retention case should be red");
            testing.VerifyExpression(Style(styles, XlsxWriter.Col(headers.IndexOf("Tier")) + (q4.IndexOf(a48) + 2)) == XlsxWriter.TierHuman, "ENT-2048 should be grey");

            // AND last quarter is copied exactly as recorded
            var before = Xlsx.ReadTables(PipelineSteps.Resolve(DemoBriefs.History))["2026-Q3"];
            var copied = tables["2026-Q3"];
            testing.VerifyExpression(before.Count == copied.Count && before.Zip(copied).All(p => p.First.Keys.All(k => p.First[k] == p.Second[k])), "2026-Q3 must be identical to the history file");

            // AND next quarter the robot reads this workbook as its history
            var history = ReviewHistory.Load(path);
            var prev = ReviewHistory.Previous(history, "2027-Q1");
            testing.VerifyExpression(prev != null && prev["ENT-2041"].Tier == "Retention case" && prev["ENT-2041"].Points == 75 && string.Join(",", prev["ENT-2041"].Rules) == "R1,R3,R4,R6",
                "2027-Q1 should compare against this 2026-Q4 sheet");

            // AND the summary counts the tiers and the billing at stake (worked out by hand from Arunika Accounts:
            // retention 186 + 97 + 228 = 511 m/month, check-in 268 + 121 + 355 + 133 = 877 m/month; × 12)
            var t = ReviewWorkbook.Count(inputs);
            Log(string.Join(", ", t.Accounts.Select(kv => kv.Key + " " + kv.Value)) + "; flagged annual billing IDR " + t.FlaggedAnnualBillingIdr.ToString("N0"));
            testing.VerifyExpression(t.Accounts["Retention case"] == 3 && t.Accounts["Check-in call"] == 4 && t.Accounts["No action"] == 4 && t.Accounts[AccountRisk.NeedsHumanTier] == 1, "Tier counts 3/4/4/1");
            testing.VerifyExpression(t.AnnualBillingIdr["Retention case"] == 6_132_000_000L && t.FlaggedAnnualBillingIdr == 16_656_000_000L,
                "Retention IDR 6.132 B and flagged IDR 16.656 B a year; got " + t.AnnualBillingIdr["Retention case"] + " / " + t.FlaggedAnnualBillingIdr);
            testing.VerifyExpression(SheetXml(path, 3).Contains("16656000000"), "The summary sheet should show the flagged billing");
        }

        static List<string> SheetNames(string path)
        {
            using var zip = ZipFile.OpenRead(path);
            using var r = new StreamReader(zip.GetEntry("xl/workbook.xml").Open());
            return Regex.Matches(r.ReadToEnd(), "<sheet name=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        }

        static string SheetXml(string path, int n)
        {
            using var zip = ZipFile.OpenRead(path);
            using var r = new StreamReader(zip.GetEntry("xl/worksheets/sheet" + n + ".xml").Open());
            return r.ReadToEnd();
        }

        static Dictionary<string, int> CellStyles(string path, int sheet) =>
            Regex.Matches(SheetXml(path, sheet), "<c r=\"([A-Z]+\\d+)\"(?: s=\"(\\d+)\")?").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0);

        static int Style(Dictionary<string, int> styles, string cell) => styles.TryGetValue(cell, out var s) ? s : -1;
    }
}
