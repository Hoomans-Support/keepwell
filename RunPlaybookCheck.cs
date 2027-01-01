using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Before a playbook change goes live: scores the hand-written test accounts with it and stops if any account
    // lands in a different tier than the commercial team expects. Writes the full check as JSON.
    // Try it with playbookPath = samples/account_risk/playbook_planted_error.xlsx to see a typo caught.
    public class RunPlaybookCheck : CodedWorkflow
    {
        [Workflow]
        public string Execute(
            string playbookPath = "samples/account_risk/playbook.xlsx",
            string testAccountsPath = "samples/account_risk/test_accounts.xlsx",
            string outputDir = "output/account_risk")
        {
            playbookPath = string.IsNullOrEmpty(playbookPath) ? "samples/account_risk/playbook.xlsx" : playbookPath;
            testAccountsPath = string.IsNullOrEmpty(testAccountsPath) ? "samples/account_risk/test_accounts.xlsx" : testAccountsPath;
            outputDir = string.IsNullOrEmpty(outputDir) ? "output/account_risk" : outputDir;

            var check = AccountRisk.Check(playbookPath, testAccountsPath);
            PipelineSteps.Write(outputDir + "/playbook_check.json", check);

            // The playbook as a flowchart, drawn from the same file, only when the playbook is usable.
            var book = AccountRisk.LoadPlaybook(playbookPath);
            if (book.Flags.Count == 0)
            {
                var chart = PipelineSteps.Resolve(outputDir + "/playbook_flow.html");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(chart));
                // Walk a test account through it: A12 (75 points, a clear retention case), or the first scored one.
                var example = check.Results.FirstOrDefault(r => r.AccountId == "A12")
                    ?? check.Results.FirstOrDefault(r => r.Status == RiskResult.Scored && r.Hits.Count > 0);
                var exampleAccount = example == null ? null : AccountRisk.LoadAccounts(testAccountsPath).FirstOrDefault(a => a.Id == example.AccountId);
                System.IO.File.WriteAllText(chart, PlaybookChart.Html(book, example, check.Results.Count, exampleAccount));
                Log("Playbook flowchart: " + chart);
            }

            foreach (var flag in check.Flags) Log("Playbook problem: " + flag, LogLevel.Warn);
            foreach (var m in check.Mismatches)
                Log(m.AccountId + " " + m.Name + ": expected " + m.Expected + ", this playbook gives " + m.Got + " (" + m.Detail + ")", LogLevel.Warn);

            if (check.Passed)
                return "PASSED: all " + check.Results.Count + " test accounts land in the tier the commercial team expects. The playbook can go live.";
            if (check.Mismatches.Count > 0)
                return "STOPPED: " + check.Mismatches.Count + " test account(s) would get the wrong outcome: "
                    + string.Join("; ", check.Mismatches.Select(m => m.AccountId + " " + m.Name + " (expected " + m.Expected + ", got " + m.Got + ")"));
            return "STOPPED: the playbook has " + check.Flags.Count + " problem(s): " + string.Join(" ", check.Flags);
        }
    }
}
