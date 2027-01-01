using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using UiPath.CodedWorkflows;
using UiPath.GSuite.Activities.Api;

namespace researchcopilot
{
    // Follow-up when an account manager answers "Nothing yet" about a lapsed contract (questionnaire L2, code 5).
    // The brief already puts "phone the client" first; this workflow does the rest, one step per day it runs:
    //   b. right away: a 30-minute "Renewal call" hold in the account manager's calendar, in their first free slot
    //      within 2 working days;
    //   c. 3 days after the answer, still nothing: a reminder email to the account manager;
    //   d. a week after the answer, still nothing: an email to the director, with the account manager's reasons.
    // A newer answer that is no longer "Nothing yet" stops it. Each step is done once (output/account_risk/followups.json)
    // and adds a note to the review board. send = false (the default) only reports what it would do.
    // today: the review's date (yyyy-MM-dd); empty = the systems' as-of date, so the demo can step through the days.
    public class RunNothingYetFollowUp : CodedWorkflow
    {
        [Workflow]
        public string Execute(string today = "", bool send = false,
            string queuePath = "samples/account_risk/review_queue_demo.json", string responsesDir = "samples/account_risk/responses")
        {
            queuePath = string.IsNullOrEmpty(queuePath) ? "samples/account_risk/review_queue_demo.json" : queuePath;
            responsesDir = string.IsNullOrEmpty(responsesDir) ? "samples/account_risk/responses" : responsesDir;
            var systems = File.Exists(PipelineSteps.Resolve(SystemsReading.Path)) ? SystemsReading.Path : DemoBriefs.SystemsData;
            var day = DateTime.ParseExact(string.IsNullOrEmpty(today) ? MockSystemsData.AsOf(systems) : today, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var quarter = JsonDocument.Parse(File.ReadAllText(PipelineSteps.Resolve(queuePath))).RootElement.GetProperty("quarter").GetString();

            var state = FollowUps.Load();
            var added = new List<BoardNote>();
            // Google is only reached when a step is actually due.
            IGoogleCalendarService cal = null; IGmailService mail = null;
            (IGoogleCalendarService Calendar, IGmailService Gmail) G() { if (cal == null) (cal, mail) = ReviewCalendar.Services(serviceContainer); return (cal, mail); }

            var lines = new List<string>();
            foreach (var b in DemoBriefs.Build(queuePath, responsesDir, systemsPath: systems).Where(i => i.NothingYet))
            {
                var r = b.Result;
                var company = b.Crm?.Company ?? r.Name;
                var answered = ReviewAnswers.Latest(responsesDir, r.AccountId, DemoBriefs.AccountManagerTeam)?.SubmittedAt;
                var since = answered == null ? 0 : (int)(day - DateTime.Parse(answered, CultureInfo.InvariantCulture).Date).TotalDays;
                var s = state.TryGetValue(r.AccountId, out var x) ? x : (state[r.AccountId] = new FollowUp());
                var reasons = string.Join(" ", (b.Notes ?? new List<AmNote>()).Where(n => n.Question == "L3").Select(n => n.Text.Replace("\n", " ")));

                foreach (var step in FollowUps.Due(s, since))
                {
                    string line;
                    if (step == "hold")
                    {
                        var (calendar, _) = G();
                        var now = DateTimeOffset.Now.ToOffset(CallSlots.Jakarta);
                        var from = now.AddMinutes(30 - now.Minute % 30).AddSeconds(-now.Second);
                        var mine = ReviewCalendar.Blocks(calendar, calendar.GetDefaultCalendar(), "account manager", from, from.AddDays(6));
                        var slot = CallSlots.FirstFree(mine, from, 2, TimeSpan.FromMinutes(30));
                        if (slot == null) { lines.Add(r.AccountId + ": no free half hour in the account manager's next 2 working days for a call hold; the reminder will follow."); s.Hold = day.ToString("yyyy-MM-dd"); continue; }
                        line = r.AccountId + ": call hold " + CallSlots.Show(slot.Value, TimeSpan.FromMinutes(30)) + " in " + r.Manager + "'s calendar";
                        if (send)
                        {
                            s.HoldEventId = calendar.CreateEvent(calendar.GetDefaultCalendar(), new CreateCalendarItem()
                                .WithTitle("Renewal call: " + company + " (" + r.AccountId + ")").WithStartDate(slot.Value).WithEndDate(slot.Value.AddMinutes(30))
                                .WithTimezone(ReviewCalendar.Timezone)
                                .NewDescription("Hold booked by the review robot: you said nothing has been done about the lapsed renewal yet. Phone the client before the review call. Demo, synthetic data."))?.Id;
                            s.Hold = day.ToString("yyyy-MM-dd");
                            added.Add(Note(r.AccountId, quarter, "Call hold booked for " + r.Manager + ": " + CallSlots.Show(slot.Value, TimeSpan.FromMinutes(30)) + ".", day));
                        }
                    }
                    else if (step == "remind")
                    {
                        line = r.AccountId + ": " + since + " days since 'Nothing yet', reminder to " + r.Manager;
                        if (send)
                        {
                            ReviewCalendar.SendHtml(G().Gmail, ReviewCalendar.AccountManagerEmail, "Renewal for " + company + ": have you called them yet?",
                                "<p>Hi " + WebUtility.HtmlEncode(r.Manager) + ",</p><p>" + since + " days ago you said nothing had been done yet about the renewal of <b>" + WebUtility.HtmlEncode(company) +
                                "</b>, whose contract has lapsed. Have you called them? Please update your answers in the review questionnaire, so the brief and the review board show where things stand.</p>" +
                                "<p>If nothing has happened in a week from your answer, the director is told.</p><p><i>Sent by the review robot. Demo, synthetic data.</i></p>");
                            s.Reminded = day.ToString("yyyy-MM-dd");
                            added.Add(Note(r.AccountId, quarter, "Reminder sent to " + r.Manager + ": still nothing done after " + since + " days.", day));
                        }
                    }
                    else
                    {
                        line = r.AccountId + ": " + since + " days since 'Nothing yet', director told";
                        if (send)
                        {
                            ReviewCalendar.SendHtml(G().Gmail, ReviewCalendar.DirectorEmail + "," + ReviewCalendar.AccountManagerEmail, "Lapsed renewal, no action for a week: " + company,
                                "<p>The contract of <b>" + WebUtility.HtmlEncode(company) + "</b> (" + r.AccountId + ") has lapsed, and a week after the review " + WebUtility.HtmlEncode(r.Manager) +
                                " still reports no renewal action.</p>" + (reasons == "" ? "" : "<p>Their reason, word for word: &ldquo;" + WebUtility.HtmlEncode(reasons) + "&rdquo;</p>") +
                                "<p>Please talk to " + WebUtility.HtmlEncode(r.Manager) + " about the next step. The review board for this account has the full picture.</p><p><i>Sent by the review robot. Demo, synthetic data.</i></p>");
                            s.Escalated = day.ToString("yyyy-MM-dd");
                            added.Add(Note(r.AccountId, quarter, "Director told: no renewal action " + since + " days after the review.", day));
                        }
                    }
                    lines.Add(line + (send ? "." : " (not sent: run with send:=true)."));
                }
                if (FollowUps.Due(s, since).Count == 0 && !lines.Any(l => l.StartsWith(r.AccountId)))
                    lines.Add(r.AccountId + ": nothing due on " + day.ToString("d MMM", CultureInfo.InvariantCulture) + " (" + since + " days since the answer).");
            }

            if (send) { FollowUps.Save(state); if (added.Count > 0) lines.Add(added.Count + " board note(s) added to " + BoardStore.Add(added, (path, args) => RunWorkflow(path, args)) + "."); }
            if (lines.Count == 0) lines.Add("No account manager answered 'Nothing yet'.");
            foreach (var l in lines) Log(l);
            return string.Join(Environment.NewLine, lines);
        }

        static BoardNote Note(string account, string quarter, string text, DateTime day) => new BoardNote
        {
            Account = account, Quarter = quarter, Column = BoardNote.NextSteps, Author = "Review robot", Text = text, Source = "Follow-up", Created = day.ToString("yyyy-MM-dd")
        };
    }

    // What has been done for one account's "Nothing yet" follow-up (dates, yyyy-MM-dd).
    public class FollowUp
    {
        public string Hold { get; set; }
        public string HoldEventId { get; set; }
        public string Reminded { get; set; }
        public string Escalated { get; set; }
    }

    public static class FollowUps
    {
        public const string Path = "output/account_risk/followups.json";

        // The steps due now, in order: the hold right away, the reminder from day 3, the director from day 7; each once.
        public static List<string> Due(FollowUp s, int daysSinceAnswer)
        {
            var due = new List<string>();
            if (s.Hold == null) due.Add("hold");
            if (s.Reminded == null && daysSinceAnswer >= 3) due.Add("remind");
            if (s.Escalated == null && daysSinceAnswer >= 7) due.Add("escalate");
            return due;
        }

        public static Dictionary<string, FollowUp> Load()
        {
            var full = PipelineSteps.Resolve(Path);
            return File.Exists(full) ? JsonSerializer.Deserialize<Dictionary<string, FollowUp>>(File.ReadAllText(full)) ?? new Dictionary<string, FollowUp>() : new Dictionary<string, FollowUp>();
        }

        public static void Save(Dictionary<string, FollowUp> state) => PipelineSteps.Write(Path, state);
    }
}
