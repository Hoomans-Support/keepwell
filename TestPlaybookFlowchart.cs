using System.IO;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The flowchart is drawn from the playbook file, so it shows exactly what the robot applies, and a change in
    // Excel shows up in the picture without anyone redrawing it. One test account is walked through it.
    public class TestPlaybookFlowchart : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the real playbook and test account A12 (85 days left, procurement only, competitor in play, confidence 2)
            var book = AccountRisk.LoadPlaybook("samples/account_risk/playbook.xlsx");
            var check = AccountRisk.Check("samples/account_risk/playbook.xlsx", "samples/account_risk/test_accounts.xlsx");
            var a12 = check.Results.Single(r => r.AccountId == "A12");
            var a12Account = AccountRisk.LoadAccounts("samples/account_risk/test_accounts.xlsx").Single(a => a.Id == "A12");

            // WHEN the robot draws it
            var html = PlaybookChart.Html(book, a12, check.Results.Count, a12Account);
            var path = PipelineSteps.Resolve("output/_test/playbook_flow.html");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, html);
            Log("Flowchart written to " + path);

            // THEN every rule (discussion points included), tier, signal source and authority limit is on it
            foreach (var r in book.Rules)
                testing.VerifyExpression(html.Contains("id=\"rule-" + r.Id + "\""), "The chart should show rule " + r.Id);
            foreach (var t in book.Tiers)
                testing.VerifyExpression(html.Contains("<b>" + t.Name + "</b>"), "The chart should show tier " + t.Name);
            foreach (var s in book.Signals.Select(s => s.Source).Distinct())
                testing.VerifyExpression(html.Contains("<h3>" + s + "</h3>"), "The chart should group signals from " + s);
            testing.VerifyExpression(html.Contains("Account manager: up to 10%") && html.Contains("Senior account manager: up to 20%"), "Both authority limits");
            testing.VerifyExpression(html.Contains("Contract ends within 30 days (or has lapsed)"), "R2 should say it fires on lapsed contracts too");

            // AND the test gate is its own lane, once per playbook change, before the per-account steps
            var order = new[] { "lane-change", "step-gate", "lane-account", "step-trigger", "example", "step-signals", "step-missing", "step-rules", "step-tiers", "step-prepare", "step-outcome" }
                .Select(s => html.IndexOf("id=\"" + s + "\"")).ToArray();
            testing.VerifyExpression(order.All(i => i >= 0) && order.SequenceEqual(order.OrderBy(i => i)), "Lanes and steps should appear in order");
            testing.VerifyExpression(html.Contains("scores 12 hand-written test accounts") && html.Contains("once per change, not for every account"), "The gate should say it runs once per change");

            // AND the trigger says what a complaint does and whose answers are reused
            testing.VerifyExpression(html.Contains("the account manager's answers from the last review") && html.Contains("answers only the complaint questions")
                && html.Contains("Otherwise the complaint is recorded and nobody is asked"), "The trigger should explain the complaint path");

            // AND the example shows the account's values, lights up its rules and lands at 75
            testing.VerifyExpression(html.Contains("25 + 15 + 20 + 15 = 75 points") && html.Contains("<b>Retention case</b>.</div>"), "A12 should add up to 75 → Retention case");
            foreach (var id in new[] { "R1", "R5", "R6", "R8" })
                testing.VerifyExpression(html.Contains("id=\"rule-" + id + "\" class=\"hit\""), id + " should be highlighted for A12");
            testing.VerifyExpression(!html.Contains("id=\"rule-R2\" class=\"hit\""), "R2 did not fire for A12");
            testing.VerifyExpression(html.Contains("<span class=\"val\">85</span>") && html.Contains("<span class=\"val\">procurement only</span>"), "A12's values should appear in step 1");

            // AND people's part is visible: how answers are collected, who fixes missing data, who signs off what
            testing.VerifyExpression(html.Contains("answered in the review questionnaire"), "Account manager signals should say they come from the questionnaire");
            testing.VerifyExpression(html.Contains("Sales operations finds the account in the CRM") && html.Contains("checked again on the next run"), "The person box should say who and what next");
            testing.VerifyExpression(html.Contains("A retention case is signed off by the business unit director; a check-in call is recorded by the account manager"),
                "Only a retention case needs the director's sign-off");

            // AND tiers read as ranges, and stacking rules are explained
            testing.VerifyExpression(html.Contains("60 or more points") && html.Contains("30 to 59 points") && html.Contains("under 30 points"), "Tiers should read as point ranges");
            testing.VerifyExpression(html.Contains("R1 and R2 can fire together on the same signal (+35"), "R1 + R2 stacking should be explained");
            testing.VerifyExpression(html.Contains("Retention case or Check-in call: the robot prepares the call") && html.Contains("id=\"end-quiet\""), "Step 5 should branch");

            // AND a threshold changed in the playbook shows up in the picture (R1's 90 days typed as 9)
            var planted = PlaybookChart.Html(AccountRisk.LoadPlaybook("samples/account_risk/playbook_planted_error.xlsx"));
            testing.VerifyExpression(html.Contains("contract_days_left at most 90</code>") && planted.Contains("contract_days_left at most 9</code>"),
                "The chart should follow the file: 90 in the real playbook, 9 in the planted one");
        }
    }
}
