using System;
using System.Collections.Generic;
using System.Linq;
using UiPath.CodedWorkflows;
using UiPath.GSuite.Activities.Api;

namespace researchcopilot
{
    // Books the review call where it fits: reads the account manager's and the director's calendars for the next
    // working days, takes the first half hour free for both (working hours, no lunch, the director's review calls spaced
    // out), and sends the invite. book = false (the default) only reports the slot it would take; book = true creates it.
    // If nobody's free (out of office, fully booked), with book = true it emails both people to pick a time, saying why.
    // Writes output/account_risk/review_call.json (what it saw and what it booked) for CheckReviewCall.
    // The logic lives in ReviewCallBooking.Schedule (plain C#) so PrepareAccountReview can call it directly: since 15 Nov the
    // CLI build no longer generates the workflows.ScheduleReviewCall wrapper, and a direct call needs no generated code.
    public class ScheduleReviewCall : CodedWorkflow
    {
        [Workflow]
        public string Execute(string accountId = "ENT-2041", string accountManagerEmail = "",
            string directorEmail = "", int withinWorkingDays = 3, int minutes = 30, bool book = false)
        {
            var (calendar, gmail) = ReviewCalendar.Services(serviceContainer);
            return ReviewCallBooking.Schedule(calendar, gmail, s => Log(s), accountId, accountManagerEmail, directorEmail, withinWorkingDays, minutes, book);
        }
    }

    public static class ReviewCallBooking
    {
        // Empty email arguments mean the demo addresses in ReviewCalendar.
        public static string Schedule(IGoogleCalendarService calendar, IGmailService gmail, Action<string> Log, string accountId = "ENT-2041",
            string accountManagerEmail = "", string directorEmail = "", int withinWorkingDays = 3, int minutes = 30, bool book = false,
            IList<string> prepare = null, Func<string, string, DateTimeOffset, string> makeNotes = null)
        {
            // Spacing (added 15 Nov): at most CallSlots.MaxReviewCallsPerDay review calls a day for the director,
            // CallSlots.ReviewCallBufferMinutes apart, read from the "Retention review: ..." events already in the director's
            // calendar. If that pushes the call past withinWorkingDays, the window widens by CallSlots.WidenByWorkingDays;
            // if even that fails, the old first-free rule applies. (Settings live in CallSlots, not as extra workflow
            // arguments: with extra arguments the generated `workflows.ScheduleReviewCall(...)` wrapper disappeared.)
            var maxCallsPerDay = CallSlots.MaxReviewCallsPerDay;
            var bufferMinutes = CallSlots.ReviewCallBufferMinutes;
            var widenToWorkingDays = withinWorkingDays + CallSlots.WidenByWorkingDays;
            accountId = string.IsNullOrEmpty(accountId) ? "ENT-2041" : accountId;
            accountManagerEmail = string.IsNullOrEmpty(accountManagerEmail) ? ReviewCalendar.AccountManagerEmail : accountManagerEmail;
            directorEmail = string.IsNullOrEmpty(directorEmail) ? ReviewCalendar.DirectorEmail : directorEmail;
            if (withinWorkingDays <= 0) withinWorkingDays = 3;
            if (minutes <= 0) minutes = 30;

            var systems = System.IO.File.Exists(PipelineSteps.Resolve(SystemsReading.Path)) ? SystemsReading.Path : DemoBriefs.SystemsData;
            var company = MockSystemsData.Crm(systems, accountId)?.Company ?? accountId;
            var length = TimeSpan.FromMinutes(minutes);

            // From the next half hour, over the window plus a weekend's margin.
            var now = DateTimeOffset.Now.ToOffset(CallSlots.Jakarta);
            var from = now.AddMinutes(30 - now.Minute % 30).AddSeconds(-now.Second);
            var to = from.AddDays(366);
            // From the start of today, so a review call booked earlier today still counts towards today's limit.
            var dayStart = new DateTimeOffset(from.Year, from.Month, from.Day, 0, 0, 0, CallSlots.Jakarta);
            var blocks = ReviewCalendar.Blocks(calendar, ReviewCalendar.Find(calendar, accountManagerEmail), "account manager", dayStart, to)
                .Concat(ReviewCalendar.Blocks(calendar, ReviewCalendar.Find(calendar, directorEmail), "director", dayStart, to)).ToList();
            var existing = blocks.Where(b => (b.Title ?? "").StartsWith(CallSlots.ReviewCallTitle, StringComparison.OrdinalIgnoreCase) &&
                b.Start > now && (b.Title ?? "").IndexOf("(" + accountId + ")", StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(b => b.Start).FirstOrDefault();
            if (existing != null)
            {
                ReviewCalls.Add(accountId, existing.Start, existing.End);
                var already = "Skipped booking for " + accountId + ": a future review call already exists on " + CallSlots.Show(existing.Start, existing.End - existing.Start) + ".";
                Log(already);
                return already;
            }
            var spaced = CallSlots.FirstFreeSpaced(blocks, from, withinWorkingDays, length, maxCallsPerDay, TimeSpan.FromMinutes(bufferMinutes), widenToWorkingDays);
            var slot = spaced.Start;
            var spacingNote =
                spaced.How == "widened" ? " (more than " + withinWorkingDays + " working days out, so the director has at most " + maxCallsPerDay + " review calls a day)" :
                spaced.How == "relaxed" ? " (the director's review calls could not be spaced out in " + widenToWorkingDays + " working days, so the first time free for both)" : "";

            string eventId = null, line;
            List<string> why = null;
            var emailed = false;
            if (slot == null)
            {
                why = CallSlots.WhyNoSlot(blocks, from, withinWorkingDays, length);
                line = "No half hour is free for both in the next " + withinWorkingDays + " working days: " + string.Join("; ", why) + ".";
                if (book)
                {
                    ReviewCalendar.SendHtml(gmail, accountManagerEmail + "," + directorEmail, "Review call for " + company + ": please pick a time",
                        "<p>The review call for <b>" + System.Net.WebUtility.HtmlEncode(company) + "</b> (" + accountId + ") needs to happen soon, but there is no half hour free for both of you in the next " +
                        withinWorkingDays + " working days: " + System.Net.WebUtility.HtmlEncode(string.Join("; ", why)) + ".</p><p>Please agree a time between you (or move something), and send the invite. The director has the brief for the call.</p>" +
                        "<p><i>Sent by the review robot. Demo, synthetic data.</i></p>");
                    emailed = true;
                    line += " Emailed both to pick a time.";
                }
                else line += " With book:=true the robot would email both to pick a time.";
            }
            else if (!book) line = "Would book " + CallSlots.Show(slot.Value, length) + spacingNote + " (free for both; " + blocks.Count(b => !b.Free) + " busy entries checked, " +
                spaced.ReviewCallsSeen + " review call(s) already in the director's calendar). Run with book:=true to send the invite.";
            else
            {
                // Idea 1: the call's notes doc, made before the invite so its link goes in the description. A Docs or
                // Drive failure never stops the booking: the call is then booked without a notes doc.
                string notes = null;
                if (makeNotes != null)
                    try { notes = makeNotes(company, accountId, slot.Value); }
                    catch (Exception ex) { Log("Call notes doc not created (the call is booked without one): " + ex.Message); }
                var item = new CreateCalendarItem()
                    .WithTitle(CallSlots.ReviewCallTitle + company + " (" + accountId + ")")
                    .WithStartDate(slot.Value).WithEndDate(slot.Value.Add(length)).WithTimezone(ReviewCalendar.Timezone)
                    .AddRequiredAttendees(new[] { accountManagerEmail, directorEmail }.Distinct().ToArray())
                    .NewDescription("Account Risk Review: the director and the account manager decide in this call."
                        + (prepare != null && prepare.Count > 0 ? "\n\nAccount manager, before the call please:\n" + string.Join("\n", prepare.Select((p, n) => (n + 1) + ". " + p)) : "")
                        + (notes != null ? "\n\nCall notes (director: type freely during or after the call; the robot drafts the outcome form from them): " + notes : "")
                        + "\n\nThe director has the brief for the call. Time picked by the review robot as the first half hour free in both calendars. Demo, synthetic data.")
                    .WithConferenceData(true);
                var own = calendar.GetDefaultCalendar();
                var created = calendar.CreateEvent(own, item);
                eventId = created?.Id;
                if (eventId != null) ReviewCalls.Add(accountId, slot.Value, slot.Value.Add(length), ReviewCalls.EventLink(created, own?.Id), notes);
                line = "Booked " + CallSlots.Show(slot.Value, length) + spacingNote + " for " + company + "; invite sent to " + accountManagerEmail + " and " + directorEmail + ".";
            }

            // Only a booking replaces the booked-call record CheckReviewCall reads; a dry run or a "no slot" run writes the plan
            // file, so it never wipes out a call that is already booked.
            PipelineSteps.Write(eventId != null ? ReviewCalendar.RecordPath : ReviewCalendar.PlanPath, new
            {
                accountId, company, accountManagerEmail, directorEmail, minutes,
                start = slot?.ToString("o"), end = slot?.Add(length).ToString("o"), shown = slot == null ? null : CallSlots.Show(slot.Value, length),
                booked = eventId != null, eventId, checkedAt = now.ToString("o"), noSlotBecause = why, emailedToPickATime = emailed,
                spacing = new { maxCallsPerDay, bufferMinutes, withinWorkingDays, widenToWorkingDays, how = spaced.How, searchedWorkingDays = spaced.WorkingDays,
                    reviewCallsSeen = blocks.Where(b => b.Calendar == "director" && CallSlots.IsReviewCall(b)).OrderBy(b => b.Start).Select(b => new { b.Title, start = b.Start.ToString("o") }) },
                busySeen = blocks.Where(b => !b.Free).OrderBy(b => b.Start).Select(b => new { b.Calendar, b.Title, start = b.Start.ToString("o"), end = b.End.ToString("o") }),
                // Everything read, including entries shown as free, so a surprising result can be checked.
                allSeen = blocks.OrderBy(b => b.Start).Select(b => new { b.Calendar, b.Title, start = b.Start.ToString("o"), end = b.End.ToString("o"), b.Free, b.OutOfOffice })
            });
            Log(line);
            return line;
        }
    }
}
