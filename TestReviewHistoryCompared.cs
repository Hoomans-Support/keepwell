using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Each review is compared with the account's last one, so the business sees movement, not a snapshot:
    // up, down, same, or a first review, with the warning signs that are new since then.
    public class TestReviewHistoryCompared : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the playbook and last quarter's results (samples/account_risk/review_history.xlsx, sheet 2026-Q3)
            var book = AccountRisk.LoadPlaybook("samples/account_risk/playbook.xlsx");
            var history = ReviewHistory.Load("samples/account_risk/review_history.xlsx");
            var q3 = ReviewHistory.Previous(history, "2026-Q4");
            testing.VerifyExpression(q3 != null && q3.Count == 12 && q3.Values.All(r => r.Quarter == "2026-Q3"),
                "The review before 2026-Q4 should be 2026-Q3 with 12 accounts");
            testing.VerifyExpression(ReviewHistory.Previous(history, "2026-Q3") == null, "Nothing comes before the first quarter on file");

            // WHEN ENT-2041 now has its contract ending in 51 days, 4 complaints (1 open) and a competitor in play
            var up = ReviewHistory.Compare(book, Score(book, "ENT-2041", "51", "4", "1", competitor: "yes"), q3["ENT-2041"]);
            Log(up.Summary + " New: " + string.Join("; ", up.NewSigns));
            // THEN it moved up from No action, with the new signs named and the one that went away
            testing.VerifyExpression(up.Direction == ReviewChange.Up, "ENT-2041 should be UP, got " + up.Direction);
            testing.VerifyExpression(up.Summary == "Up from No action (15) in 2026-Q3 to Retention case (75).", "Summary was: " + up.Summary);
            testing.VerifyExpression(string.Join(",", up.NewRules) == "R1,R3,R4,R6" && string.Join(",", up.GoneRules) == "R5",
                "New should be R1,R3,R4,R6 and gone R5; got new " + string.Join(",", up.NewRules) + ", gone " + string.Join(",", up.GoneRules));
            testing.VerifyExpression(up.NewSigns.Contains("A competitor is talking to them"), "The new signs should read in the playbook's words");

            // AND an account in the same tier with more points says so (ENT-2049: one more rule, still a check-in call)
            var same = ReviewHistory.Compare(book, Score(book, "ENT-2049", "222", "5", "3", competitor: "yes"), q3["ENT-2049"]);
            testing.VerifyExpression(same.Direction == ReviewChange.Same && same.Summary == "Same tier as 2026-Q3: Check-in call (50), was 35 points."
                && string.Join(",", same.NewRules) == "R4", "ENT-2049: " + same.Direction + " / " + same.Summary + " / new " + string.Join(",", same.NewRules));

            // AND a calmer account moves down (ENT-2044 was a check-in call)
            var down = ReviewHistory.Compare(book, Score(book, "ENT-2044", "300", "0", "0"), q3["ENT-2044"]);
            testing.VerifyExpression(down.Direction == ReviewChange.Down && down.Summary == "Down from Check-in call (40) in 2026-Q3 to No action (0).",
                "ENT-2044: " + down.Direction + " / " + down.Summary);

            // AND an account with no history is a first review
            var first = ReviewHistory.Compare(book, Score(book, "ENT-9999", "300", "0", "0"), null);
            testing.VerifyExpression(first.Direction == ReviewChange.First, "No history should be a FIRST review");

            // AND a 0-point discussion rule is never counted as a new warning sign
            var now = Score(book, "ENT-2041", "51", "4", "1", competitor: "yes");
            now.Hits.Add(new RuleHit { Rule = "R10", Points = 0, Why = "Complaints hurt the relationship" });
            testing.VerifyExpression(!ReviewHistory.Compare(book, now, q3["ENT-2041"]).NewRules.Contains("R10"),
                "A discussion rule should not appear as movement");
        }

        static RiskResult Score(Playbook book, string id, string days, string complaints, string open, string competitor = "no")
        {
            var a = new Account { Id = id, Name = id, Manager = "Dewi Lestari", Role = "Account manager" };
            a.Signals["contract_days_left"] = days;
            a.Signals["complaints_3m"] = complaints;
            a.Signals["open_complaints"] = open;
            a.Signals["am_relationship"] = "manager_level";
            a.Signals["am_competitor_active"] = competitor;
            a.Signals["am_usage_trend"] = "flat";
            a.Signals["am_renewal_confidence"] = "4";
            return AccountRisk.Score(book, a);
        }
    }
}
