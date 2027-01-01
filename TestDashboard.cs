using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The read-only dashboard shows every account, the playbook check, the billing at stake and the register's open
    // actions, and keeps the full points audit (which the account manager's brief leaves out).
    public class TestDashboard : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the demo quarter scored from the systems' data file, and a register with one outcome and one call pending
            var accounts = DemoBriefs.Build("samples/account_risk/review_queue_demo.json", "samples/account_risk/responses");
            var r41 = accounts.Single(a => a.Result.AccountId == "ENT-2041").Result;
            var r45 = accounts.Single(a => a.Result.AccountId == "ENT-2045");
            var done = ReviewRegister.Open(r41, null, "Complaint SD-58733", "2026-11-20");
            var problems = ReviewRegister.RecordOutcome(done, "Renegotiate", "Dewi Lestari", "2026-12-15", new[] { done.Checklist.First().Rule }, "Business unit director", "Client wants a written plan.");
            testing.VerifyExpression(problems.Count == 0, "The test outcome should be complete: " + string.Join(" ", problems));
            var waiting = ReviewRegister.Open(r45.Result, r45.Change, "Quarterly review 2026-Q4", "2026-11-20");
            var html = RiskDashboard.Html(new RiskDashboard.Inputs
            {
                Quarter = "2026-Q4", Accounts = accounts, WrittenAt = "test",
                Check = AccountRisk.Check(DemoBriefs.Playbook, "samples/account_risk/test_accounts.xlsx"),
                Register = new Dictionary<string, ReviewRecord> { [done.ReviewId] = done, [waiting.ReviewId] = waiting }
            });
            var file = PipelineSteps.Resolve("output/_test/dashboard.html");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, html);

            // THEN every account is on it, with the check, the money and the register
            foreach (var a in accounts) testing.VerifyExpression(html.Contains(a.Result.AccountId), a.Result.AccountId + " should be on the dashboard");
            testing.VerifyExpression(html.Contains("12 of 12 test accounts classified as expected") && html.Contains("Control test") && html.Contains("A01"), "The audit should show the live playbook passing and the control test's misclassified test accounts");
            // (16 Nov: the overview no longer shows billing totals, owner's call; each account's billing is in its row)
            testing.VerifyExpression(html.Contains("IDR 2.74 B") && html.Contains("IDR 1.16 B"), "Each account that needs a call should show its annual billing");
            testing.VerifyExpression(html.Contains("Renegotiate") && html.Contains("due 15 Dec"), "The recorded outcome should show the agreed action, owner and due date");
            testing.VerifyExpression(html.Contains("Call booked"), "The account waiting for its call should show as call booked");
            // AND the record: the main reason in words (no rules table, owner 15 Nov), and the account missing from the CRM with its reason
            testing.VerifyExpression(html.Contains("<h3>Why</h3>") && !html.Contains("Rules that fired"), "The record should give the reasons in words and no rules table");
            // AND one drawer per account (record and company profile merged, 16 Nov), except an account with nothing on record
            foreach (var a in accounts.Where(a => a.Result.AccountId != "ENT-2048")) testing.VerifyExpression(html.Contains("id='d-" + a.Result.AccountId + "'"), a.Result.AccountId + " should have a drawer");
            testing.VerifyExpression(!html.Contains("id='d-ENT-2048'"), "ENT-2048 has nothing on record, so it should open no drawer");
            testing.VerifyExpression(html.Contains("Nadia Puspita") && html.Contains("Demo data"), "ENT-2050's director should be shown and marked as demo data");
            testing.VerifyExpression(html.Contains("Purchase to update") && html.Contains("Locked in this demo"), "The update button should be visibly locked");
            testing.VerifyExpression(html.Contains("Not in Arunika Accounts"), "ENT-2048's reason should be shown");
            testing.VerifyExpression(html.Contains("Client wants a written plan."), "The director's note should be shown with the outcome");
            Log("Dashboard written to " + file);
        }
    }
}
