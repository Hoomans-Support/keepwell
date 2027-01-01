using System.Globalization;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The business promise: every account is in the output, and an account whose contract ends within 90 days
    // (or has lapsed) is never left at "No action", however few points it scores. Also shows the test has teeth:
    // the planted-error playbook breaks the promise on A04.
    public class TestContractEndingNeverSkipped : CodedWorkflow
    {
        const int EndingWithinDays = 90;

        [TestCase]
        public void Execute()
        {
            // GIVEN the playbook and the test accounts
            var book = AccountRisk.LoadPlaybook("samples/account_risk/playbook.xlsx");
            var accounts = AccountRisk.LoadAccounts("samples/account_risk/test_accounts.xlsx");

            // WHEN every account is scored
            var results = accounts.Select(a => AccountRisk.Score(book, a)).ToList();

            // THEN no account is dropped
            testing.VerifyExpression(results.Count == accounts.Count, "Every account should have a result: " + results.Count + " of " + accounts.Count);

            // AND every account with a contract ending soon gets at least a check-in
            var ending = accounts.Where(a => a.Signals.TryGetValue("contract_days_left", out var d)
                && double.Parse(d, CultureInfo.InvariantCulture) <= EndingWithinDays).ToList();
            testing.VerifyExpression(ending.Count >= 4, "The test accounts should include contracts ending soon, found " + ending.Count);
            foreach (var a in ending)
            {
                var r = results.Single(x => x.AccountId == a.Id);
                Log(a.Id + " ends in " + a.Signals["contract_days_left"] + " days: " + r.Tier + " (" + AccountRisk.Explain(r) + ")");
                testing.VerifyExpression(r.Status == RiskResult.Scored && r.Tier != "No action",
                    a.Id + " " + a.Name + " (contract ends in " + a.Signals["contract_days_left"] + " days) must not be left at No action; it is: " + r.Tier);
            }

            // AND the promise holds even where the points alone would not reach a check-in (A04: 25 points)
            var a04 = results.Single(r => r.AccountId == "A04");
            testing.VerifyExpression(a04.Points < 30 && a04.FloorApplied != null && a04.Tier == "Check-in call",
                "A04 should be lifted to a check-in by the contract rule, got " + a04.Tier + " with " + a04.Points + " points");

            // AND the promise would catch the planted typo (R1's 90 typed as 9): A04 falls to No action there
            var planted = AccountRisk.LoadPlaybook("samples/account_risk/playbook_planted_error.xlsx");
            var a04Planted = AccountRisk.Score(planted, accounts.Single(a => a.Id == "A04"));
            testing.VerifyExpression(a04Planted.Tier == "No action",
                "With the planted typo, A04 should fall to No action (proving this test would catch it), got " + a04Planted.Tier);
        }
    }
}
