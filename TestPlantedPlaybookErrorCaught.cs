using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The demo headline. A copy of the playbook with one typo: R1's "90 days" typed as "9". The file is still
    // perfectly valid (9 is a number), so no format check can see it. Only the test accounts catch it, and the
    // check names exactly the accounts that would have got the wrong outcome.
    public class TestPlantedPlaybookErrorCaught : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the playbook with the planted typo
            // WHEN the playbook check runs against the test accounts
            var check = AccountRisk.Check("samples/account_risk/playbook_planted_error.xlsx", "samples/account_risk/test_accounts.xlsx");
            foreach (var m in check.Mismatches)
                Log(m.AccountId + " " + m.Name + ": expected " + m.Expected + ", got " + m.Got + " (" + m.Detail + ")");

            // THEN the playbook looks fine on its own...
            testing.VerifyExpression(check.Flags.Count == 0, "The typo should pass every format check, got flags: " + string.Join(" | ", check.Flags));

            // ...but the check stops it, naming exactly the three accounts the typo would hurt:
            // A01 and A12 (retention cases that would drop to a check-in call, so no review call with the director)
            // and A04 (contract ending, would have been skipped)
            testing.VerifyExpression(!check.Passed, "The check should stop the planted-error playbook");
            var named = check.Mismatches.Select(m => m.AccountId).OrderBy(id => id).ToList();
            testing.VerifyExpression(named.SequenceEqual(new[] { "A01", "A04", "A12" }),
                "The check should name A01, A04, A12, got: " + string.Join(", ", named));

            var a01 = check.Mismatches.Single(m => m.AccountId == "A01");
            testing.VerifyExpression(a01.Expected == "Retention case" && a01.Got == "Check-in call",
                "A01 should be reported as expected Retention case, got Check-in call; was: " + a01.Expected + " / " + a01.Got);
            var a04 = check.Mismatches.Single(m => m.AccountId == "A04");
            testing.VerifyExpression(a04.Expected == "Check-in call" && a04.Got == "No action",
                "A04 should be reported as expected Check-in call, got No action; was: " + a04.Expected + " / " + a04.Got);
        }
    }
}
