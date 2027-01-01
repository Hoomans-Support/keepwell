using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Writes the account manager's one-page brief (HTML and PDF) for each account in the review queue that needs a call.
    // "No action" accounts get no brief (they are only recorded); an account the robot could not score, or whose
    // answers could not be used, goes to a person.
    public class RunAccountBrief : CodedWorkflow
    {
        [Workflow]
        public string Execute(
            string accountId = "",
            string queuePath = "samples/account_risk/review_queue_demo.json",
            string responsesDir = "samples/account_risk/responses",
            string outputDir = "output/account_risk/briefs",
            string systemsPath = "")
        {
            queuePath = Or(queuePath, "samples/account_risk/review_queue_demo.json");
            responsesDir = Or(responsesDir, "samples/account_risk/responses");
            outputDir = Or(outputDir, "output/account_risk/briefs");
            accountId = accountId ?? ""; // the CLI passes null for an argument it was not given
            // What the robot last read from the screens (item 6), else the systems' data file.
            if (string.IsNullOrEmpty(systemsPath))
                systemsPath = File.Exists(PipelineSteps.Resolve(SystemsReading.Path)) ? SystemsReading.Path : DemoBriefs.SystemsData;

            var lines = new List<string> { "Scored on " + systemsPath + "." };
            foreach (var input in DemoBriefs.Build(queuePath, responsesDir, systemsPath: systemsPath).Where(i => accountId == "" || i.Result.AccountId == accountId))
            {
                var r = input.Result;
                if (r.Status != RiskResult.Scored) { lines.Add(r.AccountId + ": sent to a person (" + string.Join(" ", r.Problems) + ")"); continue; }
                if (r.Tier == input.Book.Tiers.Last().Name) { lines.Add(r.AccountId + ": " + r.Tier + ", recorded, no brief"); continue; }
                string html, pdf;
                try { (html, pdf) = AccountBrief.Write(input, outputDir); }
                catch (IOException ex) { lines.Add(r.AccountId + ": brief not updated, " + ex.Message); Log(lines.Last(), LogLevel.Warn); continue; }
                var pages = pdf == null ? 0 : AccountBrief.PdfPageCount(pdf);
                lines.Add(r.AccountId + ": " + r.Tier + " -> " + (pdf ?? html) + (pdf == null ? " (no Chrome/Edge, HTML only)" : ", " + pages + " page(s)"));
                if (pages > 1) Log(r.AccountId + "'s brief runs to " + pages + " pages; it should fit on one.", LogLevel.Warn);
            }
            foreach (var l in lines) Log(l);
            return string.Join(Environment.NewLine, lines);
        }

        static string Or(string s, string fallback) => string.IsNullOrEmpty(s) ? fallback : s;
    }

    // Assembles each brief's inputs: the review queue (which account, and why), the system signals (what the robot read on the
    // Arunika Accounts and Tickets screens, or the systems' data file when no robot ran), the account manager's saved questionnaire response mapped to playbook
    // signals through [SIGNAL], and last quarter's history.
    public static class DemoBriefs
    {
        public const string Playbook = "samples/account_risk/playbook.xlsx";
        public const string Questionnaire = "samples/account_risk/account_review_qre.docx";
        public const string SystemsData = "samples/account_risk/mock_systems.json";
        public const string History = "samples/account_risk/review_history.xlsx";
        public const string ClientList = "samples/account_risk/client_list.xlsx";
        public const string AccountManagerTeam = "ACCOUNT MANAGER";

        // systemsPath: where the CRM and Arunika Tickets values come from. The default is the systems' own data file (for
        // tests and runs without a desktop); a robot run passes what it read from the screens (SystemsReading.Path),
        // which has the same shape.
        public static List<BriefInput> Build(string queuePath, string responsesDir, string playbookPath = Playbook, string systemsPath = SystemsData)
        {
            systemsPath = string.IsNullOrEmpty(systemsPath) ? SystemsData : systemsPath;
            var book = AccountRisk.LoadPlaybook(playbookPath);
            var spec = QreParser.Parse(PipelineSteps.Resolve(Questionnaire));
            var asOf = MockSystemsData.AsOf(systemsPath);
            using var doc = JsonDocument.Parse(File.ReadAllText(PipelineSteps.Resolve(queuePath)));
            var quarter = doc.RootElement.GetProperty("quarter").GetString();
            var before = ReviewHistory.Previous(ReviewHistory.Load(History), quarter);
            var unread = MockSystemsData.Unread(systemsPath);
            var clients = Xlsx.ReadTables(ClientList)["Clients"].ToDictionary(r => r["Account"], r => r, StringComparer.OrdinalIgnoreCase);
            string Client(string id, string col) => clients.TryGetValue(id, out var row) && row.TryGetValue(col, out var v) ? v : "";

            var inputs = new List<BriefInput>();
            foreach (var item in doc.RootElement.GetProperty("items").EnumerateArray())
            {
                var id = item.GetProperty("account").GetString();
                // Not in Arunika Accounts (e.g. renamed after a merger): no contract date, so the scorer sends it to a person.
                var crm = MockSystemsData.Crm(systemsPath, id);
                var tickets = MockSystemsData.Tickets(systemsPath, id);
                var account = new Account { Id = id, Name = crm?.Company ?? Client(id, "Name"), Manager = crm?.AccountManager ?? Client(id, "Account manager"), Role = Client(id, "AM role") };
                // Today's reading of the systems first; the values built into the questionnaire link may be days old.
                foreach (var kv in MockSystemsData.Signals(crm, tickets, asOf)) account.Signals[kv.Key] = kv.Value;

                var mapped = Answers(spec, book, responsesDir, id);
                foreach (var kv in mapped.Signals.Where(kv => !account.Signals.ContainsKey(kv.Key))) account.Signals[kv.Key] = kv.Value;

                var result = AccountRisk.Score(book, account);
                if (mapped.Problems.Count > 0 && result.Status == RiskResult.Scored)
                {
                    // Answers that could not be used are never scored around: a person looks at them.
                    result = new RiskResult { AccountId = id, Name = account.Name, Manager = account.Manager, Role = account.Role,
                        Status = RiskResult.NeedsHuman, Tier = AccountRisk.NeedsHumanTier, Action = "A person checks this account by hand" };
                }
                // An account the robot could not read is not "nothing to report": a person looks at it.
                if (unread.ContainsKey(id) && result.Status == RiskResult.Scored)
                    result = new RiskResult { AccountId = id, Name = account.Name, Manager = account.Manager, Role = account.Role,
                        Status = RiskResult.NeedsHuman, Tier = AccountRisk.NeedsHumanTier, Action = "A person checks this account by hand" };
                if (result.Status != RiskResult.Scored)
                {
                    result.Problems.AddRange(mapped.Problems.Where(p => !result.Problems.Contains(p)));
                    result.Problems = Plain(result.Problems, crm == null, mapped.Problems.Contains(NoResponse));
                    if (unread.TryGetValue(id, out var why)) result.Problems.Add(why);
                }

                PastReview past = null;
                before?.TryGetValue(id, out past);
                inputs.Add(new BriefInput
                {
                    Book = book, Account = account, Result = result, Crm = crm, Tickets = tickets,
                    Change = result.Status == RiskResult.Scored ? ReviewHistory.Compare(book, result, past) : null,
                    Trigger = item.GetProperty("trigger").GetString(), PreparedOn = asOf, Notes = mapped.Notes, Context = mapped.Context, NothingYet = mapped.NothingYet,
                    PlaybookLabel = "the commercial team's playbook (" + Path.GetFileName(playbookPath) + ", proven on the test accounts)"
                });
            }
            return inputs;
        }

        public const string NoResponse = "No account manager response yet (chase it).";
        public const string NotInCrm = "Not in Arunika Accounts (no contract date).";

        // The account manager's latest finished response for the account, mapped; no response is itself a problem.
        public static MappedAnswers Answers(SurveySpec spec, Playbook book, string responsesDir, string accountId)
        {
            var response = ReviewAnswers.Latest(responsesDir, accountId, AccountManagerTeam);
            if (response == null) return new MappedAnswers { Account = accountId, Problems = { NoResponse } };
            return ReviewAnswers.Map(spec, book, response, accountId);
        }

        // The reasons a person reads, by cause rather than by signal: with no response, every account manager signal is
        // missing, which says nothing new; with no CRM record, the contract date is missing for the same reason.
        static List<string> Plain(List<string> problems, bool notInCrm, bool noResponse)
        {
            var plain = problems.Where(p => !(noResponse && p.EndsWith("(from Account manager).")) && p != NoResponse)
                .Select(p => notInCrm && p.StartsWith("contract_days_left is missing") ? NotInCrm : p).ToList();
            if (noResponse) plain.Add(NoResponse);
            return plain;
        }
    }
}
