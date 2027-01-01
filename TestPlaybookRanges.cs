using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // A number signal can carry a range in "Allowed values" (e.g. renewal confidence 1-5). A value outside it is a
    // misread or a typo, so the account goes to a person instead of being scored; a malformed range, or a rule that
    // could never fire inside its range, is flagged in the playbook like any other mistake.
    public class TestPlaybookRanges : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the real playbook with ranges written three different ways
            var tables = Xlsx.ReadTables("samples/account_risk/playbook.xlsx");
            SetAllowed(tables, "am_renewal_confidence", "1-5");
            SetAllowed(tables, "client_survey_score", "0 to 10");
            SetAllowed(tables, "am_complaint_experience", "1..5");
            var book = AccountRisk.FromTables(tables, "playbook with ranges");
            testing.VerifyExpression(book.Flags.Count == 0, "Ranges should read cleanly: " + string.Join(" ", book.Flags));
            var conf = book.Signals.Single(s => s.Name == "am_renewal_confidence");
            testing.VerifyExpression(conf.Min == 1 && conf.Max == 5, "1-5 should read as 1 to 5, got " + conf.Min + " to " + conf.Max);

            // WHEN an account manager's confidence is typed as 22
            var a = new Account { Id = "A99", Name = "PT Typo", Manager = "Dewi Lestari", Role = "Account manager" };
            foreach (var kv in new[] { ("contract_days_left", "200"), ("complaints_3m", "0"), ("open_complaints", "0"), ("am_relationship", "manager_level"),
                                       ("am_competitor_active", "no"), ("am_usage_trend", "flat"), ("am_renewal_confidence", "22") })
                a.Signals[kv.Item1] = kv.Item2;
            var r = AccountRisk.Score(book, a);
            Log(r.Tier + ": " + string.Join(" ", r.Problems));
            // THEN it goes to a person, naming the value and the range, instead of scoring as "confident"
            testing.VerifyExpression(r.Status == RiskResult.NeedsHuman && r.Problems.Any(p => p.Contains("am_renewal_confidence is 22, outside its range 1 to 5")),
                "22 should send the account to a person; got " + r.Status + ": " + string.Join(" ", r.Problems));
            // AND the edge of the range is fine
            a.Signals["am_renewal_confidence"] = "5";
            testing.VerifyExpression(AccountRisk.Score(book, a).Status == RiskResult.Scored, "5 is inside 1-5 and should be scored");

            // AND a range that can't be read, and a rule that can never fire inside its range, are both flagged
            var bad = Xlsx.ReadTables("samples/account_risk/playbook.xlsx");
            SetAllowed(bad, "client_survey_score", "zero to ten");
            SetAllowed(bad, "am_renewal_confidence", "3-5");   // R8 fires at "at most 2": impossible inside 3-5
            var flagged = AccountRisk.FromTables(bad, "bad ranges");
            foreach (var f in flagged.Flags) Log("Flag: " + f);
            testing.VerifyExpression(flagged.Flags.Any(f => f.Contains("client_survey_score") && f.Contains("'zero to ten'")), "An unreadable range should be flagged");
            testing.VerifyExpression(flagged.Flags.Any(f => f.Contains("R8") && f.Contains("could never fire")), "R8 outside its range should be flagged");
            testing.VerifyExpression(flagged.Flags.Count == 2, "Exactly those two flags, got " + flagged.Flags.Count);
        }

        static void SetAllowed(System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<System.Collections.Generic.Dictionary<string, string>>> tables, string signal, string range) =>
            tables["Signals"].Single(row => row["Signal"] == signal)["Allowed values"] = range;
    }
}
