using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace researchcopilot
{
    // Build item 10: what the Orchestrator side of the review shares. One queue item per account to review
    // (SpecificContent: account, trigger, quarter, chases); the quarterly run and the complaint watcher add them, and
    // ProcessAccountReview (started by the queue trigger) works one item per job.
    public static class ReviewJobs
    {
        public const string Queue = "AccountReviews";
        public const string Folder = "Shared";
        // The project folder, for published jobs (they run from the package folder).
        public const string HomeAsset = "AccountRisk_ProjectFolder";
        // Who records the outcome in Action Center: in the demo the user plays the business unit director.
        public const string DirectorUser = "reviewer@example.com";
        public const string ResponsesDir = "samples/account_risk/responses";
        // Reminders before the account goes to the director: the first ask, then one chase.
        public const int MaxChases = 2;

        // A published job starts in the package folder: point relative paths at the project folder named in the asset.
        // A run from the CLI or Studio already sits in the project folder and never asks Orchestrator.
        public static string UseHome(Func<string, object> getAsset)
        {
            if (!FromPackage()) return PipelineSteps.ProjectDir();
            var home = getAsset(HomeAsset)?.ToString();
            if (string.IsNullOrWhiteSpace(home) || !File.Exists(Path.Combine(home, "project.json")))
                throw new InvalidOperationException("The asset " + HomeAsset + " in the " + Folder + " folder must name the account-risk-review project folder on this machine (it has project.json). It says: " + (home ?? "nothing"));
            PipelineSteps.Home = home;
            return home;
        }

        static bool FromPackage() =>
            new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory }.Any(d => d.IndexOf(@"\.nuget\packages\", StringComparison.OrdinalIgnoreCase) >= 0);

        public static Dictionary<string, object> Item(string account, string trigger, string quarter, int chases = 0) => new Dictionary<string, object>
        {
            ["account"] = account, ["trigger"] = trigger, ["quarter"] = quarter, ["chases"] = chases.ToString(CultureInfo.InvariantCulture)
        };

        public static string Reference(string account, string quarter, string trigger) => account + " " + quarter + " " + trigger;

        // A one-account review queue file in the shape DemoBriefs.Build reads, so a job scores exactly like the quarterly run.
        public static string OneAccountQueue(string account, string trigger, string quarter)
        {
            var path = "output/account_risk/jobs/" + account + "_queue.json";
            PipelineSteps.Write(path, new { about = "One queue item, as the Orchestrator job received it.", quarter, items = new[] { new { account, trigger } } });
            return path;
        }
    }

    // The account manager's questionnaire page for one account, with the robot's values built in (H1-H5), attached to
    // the "please answer" and reminder emails. Returns the page's path, or null and the reasons no page could be made.
    public static class QuestionnaireLink
    {
        public static (string Path, List<string> Problems) Write(string accountId, string systemsPath, string outDir = "output/account_risk/links")
        {
            var spec = QreParser.Parse(PipelineSteps.Resolve(DemoBriefs.Questionnaire));
            var crm = MockSystemsData.Crm(systemsPath, accountId);
            if (crm == null) return (null, new List<string> { DemoBriefs.NotInCrm });
            var signals = MockSystemsData.Signals(crm, MockSystemsData.Tickets(systemsPath, accountId), MockSystemsData.AsOf(systemsPath));
            var row = Xlsx.ReadTables(DemoBriefs.ClientList)["Clients"].FirstOrDefault(r => r.TryGetValue("Account", out var a) && a.Equals(accountId, StringComparison.OrdinalIgnoreCase))
                ?? new Dictionary<string, string>();
            string Col(string part) => row.FirstOrDefault(kv => kv.Key.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0).Value ?? "";

            var prefill = new Dictionary<string, double>();
            var segment = Col("Segment") != "" ? Col("Segment") : crm.Segment ?? "";
            var h1 = Option(spec, "H1", segment);
            if (h1 > 0) prefill["H1"] = h1;
            if (signals.TryGetValue("contract_days_left", out var days)) prefill["H2"] = double.Parse(days, CultureInfo.InvariantCulture);
            prefill["H3"] = double.Parse(signals["complaints_3m"], CultureInfo.InvariantCulture);
            prefill["H4"] = double.Parse(signals["open_complaints"], CultureInfo.InvariantCulture);
            var visited = Col("visit").Trim().ToLowerInvariant();
            var h5 = Option(spec, "H5", visited == "yes" || visited == "y" || visited == "true" || visited == "1" ? "Yes" : "No");
            if (h5 > 0) prefill["H5"] = h5;

            var sitting = new Sitting { Team = DemoBriefs.AccountManagerTeam, AccountId = accountId, AccountName = crm.Company, Respondent = crm.AccountManager, Prefill = prefill };
            var problems = SurveyGenerator.PrefillProblems(spec, sitting);
            if (problems.Count > 0) return (null, problems);
            var path = PipelineSteps.Resolve(outDir + "/account_review_" + accountId + "_account-manager.html");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, SurveyGenerator.Html(spec, sitting));
            return (path, problems);
        }

        // 1-based option number whose text starts with the value (case ignored), else 0.
        static int Option(SurveySpec spec, string id, string value)
        {
            var q = spec.Questions.FirstOrDefault(x => x.Id == id);
            if (q == null || string.IsNullOrEmpty(value)) return 0;
            var i = q.Options.FindIndex(o => o.Trim().StartsWith(value.Trim(), StringComparison.OrdinalIgnoreCase));
            return i < 0 ? 0 : i + 1;
        }
    }

    // The register's local copy (output/account_risk/register.json, by review id). The job also writes each record to the
    // Data Fabric entity ReviewRecord; this file is what the board, the workbook and the dashboard read without a tenant.
    public static class RegisterFile
    {
        public const string Path = "output/account_risk/register.json";

        public static Dictionary<string, ReviewRecord> Load()
        {
            var full = PipelineSteps.Resolve(Path);
            return File.Exists(full) ? JsonSerializer.Deserialize<Dictionary<string, ReviewRecord>>(File.ReadAllText(full), PipelineSteps.Json) ?? new Dictionary<string, ReviewRecord>() : new Dictionary<string, ReviewRecord>();
        }

        public static void Save(ReviewRecord record)
        {
            var all = Load();
            all[record.ReviewId] = record;
            PipelineSteps.Write(Path, all);
        }

        // The record's fields as the Data Fabric entity ReviewRecord names them (all text; points as a number string).
        public static Dictionary<string, string> Fields(ReviewRecord r, string reviewCall = null, string taskId = null) => new Dictionary<string, string>
        {
            ["reviewId"] = r.ReviewId, ["account"] = r.AccountId, ["accountName"] = r.Name ?? "", ["manager"] = r.Manager ?? "",
            ["reviewedOn"] = r.ReviewedOn ?? "", ["reviewTrigger"] = r.Trigger ?? "", ["tier"] = r.Tier ?? "",
            ["points"] = r.Points.ToString(CultureInfo.InvariantCulture), ["changeSummary"] = Cut(r.Change, 400),
            ["rulesFired"] = Cut(string.Join(", ", r.RulesFired), 200),
            ["checklist"] = Cut(string.Join("\n", r.Checklist.Select(c => (c.Done ? "[x] " : "[ ] ") + c.Rule + ": " + c.Text)), 4000),
            ["reviewStatus"] = r.Status ?? "", ["reviewCall"] = Cut(reviewCall ?? "", 120), ["agreedAction"] = r.AgreedAction ?? "",
            ["owner"] = r.Owner ?? "", ["dueDate"] = r.DueDate ?? "", ["signedOffBy"] = r.SignedOffBy ?? "", ["directorNote"] = Cut(r.Note, 4000),
            ["taskId"] = taskId ?? ""
        };

        static string Cut(string s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s.Substring(0, max - 1) + "…";
    }
}
