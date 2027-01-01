using System.Collections.Generic;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // A new complaint queues a review only when it changes the outcome under the playbook. Otherwise it is recorded
    // and the account manager is left alone until the quarter. If Arunika Tickets can't be read, a person checks it.
    public class TestComplaintTriggersReview : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var book = AccountRisk.LoadPlaybook("samples/account_risk/playbook.xlsx");

            // GIVEN an account last reviewed with 72 days left, 2 complaints, 1 open: R1 + R4 = 40, Check-in call
            var a = Account("72", "2", "1");
            // WHEN a 3rd complaint arrives (also open)
            var third = ComplaintTrigger.Check(book, a, Fresh("3", "2"), "SD-60001");
            Log(third.Reason);
            // THEN R3 now fires, so a review is queued, though the tier stays the same
            testing.VerifyExpression(third.NeedsReview && string.Join(",", third.NewRules) == "R3",
                "3rd complaint should queue a review because R3 fires; got review=" + third.NeedsReview + ", new " + string.Join(",", third.NewRules));
            testing.VerifyExpression(third.Reason.Contains("SD-60001") && third.Reason.Contains("Stays Check-in call, 40 → 55 points"), "Reason was: " + third.Reason);

            // GIVEN an account that already had 4 complaints (R3 fired) and 1 open
            var b = Account("72", "4", "1");
            // WHEN a 5th complaint arrives
            var fifth = ComplaintTrigger.Check(book, b, Fresh("5", "2"), "SD-60002");
            Log(fifth.Reason);
            // THEN nothing new fires: it is recorded, and nobody is asked
            testing.VerifyExpression(!fifth.NeedsReview && fifth.Reason.Contains("recorded"), "5th complaint should only be recorded; got: " + fifth.Reason);

            // GIVEN 50 points (R1 + R3 + usage down), a Check-in call, no open complaint
            var c = Account("72", "3", "0", usage: "down");
            // WHEN a complaint arrives and stays open
            var tierUp = ComplaintTrigger.Check(book, c, Fresh("4", "1"), "SD-60003");
            Log(tierUp.Reason);
            // THEN R4 lifts it to a Retention case
            testing.VerifyExpression(tierUp.NeedsReview && tierUp.Reason.Contains("Check-in call → Retention case"), "Reason was: " + tierUp.Reason);

            // AND if Arunika Tickets numbers can't be read, a person checks the account
            var unreadable = ComplaintTrigger.Check(book, a, Fresh("n/a", "2"), "SD-60004");
            testing.VerifyExpression(unreadable.NeedsReview && unreadable.Reason.Contains("A person checks it"), "Reason was: " + unreadable.Reason);
        }

        static Dictionary<string, string> Fresh(string complaints, string open) =>
            new Dictionary<string, string> { ["complaints_3m"] = complaints, ["open_complaints"] = open };

        static Account Account(string days, string complaints, string open, string usage = "flat")
        {
            var a = new Account { Id = "ENT-2051", Name = "PT Sejahtera Agro Lestari", Manager = "Dewi Lestari", Role = "Account manager" };
            a.Signals["contract_days_left"] = days;
            a.Signals["complaints_3m"] = complaints;
            a.Signals["open_complaints"] = open;
            a.Signals["am_relationship"] = "manager_level";
            a.Signals["am_competitor_active"] = "no";
            a.Signals["am_usage_trend"] = usage;
            a.Signals["am_renewal_confidence"] = "4";
            return a;
        }
    }
}
