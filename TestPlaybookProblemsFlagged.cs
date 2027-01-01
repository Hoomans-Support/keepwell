using System;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The playbook's own format checks. A copy of the playbook with six deliberate mistakes, one of each kind a
    // person could make while editing it in Excel. Each must be flagged in plain English, and a flagged playbook
    // must never be used to score anyone.
    public class TestPlaybookProblemsFlagged : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN a playbook with six mistakes (see samples/account_risk/playbook_format_errors.xlsx)
            const string path = "samples/account_risk/playbook_format_errors.xlsx";

            // WHEN it is loaded
            var book = AccountRisk.LoadPlaybook(path);
            foreach (var f in book.Flags) Log("Flag: " + f);

            // THEN each mistake is flagged, naming the rule or tier
            Expect(book, "R2", "'Urgent call', which is not on the Tiers sheet");
            Expect(book, "R5", "'procurment_only'", "could never fire");
            Expect(book, "R7", "'am_usage_trnd', which is not on the Signals sheet");
            Expect(book, "R8", "test 'between'");
            Expect(book, "R9", "'ten' points, which is not a whole number");
            Expect(book, "Platinum watch", "No account can ever reach it");
            testing.VerifyExpression(book.Flags.Count == 6, "Expected exactly 6 flags, got " + book.Flags.Count);

            // AND the flagged playbook is never used to score
            var refused = false;
            try { AccountRisk.Score(book, AccountRisk.LoadAccounts("samples/account_risk/test_accounts.xlsx").First()); }
            catch (InvalidOperationException) { refused = true; }
            testing.VerifyExpression(refused, "Scoring with a flagged playbook should be refused");

            // AND the playbook check stops it without scoring any account
            var check = AccountRisk.Check(path, "samples/account_risk/test_accounts.xlsx");
            testing.VerifyExpression(!check.Passed && check.Results.Count == 0,
                "The check should stop before scoring: passed=" + check.Passed + ", scored " + check.Results.Count);
        }

        void Expect(Playbook book, params string[] fragments)
        {
            var found = book.Flags.Any(f => fragments.All(p => f.Contains(p)));
            testing.VerifyExpression(found, "A flag should mention: " + string.Join(" + ", fragments));
        }
    }
}
