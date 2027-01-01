using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Every tier on the playbook's Tiers sheet, plus "Needs human", is actually reached by at least one test
    // account. A tier no account can reach is a rule nobody has proven.
    public class TestEveryTierReachable : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the playbook and the test accounts
            var book = AccountRisk.LoadPlaybook("samples/account_risk/playbook.xlsx");
            var accounts = AccountRisk.LoadAccounts("samples/account_risk/test_accounts.xlsx");
            testing.VerifyExpression(book.Flags.Count == 0, "Playbook should have no problems, got: " + string.Join(" | ", book.Flags));

            // WHEN every account is scored
            var results = accounts.Select(a => AccountRisk.Score(book, a)).ToList();

            // THEN each tier, and the route to a person, is reached at least once
            foreach (var tier in book.Tiers.Select(t => t.Name).Append(AccountRisk.NeedsHumanTier))
            {
                var reached = results.Where(r => r.Tier == tier).Select(r => r.AccountId).ToList();
                Log(tier + ": " + (reached.Count == 0 ? "none" : string.Join(", ", reached)));
                testing.VerifyExpression(reached.Count > 0, "Tier '" + tier + "' should be reached by at least one test account");
            }

            // AND the playbook's own reachability check would flag a tier set above anything the rules can add up to
            testing.VerifyExpression(book.Tiers.Max(t => t.FromPoints) <= book.Rules.Where(r => r.Points > 0).Sum(r => r.Points),
                "The top tier should be within the most points the rules can give");
        }
    }
}
