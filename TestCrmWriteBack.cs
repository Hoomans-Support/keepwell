using System.Linq;
using System.Text.RegularExpressions;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // What the robot types into each account's "Account review" panel in Arunika Accounts: the status, the next step, a
    // call-by date from the tier's own deadline, and the brief that went out. The panel's status buttons must match the
    // playbook's tiers, or the robot would have nothing to click.
    public class TestCrmWriteBack : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the 2026-Q4 review of all 12 accounts
            var inputs = DemoBriefs.Build("samples/account_risk/review_queue_demo.json", "samples/account_risk/responses");

            // WHEN the CRM entries are made
            var e = inputs.Select(i => CrmWriteBack.Entry(i, "2026-Q4")).ToDictionary(x => x.AccountId);
            foreach (var x in e.Values) Log(x.AccountId + ": " + x.Status + " | call by '" + x.CallBy + "' | " + x.Brief + " | " + x.RadioId + " | " + x.NextStep);

            // THEN a retention case is due within a week, a check-in call within 2 weeks (20 Nov + 7 / + 14), each with its brief
            Expect(e["ENT-2041"].Status == "Retention case" && e["ENT-2041"].CallBy == "2026-11-27" && e["ENT-2041"].Brief == "ENT-2041_brief.pdf"
                && e["ENT-2041"].RadioId == "rv-status-retention-case" && e["ENT-2041"].NextStep.StartsWith("Brief to Dewi Lestari."), "ENT-2041 entry");
            Expect(e["ENT-2043"].Status == "Check-in call" && e["ENT-2043"].CallBy == "2026-12-04" && e["ENT-2043"].RadioId == "rv-status-check-in-call", "ENT-2043 entry");
            // ...a quiet account has no call and no brief
            Expect(e["ENT-2042"].Status == "No action" && e["ENT-2042"].CallBy == "" && e["ENT-2042"].Brief == "none" && e["ENT-2042"].RadioId == "rv-status-no-action", "ENT-2042 entry");
            // ...and the account missing from the CRM is marked for a person and not written
            Expect(!e["ENT-2048"].InCrm && e["ENT-2048"].Status == CrmWriteBack.NeedsAPerson && e["ENT-2048"].CallBy == "" && e["ENT-2048"].RadioId == "rv-status-needs-a-person", "ENT-2048 entry");
            Expect(e.Values.Count(x => x.InCrm) == 11, "11 accounts are in the CRM");

            // AND deadlines are read from the tier's action in the playbook
            Expect(CrmWriteBack.CallByDays("Review call with the business unit director within a week; they decide in the call") == 7, "within a week = 7");
            Expect(CrmWriteBack.CallByDays("Account manager calls the client within 2 weeks") == 14, "within 2 weeks = 14");
            Expect(CrmWriteBack.CallByDays("Call within 3 days") == 3, "within 3 days = 3");
            Expect(CrmWriteBack.CallByDays("Review again next quarter") == null, "no deadline = none");

            // AND the CRM page offers exactly the playbook's tiers plus "Needs a person", so every status has a button
            var m = Regex.Match(MockSystemsTemplate.Crm, @"const STATUSES = \[([^\]]*)\]");
            var onPage = Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"").Select(x => x.Groups[1].Value).ToList();
            var expected = inputs.First().Book.Tiers.Select(t => t.Name).Append(CrmWriteBack.NeedsAPerson).ToList();
            Expect(onPage.OrderBy(x => x).SequenceEqual(expected.OrderBy(x => x)), "Page statuses " + string.Join(", ", onPage) + " should be " + string.Join(", ", expected));
            Expect(e.Values.All(x => onPage.Select(CrmWriteBack.Slug).Contains(x.RadioId.Substring("rv-status-".Length))), "Every entry's status button exists on the page");
        }

        void Expect(bool ok, string what) => testing.VerifyExpression(ok, what);
    }
}
