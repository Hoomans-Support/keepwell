using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using UiPath.CodedWorkflows;
using UiPath.UIAutomationNext.API.Models;
using UiPath.UIAutomationNext.Enums;

namespace researchcopilot
{
    // Build item 9, run on a desktop: the robot opens Arunika Tickets, looks at "Complaints logged today", and for each
    // complaint it has not handled yet reads that account's tickets from the screen, re-scores the account with the
    // account manager's answers from the last review, and queues a review only if the playbook says the complaint
    // changes something. One pass by default; watchMinutes > 0 keeps watching, checking every checkEverySeconds.
    // The queue is output/account_risk/review_queue.json (same shape as the demo queue) until the Orchestrator queue exists.
    public class RunComplaintWatch : CodedWorkflow
    {
        const string Window = "<html app='chrome.exe' title='Arunika Tickets (demo)' />";

        [Workflow]
        public string Execute(
            string lastReviewQueuePath = "samples/account_risk/review_queue_demo.json",
            string responsesDir = "samples/account_risk/responses",
            string reviewQueuePath = "output/account_risk/review_queue.json",
            string seenPath = "output/account_risk/complaints_seen.json",
            int watchMinutes = 0,
            int checkEverySeconds = 30,
            string outputDir = "output/account_risk",
            bool toQueue = false)
        {
            // toQueue (build item 10): a complaint that changes the account's review also goes to the Orchestrator queue
            // AccountReviews, which starts the review job for that one account.
            ReviewJobs.UseHome(n => system.GetAsset(n, ReviewJobs.Folder));
            lastReviewQueuePath = string.IsNullOrEmpty(lastReviewQueuePath) ? "samples/account_risk/review_queue_demo.json" : lastReviewQueuePath;
            responsesDir = string.IsNullOrEmpty(responsesDir) ? "samples/account_risk/responses" : responsesDir;
            reviewQueuePath = string.IsNullOrEmpty(reviewQueuePath) ? "output/account_risk/review_queue.json" : reviewQueuePath;
            seenPath = string.IsNullOrEmpty(seenPath) ? "output/account_risk/complaints_seen.json" : seenPath;
            outputDir = string.IsNullOrEmpty(outputDir) ? "output/account_risk" : outputDir;
            if (checkEverySeconds < 5) checkEverySeconds = 30;

            // The last review: each account's answers and scores as they stood (the complaint is judged against this).
            var lastReview = DemoBriefs.Build(lastReviewQueuePath, responsesDir).ToDictionary(i => i.Result.AccountId, StringComparer.OrdinalIgnoreCase);
            var quarter = JsonDocument.Parse(System.IO.File.ReadAllText(PipelineSteps.Resolve(lastReviewQueuePath))).RootElement.GetProperty("quarter").GetString();
            var asOf = MockSystemsData.AsOf(DemoBriefs.SystemsData);
            var pages = MockSystems.Write(DemoBriefs.SystemsData, outputDir + "/systems");
            var url = new Uri(pages.ServiceDesk).AbsoluteUri;

            using var app = uiAutomation.Open(new TargetAppModel { Selector = Window, Url = url, BrowserType = NBrowserType.Chrome }, ScreenRobot.Browser());
            app.GoToUrl(url);

            var lines = new List<string>();
            var until = DateTime.Now.AddMinutes(Math.Max(0, watchMinutes));
            do
            {
                foreach (var (ticket, account) in SystemsScreens.ReadRecent(app).Where(c => !ComplaintWatch.Seen(seenPath).Contains(c.Ticket)))
                {
                    string line;
                    if (!lastReview.TryGetValue(account, out var last)) line = ticket + " (" + account + "): not an account under review; recorded.";
                    else
                    {
                        var tickets = SystemsScreens.ReadTickets(app, account)?.Tickets;
                        if (tickets == null) { lines.Add(ticket + ": could not read " + account + "'s tickets; will try again next check."); Log(lines.Last(), LogLevel.Warn); continue; }
                        var d = ComplaintWatch.Decide(last, tickets, asOf, ticket);
                        line = d.Reason;
                        if (d.NeedsReview)
                        {
                            var added = ComplaintWatch.Enqueue(reviewQueuePath, quarter, account, "Complaint " + ticket, d.Reason, DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                            line += added ? " Queued in " + reviewQueuePath + "." : " Already queued.";
                            if (added && toQueue)
                            {
                                system.AddQueueItem(ReviewJobs.Queue, ReviewJobs.Folder, DateTime.Now.AddDays(3), ReviewJobs.Item(account, "Complaint " + ticket, quarter), DateTime.Now,
                                    UiPath.Core.QueueItemPriority.High, ReviewJobs.Reference(account, quarter, "Complaint " + ticket), 30000);
                                line += " Sent to the " + ReviewJobs.Queue + " queue.";
                            }
                        }
                    }
                    ComplaintWatch.MarkSeen(seenPath, new[] { ticket });
                    lines.Add(line);
                    Log(line);
                }
                if (DateTime.Now < until) Thread.Sleep(checkEverySeconds * 1000);
            } while (DateTime.Now < until);

            // What each run did, appended, so the result can be checked without a screenshot of the terminal.
            var log = PipelineSteps.Resolve(outputDir + "/complaint_watch.log");
            var stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            System.IO.File.AppendAllLines(log, lines.Count == 0 ? new[] { stamp + "  No new complaints." } : lines.Select(l => stamp + "  " + l));
            return lines.Count == 0 ? "No new complaints." : string.Join(Environment.NewLine, lines);
        }
    }
}
