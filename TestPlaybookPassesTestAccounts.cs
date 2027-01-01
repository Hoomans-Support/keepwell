using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The real playbook, scored against the commercial team's hand-written test accounts: no problems in the
    // playbook, and every account lands in exactly the tier written down for it.
    public class TestPlaybookPassesTestAccounts : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the playbook and 12 hand-written test accounts with expected tiers
            // WHEN the playbook check runs
            var check = AccountRisk.Check("samples/account_risk/playbook.xlsx", "samples/account_risk/test_accounts.xlsx");
            foreach (var r in check.Results) Log(r.AccountId + " " + r.Tier + ": " + AccountRisk.Explain(r));

            // THEN the playbook has no problems and every account matches
            testing.VerifyExpression(check.Flags.Count == 0, "Playbook should have no problems, got: " + string.Join(" | ", check.Flags));
            testing.VerifyExpression(check.Results.Count == 12, "All 12 test accounts should be scored, got " + check.Results.Count);
            testing.VerifyExpression(check.Mismatches.Count == 0, "Every test account should match, mismatches: "
                + string.Join(" | ", check.Mismatches.Select(m => m.AccountId + " expected " + m.Expected + " got " + m.Got + " (" + m.Detail + ")")));
            testing.VerifyExpression(check.Passed, "The check should pass");
        }
    }
}
