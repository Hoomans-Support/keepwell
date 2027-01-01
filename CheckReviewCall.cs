using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The day before the review call: reads both calendars again and checks two things (people rarely click accept or
    // decline, but they do book over things and delete invites): the call is still in both calendars, and nothing now
    // overlaps it. If either fails, it tells the account manager to rebook, with what went wrong and the next time free
    // for both. sendEmail = false (the default) only reports. Reads output/account_risk/review_call.json (the booked call,
    // written by ScheduleReviewCall); writes review_call_check.json.
    public class CheckReviewCall : CodedWorkflow
    {
        [Workflow]
        public string Execute(bool sendEmail = false)
        {
            var path = PipelineSteps.Resolve(ReviewCalendar.RecordPath);
            if (!System.IO.File.Exists(path)) return "No review call booked yet (run ScheduleReviewCall with book:=true first).";
            var r = JsonDocument.Parse(System.IO.File.ReadAllText(path)).RootElement;
            string S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            if (S("start") == null) return "No booked call on record; nothing to check.";

            var start = DateTimeOffset.Parse(S("start"));
            var length = TimeSpan.FromMinutes(r.GetProperty("minutes").GetInt32());
            var end = start.Add(length);
            var (am, director, company, eventId) = (S("accountManagerEmail"), S("directorEmail"), S("company"), S("eventId"));

            var (calendar, gmail) = ReviewCalendar.Services(serviceContainer);
            var day = start.AddHours(-start.ToOffset(CallSlots.Jakarta).Hour);
            var blocks = ReviewCalendar.Blocks(calendar, ReviewCalendar.Find(calendar, am), "account manager", day, day.AddDays(8))
                .Concat(ReviewCalendar.Blocks(calendar, ReviewCalendar.Find(calendar, director), "director", day, day.AddDays(8))).ToList();

            // 1. The call itself must still be in both calendars (deleted or declined = they won't be there).
            var missing = CallSlots.MissingCall(blocks, eventId, new[] { "account manager", "director" });
            // 2. Nothing else may overlap it. The call shows in both calendars under the same id; never count it against itself.
            var clashes = CallSlots.Clashes(blocks, start, end, eventId);

            var problems = missing.Select(who => "the call is no longer in the " + who + "'s calendar (deleted or declined)")
                .Concat(clashes.Select(c => "it overlaps '" + c.Title + "' in the " + c.Calendar + "'s calendar, " + CallSlots.Show(c.Start, c.End - c.Start)))
                .ToList();

            string line;
            if (problems.Count == 0) line = "All good: " + CallSlots.Show(start, length) + " is in both calendars and nothing overlaps it.";
            else
            {
                var others = blocks.Where(b => b.EventId != eventId).ToList();
                var next = CallSlots.FirstFree(others, end, 3, length);
                line = "Problem with the review call for " + company + " (" + CallSlots.Show(start, length) + "): " + string.Join("; ", problems) + "."
                     + (next == null ? " No free time for both in the next 3 working days." : " Next time free for both: " + CallSlots.Show(next.Value, length) + ".");
                if (sendEmail)
                {
                    ReviewCalendar.SendHtml(gmail, am, "Review call for " + company + ": please rebook",
                        "<p>The review call for <b>" + WebUtility.HtmlEncode(company) + "</b> (" + CallSlots.Show(start, length) + ") needs your attention:</p><ul>" +
                        string.Concat(problems.Select(p => "<li>" + WebUtility.HtmlEncode(p) + "</li>")) +
                        "</ul><p>" + (next == null ? "There is no time free for both in the next 3 working days." : "The next time free for both is <b>" + CallSlots.Show(next.Value, length) + "</b>.") +
                        " Please agree a new time with the director and update the invite.</p><p><i>Sent by the review robot. Demo, synthetic data.</i></p>");
                    line += " Account manager emailed.";
                }
            }

            PipelineSteps.Write("output/account_risk/review_call_check.json", new
            {
                checkedAt = DateTimeOffset.Now.ToOffset(CallSlots.Jakarta).ToString("o"), call = CallSlots.Show(start, length), eventId,
                missingFrom = missing,
                clashes = clashes.Select(c => new { c.Calendar, c.Title, start = c.Start.ToString("o"), end = c.End.ToString("o") }),
                emailed = sendEmail && problems.Count > 0
            });
            Log(line);
            return line;
        }
    }
}
