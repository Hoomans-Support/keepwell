using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using UiPath.CodedWorkflows;
using UiPath.UIAutomationNext.API.Models;
using UiPath.UIAutomationNext.Enums;

namespace researchcopilot
{
    // The whole quarterly review for every account in the queue: score each one from the systems and the account
    // manager's answers, write a brief for every account that needs a call, and write the review workbook (this quarter
    // highlighted, last quarter as recorded). openWhenDone shows the workbook in Excel at the end (run it on a desktop).
    // readScreens (build item 6, desktop only): the robot first reads every account's Arunika Accounts card and Arunika Tickets
    // tickets from the screens and scores on that (saved in output/account_risk/systems_read.json); without it, the
    // review uses the systems' data file (tests, runs without a desktop).
    public class RunQuarterlyReview : CodedWorkflow
    {
        const string CrmWindow = "<html app='chrome.exe' title='Arunika Accounts (demo)' />";
        const string ServiceDeskWindow = "<html app='chrome.exe' title='Arunika Tickets (demo)' />";

        [Workflow]
        public string Execute(
            string queuePath = "samples/account_risk/review_queue_demo.json",
            string responsesDir = "samples/account_risk/responses",
            string outputDir = "output/account_risk",
            bool openWhenDone = false,
            bool readScreens = false,
            bool toQueue = false)
        {
            // toQueue (build item 10): also put every account in the Orchestrator queue AccountReviews, one item each;
            // the queue trigger then starts one ProcessAccountReview job per account.
            ReviewJobs.UseHome(n => system.GetAsset(n, ReviewJobs.Folder));
            queuePath = string.IsNullOrEmpty(queuePath) ? "samples/account_risk/review_queue_demo.json" : queuePath;
            responsesDir = string.IsNullOrEmpty(responsesDir) ? "samples/account_risk/responses" : responsesDir;
            outputDir = string.IsNullOrEmpty(outputDir) ? "output/account_risk" : outputDir;

            var playbookCheck = AccountRisk.Check("samples/account_risk/playbook.xlsx", "samples/account_risk/test_accounts.xlsx");
            PipelineSteps.Write(outputDir + "/playbook_check.json", playbookCheck);
            foreach (var flag in playbookCheck.Flags) Log("Playbook problem: " + flag, LogLevel.Warn);
            foreach (var mismatch in playbookCheck.Mismatches)
                Log(mismatch.AccountId + " " + mismatch.Name + ": expected " + mismatch.Expected + ", got " + mismatch.Got + " (" + mismatch.Detail + ")", LogLevel.Warn);
            if (!playbookCheck.Passed)
                throw new InvalidOperationException("Quarterly review stopped: playbook check failed. No accounts were scored or queued.");

            var systemsPath = readScreens ? ReadScreens(queuePath, outputDir) : DemoBriefs.SystemsData;
            // Listed customers' annual reports, from their own investor-relations pages (context only, never scored).
            // A failure here never stops the review.
            if (readScreens)
                try { Log(AnnualReportFetch.Run(uiAutomation, s => Log(s))); }
                catch (Exception ex) { Log("Annual reports not read: " + ex.Message, LogLevel.Warn); }
            var inputs = DemoBriefs.Build(queuePath, responsesDir, systemsPath: systemsPath);
            var book = inputs.First().Book;
            var quarter = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(PipelineSteps.Resolve(queuePath))).RootElement.GetProperty("quarter").GetString();

            var lines = new List<string>();
            foreach (var i in inputs)
            {
                var r = i.Result;
                if (r.Status != RiskResult.Scored) { lines.Add(r.AccountId + ": a person checks it (" + string.Join(" ", r.Problems) + ")"); Log(lines.Last(), LogLevel.Warn); continue; }
                if (r.Tier == book.Tiers.Last().Name) { lines.Add(r.AccountId + ": " + r.Tier + " (" + r.Points + "), recorded"); continue; }
                var (html, pdf) = AccountBrief.Write(i, outputDir + "/briefs");
                lines.Add(r.AccountId + ": " + r.Tier + " (" + r.Points + "), brief " + (pdf ?? html));
            }

            var workbook = PipelineSteps.Resolve(outputDir + "/review_workbook.xlsx");
            try { XlsxWriter.Save(workbook, ReviewWorkbook.Build(inputs, quarter, DemoBriefs.History)); }
            catch (Exception ex) { Log("Review workbook not written: " + ex.Message, LogLevel.Warn); workbook = null; }
            var t = ReviewWorkbook.Count(inputs);
            var summary = quarter + ": " + string.Join(", ", t.Accounts.Select(kv => kv.Value + " " + kv.Key))
                + ". Annual billing in accounts that need a call: IDR " + t.FlaggedAnnualBillingIdr.ToString("N0", CultureInfo.InvariantCulture)
                + (workbook == null ? ". Workbook unavailable; see the warning above." : ". Workbook: " + workbook);
            if (toQueue)
            {
                // One email to the director for the whole run (ReviewDigest), not one per account.
                foreach (var g in inputs.GroupBy(i => i.Trigger)) ReviewDigest.Start(g.Key, quarter, g.Select(i => i.Result.AccountId));
                foreach (var i in inputs)
                    system.AddQueueItem(ReviewJobs.Queue, ReviewJobs.Folder, DateTime.Now.AddDays(14), ReviewJobs.Item(i.Result.AccountId, i.Trigger, quarter), DateTime.Now,
                        UiPath.Core.QueueItemPriority.Normal, ReviewJobs.Reference(i.Result.AccountId, quarter, i.Trigger), 30000);
                summary += " Queued " + inputs.Count + " account(s) in " + ReviewJobs.Queue + ".";
            }
            try { summary += " " + DashboardRun.Write(s => Log(s)); }
            catch (Exception ex) { Log("Dashboard not refreshed: " + ex.Message, LogLevel.Warn); }
            foreach (var l in lines) Log(l);
            Log(summary);

            if (openWhenDone && workbook != null) Process.Start(new ProcessStartInfo(workbook) { UseShellExecute = true });
            return summary;
        }

        // Reads every queued account on the two systems' screens: the whole CRM pass first, then Arunika Tickets pass.
        // An account the robot cannot read goes to a person (never scored as "nothing found").
        string ReadScreens(string queuePath, string outputDir)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(PipelineSteps.Resolve(queuePath)));
            var accounts = doc.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("account").GetString())
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var pages = MockSystems.Write(DemoBriefs.SystemsData, outputDir + "/systems");
            var reading = new SystemsReading { ReadAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) };
            var clock = Stopwatch.StartNew();
            ScreenRobot.TakeTimings();

            var crmUrl = new Uri(pages.Crm).AbsoluteUri;
            using (var crm = uiAutomation.Open(new TargetAppModel { Selector = CrmWindow, Url = crmUrl, BrowserType = NBrowserType.Chrome }, ScreenRobot.Browser()))
            {
                crm.GoToUrl(crmUrl);
                foreach (var id in accounts)
                {
                    var s = Twice(() => SystemsScreens.ReadCrm(crm, id), out var error);
                    if (s == null) { reading.Unread[id] = "The robot could not read the account on the Arunika Accounts screen (" + error + ")."; Log(id + ": CRM not read, " + error, LogLevel.Warn); continue; }
                    reading.AsOf ??= s.AsOf;
                    if (s.Record == null) { reading.NotInCrm.Add(id); Log(id + ": not in Arunika Accounts."); }
                    else { reading.Crm.Add(s.Record); Log(id + ": CRM read (" + s.Record.Company + ", contract end " + s.Record.ContractEnd + ")."); }
                }
            }

            var sdUrl = new Uri(pages.ServiceDesk).AbsoluteUri;
            using (var sd = uiAutomation.Open(new TargetAppModel { Selector = ServiceDeskWindow, Url = sdUrl, BrowserType = NBrowserType.Chrome }, ScreenRobot.Browser()))
            {
                sd.GoToUrl(sdUrl);
                foreach (var id in accounts.Where(a => !reading.Unread.ContainsKey(a)))
                {
                    var t = Twice(() => SystemsScreens.ReadTickets(sd, id), out var error);
                    if (t == null) { reading.Unread[id] = "The robot could not read the account's Arunika tickets (" + (error ?? "the portal did not answer") + ")."; Log(id + ": tickets not read.", LogLevel.Warn); continue; }
                    reading.AsOf ??= t.AsOf;
                    reading.Tickets[id] = t.Tickets;
                    Log(id + ": " + t.Tickets.Count + " ticket(s) read, " + t.Tickets.Count(x => x.IsComplaint) + " complaint(s).");
                }
            }

            if (string.IsNullOrEmpty(reading.AsOf)) throw new InvalidOperationException("The robot could not read the systems' date (#as-of) on either screen.");
            reading.Method = SystemsScreens.ReadMethod;
            reading.Seconds = Math.Round(clock.Elapsed.TotalSeconds, 1);
            reading.Steps = ScreenRobot.Summary(ScreenRobot.TakeTimings());
            reading.Save();
            Log("Read " + accounts.Count + " accounts from the screens in " + reading.Seconds + " s (" + reading.Method + "): " + reading.Crm.Count + " in the CRM, "
                + reading.NotInCrm.Count + " not in the CRM, " + reading.Unread.Count + " not read. Saved in " + SystemsReading.Path + ".");
            return SystemsReading.Path;
        }

        // One retry for a read that threw (a page redrawing mid-read); null and the reason if it fails twice.
        static T Twice<T>(Func<T> read, out string error) where T : class
        {
            error = null;
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                try { return read(); }
                catch (Exception ex) { error = ex.Message; }
            }
            return null;
        }
    }
}
