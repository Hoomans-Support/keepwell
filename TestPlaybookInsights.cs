using System;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The account manager reads advice, not points. Each rule's "What it means" (written by the commercial team in
    // the playbook) must come out in the account's own numbers, and a placeholder the robot cannot fill must be
    // caught in the playbook, never shown to an account manager with a hole in it.
    public class TestPlaybookInsights : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the real playbook, which now has a "What it means" column
            var book = AccountRisk.LoadPlaybook("samples/account_risk/playbook.xlsx");
            testing.VerifyExpression(book.Flags.Count == 0, "The playbook should have no problems: " + string.Join(" ", book.Flags));
            testing.VerifyExpression(book.Rules.All(r => !string.IsNullOrEmpty(r.Insight)), "Every rule should have a 'What it means'");

            // WHEN ENT-2041 is scored (51 days left, 3 complaints in 3 months, 1 open; from expected_signals.json since 15 Nov)
            var pelita = Account("ENT-2041", "51", "3", "1");
            pelita.Signals["am_competitor_active"] = "yes";
            var r = AccountRisk.Score(book, pelita);
            foreach (var h in r.Hits) Log(h.Rule + " [" + h.Source + "]: " + h.Insight);

            // THEN each fired rule reads in the account's own numbers, with where the fact came from
            Expect(r, "R1", "the contract ends in 51 days", "Arunika Accounts");
            Expect(r, "R3", "3 complaints in the past 3 months", "Arunika Tickets");
            Expect(r, "R4", "1 complaint(s) still open", "Arunika Tickets");
            Expect(r, "R6", "A competitor is in play", "Account manager");
            testing.VerifyExpression(r.Hits.All(h => !h.Insight.Contains("{") && !h.Insight.Contains("not recorded")),
                "No insight should keep a placeholder");

            // AND a lapsed contract reads as the past, not as a negative number (ENT-2044, lapsed 19 days ago)
            var lapsed = AccountRisk.Score(book, Account("ENT-2044", "-19", "2", "2"));
            Expect(lapsed, "R1", "the contract ended 19 days ago");
            Expect(lapsed, "R11", "The contract ended 19 days ago and the client is on month-to-month terms");

            // AND a placeholder naming no signal, an unknown format, a day format on a choice, and an unclosed brace are each flagged
            Bad(book, "Only {procurment} knows us.", "{procurment}", "not a signal");
            Bad(book, "Ends {complaints_3m:weeks}.", ":weeks", "only formats are :when and :ends");
            Bad(book, "Ends {am_usage_trend:when}.", ":when", "only formats are :when and :ends");
            Bad(book, "Ends {contract_days_left.", "does not close");
            testing.VerifyExpression(AccountRisk.InsightProblems(book, new RuleDef { Id = "X", Insight = "" }).Count == 0,
                "An empty 'What it means' is allowed (the robot uses Why)");
        }

        static Account Account(string id, string daysLeft, string complaints, string open)
        {
            var a = new Account { Id = id, Name = id, Manager = "Dewi Lestari", Role = "Account manager" };
            a.Signals["contract_days_left"] = daysLeft;
            a.Signals["complaints_3m"] = complaints;
            a.Signals["open_complaints"] = open;
            a.Signals["am_relationship"] = "manager_level";
            a.Signals["am_competitor_active"] = "no";
            a.Signals["am_usage_trend"] = "flat";
            a.Signals["am_renewal_confidence"] = "4";
            return a;
        }

        void Expect(RiskResult r, string rule, string text, string source = null)
        {
            var hit = r.Hits.FirstOrDefault(h => h.Rule == rule);
            testing.VerifyExpression(hit != null && hit.Insight.Contains(text) && (source == null || hit.Source == source),
                rule + " should read '" + text + "'" + (source == null ? "" : " from " + source) + "; got: "
                + (hit == null ? "(did not fire)" : hit.Insight + " [" + hit.Source + "]"));
        }

        void Bad(Playbook book, string insight, params string[] fragments)
        {
            var problems = AccountRisk.InsightProblems(book, new RuleDef { Id = "R99", Insight = insight });
            testing.VerifyExpression(problems.Any(p => p.Contains("R99") && fragments.All(f => p.Contains(f))),
                "'" + insight + "' should be flagged mentioning " + string.Join(" + ", fragments) + "; got: " + string.Join(" | ", problems));
        }
    }
}
