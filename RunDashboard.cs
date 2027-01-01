using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Writes the read-only dashboard, output/account_risk/dashboard.html (build item 11), from what the run left
    // behind: the playbook check, the scores (on what the robot read from the screens, else the systems' data file),
    // and the register. Run it at the end of a review run; openWhenDone shows it in the browser.
    public class RunDashboard : CodedWorkflow
    {
        [Workflow]
        public string Execute(string queuePath = "samples/account_risk/review_queue_demo.json", string responsesDir = "samples/account_risk/responses",
            string outputPath = "output/account_risk/dashboard.html", bool openWhenDone = false)
        {
            ReviewJobs.UseHome(n => system.GetAsset(n, ReviewJobs.Folder));
            return DashboardRun.Write(s => Log(s), queuePath, responsesDir, outputPath, openWhenDone);
        }
    }

    // The dashboard step as plain C#, so the review jobs call it directly (since 15 Nov the CLI build stopped generating
    // the workflows.RunDashboard wrapper, as it did for ScheduleReviewCall; a direct call needs no generated code).
    // Callers set the project folder first (ReviewJobs.UseHome), as every workflow here already does.
    public static class DashboardRun
    {
        public static string Write(Action<string> Log, string queuePath = "samples/account_risk/review_queue_demo.json", string responsesDir = "samples/account_risk/responses",
            string outputPath = "output/account_risk/dashboard.html", bool openWhenDone = false)
        {
            queuePath = string.IsNullOrEmpty(queuePath) ? "samples/account_risk/review_queue_demo.json" : queuePath;
            responsesDir = string.IsNullOrEmpty(responsesDir) ? "samples/account_risk/responses" : responsesDir;
            outputPath = string.IsNullOrEmpty(outputPath) ? "output/account_risk/dashboard.html" : outputPath;

            var read = File.Exists(PipelineSteps.Resolve(SystemsReading.Path));
            var inputs = new RiskDashboard.Inputs
            {
                Accounts = DemoBriefs.Build(queuePath, responsesDir, systemsPath: read ? SystemsReading.Path : DemoBriefs.SystemsData),
                Check = AccountRisk.Check(DemoBriefs.Playbook, "samples/account_risk/test_accounts.xlsx"),
                Register = RegisterFile.Load(),
                WrittenAt = DateTime.Now.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture)
            };
            using (var q = JsonDocument.Parse(File.ReadAllText(PipelineSteps.Resolve(queuePath)))) inputs.Quarter = q.RootElement.GetProperty("quarter").GetString();
            if (read)
            {
                using var s = JsonDocument.Parse(File.ReadAllText(PipelineSteps.Resolve(SystemsReading.Path)));
                string P(string k) { foreach (var p in s.RootElement.EnumerateObject()) if (p.Name.Equals(k, StringComparison.OrdinalIgnoreCase)) return p.Value.ToString(); return null; }
                inputs.ReadAt = P("readAt");
                inputs.ReadMethod = P("method");
                if (double.TryParse(P("seconds"), NumberStyles.Float, CultureInfo.InvariantCulture, out var secs)) inputs.ReadSeconds = secs;
                // Counts for the dashboard's data-sources table (how much the robot read on each screen).
                int? Len(string k) { foreach (var p in s.RootElement.EnumerateObject()) if (p.Name.Equals(k, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Array) return p.Value.GetArrayLength(); return null; }
                inputs.SystemsAsOf = P("asOf");
                inputs.CrmFound = Len("crm"); inputs.NotInCrm = Len("notInCrm"); inputs.Unread = Len("unread"); inputs.Tickets = Len("tickets");
            }

            // Annual-report notes for listed customers (written by RunAnnualReports / the quarterly run): quote, page, next step.
            inputs.AnnualReports = AnnualReports.LoadNotes().Values.Where(n => n.Status == "read" && n.Findings.Count > 0)
                // At most 4 per account on screen, one per signal first (the notes file keeps them all).
                .ToDictionary(n => n.AccountId, n => AnnualReports.DropRepeats(n.Findings).GroupBy(f => f.Signal).Select(g => g.First())
                    .Concat(AnnualReports.DropRepeats(n.Findings)).Distinct().Take(4).OrderBy(f => f.Page).Select(f => new RiskDashboard.AnnualReportNote
                {
                    Text = "“" + AnnualReports.Clean(f.Sentence) + "” " + f.NextStep,
                    Source = "p. " + f.Page + " · " + f.Signal
                }).ToList());

            var full = PipelineSteps.Resolve(outputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, RiskDashboard.Html(inputs));
            var line = "Dashboard: " + full + " (" + inputs.Accounts.Count + " accounts, " + inputs.Register.Count + " register record(s), playbook check " + (inputs.Check.Passed ? "PASSED" : "STOPPED") + ").";
            Log(line);
            if (openWhenDone) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(full) { UseShellExecute = true });
            return line;
        }
    }
}
