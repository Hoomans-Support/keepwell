using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using UiPath.CodedWorkflows;
using UiPath.GSuite.Activities.Api;

namespace researchcopilot
{
    // Build item 10, the first half of one review job (ProcessAccountReview.xaml): takes the next item from the
    // AccountReviews queue and does everything up to the review call.
    //   - No answers from the account manager yet: email them the questionnaire page (first ask, then a reminder), and
    //     put the account back in the queue for later. After MaxChases emails the director is told and a person takes it.
    //   - The robot cannot score it (not in the CRM, answers it cannot use): a person takes it (business exception).
    //   - "No action": recorded in the register, done.
    //   - Needs a call: the one-page brief (PDF), the review email with the brief attached, the call booked in both
    //     calendars, the register record opened. Returns waitForOutcome = true and the Action Center form's values.
    // The queue item is closed here, before the wait, so it never sits "in progress" while people find a time to talk.
    // book = false: everything except the calendar invite (a dry run of the booking). chaseAfterMinutes: how long the
    // account manager gets before the reminder (2 working days in real use; minutes for the demo).
    public class PrepareAccountReview : CodedWorkflow
    {
        [Workflow]
        public (bool waitForOutcome, string summary, Dictionary<string, string> taskFields) Execute(bool book = true, int chaseAfterMinutes = 2880, string responsesDir = "")
        {
            responsesDir = string.IsNullOrEmpty(responsesDir) ? ReviewJobs.ResponsesDir : responsesDir;
            if (chaseAfterMinutes <= 0) chaseAfterMinutes = 2880;
            var none = new Dictionary<string, string>();
            ReviewJobs.UseHome(n => system.GetAsset(n, ReviewJobs.Folder));

            var item = system.GetTransactionItem(ReviewJobs.Queue, ReviewJobs.Folder);
            if (item == null) { Log("No review waiting in the " + ReviewJobs.Queue + " queue."); return (false, "No review waiting in the queue.", none); }

            string S(string key) => item.SpecificContent != null && item.SpecificContent.TryGetValue(key, out var v) ? v?.ToString() ?? "" : "";
            var account = S("account"); var trigger = S("trigger"); var quarter = S("quarter");
            var chases = int.TryParse(S("chases"), out var c) ? c : 0;
            Log("Review " + account + " (" + trigger + ", " + quarter + "), " + chases + " email(s) to the account manager so far.");

            try
            {
                var systems = File.Exists(PipelineSteps.Resolve(SystemsReading.Path)) ? SystemsReading.Path : DemoBriefs.SystemsData;
                var input = DemoBriefs.Build(ReviewJobs.OneAccountQueue(account, trigger, quarter), responsesDir, systemsPath: systems).Single();
                var r = input.Result;
                var company = input.Crm?.Company ?? r.Name ?? account;
                var today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var (calendar, gmail) = ReviewCalendar.Services(services.Container);
                // The director's digest (one email per run): add this account's outcome; the job that completes it sends it.
                void Digest(string kind, string note = null, string callText = null, string callLink = null, string brief = null)
                {
                    var done = ReviewDigest.Add(trigger, quarter, new ReviewDigest.Entry { Account = account, Company = company, Kind = kind, Tier = r.Tier,
                        Manager = r.Manager, Call = callText, CallLink = callLink, Brief = brief, Note = note });
                    if (done == null) return;
                    var (t, q, entries) = done.Value;
                    var calls = entries.Count(e => e.Kind == "call");
                    ReviewCalendar.SendHtml(gmail, ReviewCalendar.DirectorEmail,
                        (t.StartsWith("Quarterly", StringComparison.OrdinalIgnoreCase) ? q + " review" : t) + ": " + calls + " review call" + (calls == 1 ? "" : "s") + " booked",
                        ReviewEmails.Digest(t, entries), attachmentPath: string.Join("|", entries.Where(e => !string.IsNullOrEmpty(e.Brief)).Select(e => e.Brief)));
                    ReviewDigest.MarkSent(t, q);
                    Log("Digest sent to the director: " + entries.Count + " account(s), " + calls + " call(s).");
                }

                // 1. The account manager has not answered yet.
                // (An account missing from the CRM has no questionnaire to send: it goes to a person below, not to a chase.)
                if (r.Status != RiskResult.Scored && r.Problems.Contains(DemoBriefs.NoResponse) && !r.Problems.Contains(DemoBriefs.NotInCrm))
                {
                    if (chases >= ReviewJobs.MaxChases)
                    {
                        Digest("person", note: "no answers after " + chases + " emails");
                        ReviewCalendar.SendHtml(gmail, ReviewCalendar.DirectorEmail, "No review answers for " + company + " after " + chases + " emails",
                            ReviewEmails.DirectorNoAnswers(company, account, r.Manager, chases), cc: ReviewCalendar.AccountManagerEmail);
                        return Close(item, false, account + ": no answers after " + chases + " emails; the director was told and a person takes it.", "Business", "No account manager answers");
                    }
                    var (page, why) = QuestionnaireLink.Write(account, systems);
                    var first = chases == 0;
                    ReviewCalendar.SendHtml(gmail, ReviewCalendar.AccountManagerEmail,
                        (first ? "Account review: " : "Reminder, account review: ") + company + " (" + account + ")",
                        ReviewEmails.AskForAnswers(r.Manager, company, account, trigger, first, page == null ? null : Path.GetFileName(page), page == null ? string.Join(" ", why) : null),
                        attachmentPath: page);
                    var next = DateTime.Now.AddMinutes(chaseAfterMinutes);
                    Digest("waiting", note: "asked " + r.Manager);
                    system.AddQueueItem(ReviewJobs.Queue, ReviewJobs.Folder, next.AddDays(5), ReviewJobs.Item(account, trigger, quarter, chases + 1), next,
                        UiPath.Core.QueueItemPriority.Normal, ReviewJobs.Reference(account, quarter, trigger) + " #" + (chases + 1), 30000);
                    return Close(item, false, account + ": " + (first ? "asked " : "reminded ") + r.Manager + " for their answers; checking again after " +
                        next.ToString("d MMM HH:mm", CultureInfo.InvariantCulture) + ".", null, null);
                }

                // 2. The robot cannot score it: a person takes it, with the reasons.
                if (r.Status != RiskResult.Scored)
                {
                    Digest("person", note: string.Join(" ", r.Problems).TrimEnd('.'));
                    return Close(item, false, account + ": a person checks it (" + string.Join(" ", r.Problems) + ")", "Business", string.Join(" ", r.Problems));
                }

                // 3. No call needed: recorded, done.
                var record = ReviewRegister.Open(r, input.Change, trigger, today, input.Book.Tiers.Last().Name);
                if (record.Status == ReviewRecord.NoActionNeeded)
                {
                    RegisterFile.Save(record);
                    Digest("noaction");
                    return Close(item, false, account + ": " + r.Tier + " (" + r.Points + " points), recorded in the register.", null, null);
                }

                // 4. Needs a call: the call booked (the account manager's preparation list goes in the invite, so they get
                // no separate email), the brief, the register record. The brief goes to the director in the run's digest, or
                // in its own email when the review is not part of one (a complaint).
                // Book first, so the brief carries the call time and its Google Calendar link.
                var call = ReviewCallBooking.Schedule(calendar, gmail, s => Log(s), accountId: account, book: book, prepare: AccountBrief.Plan(input).Before,
                    makeNotes: book ? (co, acc, start) => CallNotes.Create(services.Container, co, acc, start, ReviewCalendar.DirectorEmail) : null);
                ReviewCalls.Call booked = null;
                if (ReviewCalls.Load().TryGetValue(account, out var found) && found.End > DateTimeOffset.Now) { booked = found; input.CallStart = found.Start; input.CallLink = found.Link; }
                var (html, pdf) = AccountBrief.Write(input, "output/account_risk/briefs");
                var briefPath = PipelineSteps.Resolve(pdf ?? html);
                RegisterFile.Save(record);
                var callText = booked != null ? booked.Start.ToOffset(CallSlots.Jakarta).ToString("ddd d MMM, HH:mm", CultureInfo.InvariantCulture) : call;
                if (ReviewDigest.Collects(trigger, quarter, account)) Digest("call", callText: callText, callLink: booked?.Link, brief: briefPath);
                else ReviewCalendar.SendHtml(gmail, ReviewCalendar.DirectorEmail, "Review call brief: " + company + ", " + r.Tier.ToLowerInvariant(),
                    ReviewEmails.ReviewReady(r.Manager, company, account, trigger, r.Tier, input.Change?.Summary, call), attachmentPath: briefPath);

                var fields = RegisterFile.Fields(record, call);
                fields["quarter"] = quarter;
                fields["accountTitle"] = company + " (" + account + ")";
                fields["tierLine"] = r.Tier + ", " + r.Points + " points";
                // Idea 1: the notes doc and the call's end, for the wait and the GenAI draft in ProcessAccountReview.xaml.
                fields["notesLink"] = booked?.Notes ?? "";
                fields["callEnd"] = booked != null ? booked.End.ToString("o", CultureInfo.InvariantCulture) : "";
                fields["signOff"] = string.Equals(r.Tier, input.Book.Tiers.First().Name, StringComparison.OrdinalIgnoreCase) ? "yes" : "no";
                for (var i = 0; i < 6; i++)
                {
                    var todo = i < record.Checklist.Count ? record.Checklist[i] : null;
                    fields["todo" + (i + 1)] = todo == null ? "" : (i == 5 && record.Checklist.Count > 6 ? todo.Text + " (+" + (record.Checklist.Count - 6) + " more in the brief)" : todo.Text);
                    fields["todoRule" + (i + 1)] = todo?.Rule ?? "";
                }
                try { DashboardRun.Write(s => Log(s)); } catch (Exception ex) { Log("Dashboard not refreshed: " + ex.Message, LogLevel.Warn); }
                var (ok, summary, _) = Close(item, true, account + ": " + r.Tier + " (" + r.Points + " points); brief to the director, preparation in " + r.Manager + "'s invite; " + call, null, null);
                return (ok, summary, fields);
            }
            catch (Exception ex)
            {
                // A system problem (Google, the PDF, a file): the queue retries the item once.
                system.SetTransactionStatus(item, UiPath.Core.ProcessingStatus.Failed, ReviewJobs.Folder, new Dictionary<string, object>(), new Dictionary<string, object>(), ex.ToString(), UiPath.Core.Activities.ErrorType.Application, ex.Message, 30000);
                throw;
            }
        }

        // Closes the queue item: Successful, or Failed with a business reason (a person takes it).
        (bool, string, Dictionary<string, string>) Close(UiPath.Core.QueueItem item, bool wait, string summary, string error, string reason)
        {
            if (error == null)
                system.SetTransactionStatus(item, UiPath.Core.ProcessingStatus.Successful, ReviewJobs.Folder, new Dictionary<string, object>(), new Dictionary<string, object> { ["result"] = summary }, "", UiPath.Core.Activities.ErrorType.Business, "", 30000);
            else
                system.SetTransactionStatus(item, UiPath.Core.ProcessingStatus.Failed, ReviewJobs.Folder, new Dictionary<string, object>(), new Dictionary<string, object>(), summary, UiPath.Core.Activities.ErrorType.Business, reason.Length > 200 ? reason.Substring(0, 199) + "…" : reason, 30000);
            Log(summary, error == null ? LogLevel.Info : LogLevel.Warn);
            return (wait, summary, new Dictionary<string, string>());
        }

    }
}
