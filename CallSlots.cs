using System;
using System.Collections.Generic;
using System.Linq;

namespace researchcopilot
{
    // One calendar entry as the robot sees it: when, what, and whether it blocks time ("Show as: busy").
    public class CalendarBlock
    {
        public string Calendar { get; set; }
        public string Title { get; set; }
        public DateTimeOffset Start { get; set; }
        public DateTimeOffset End { get; set; }
        // Google's "transparent" (Show as: free), e.g. most all-day reminders: does not block the slot.
        public bool Free { get; set; }
        public string EventId { get; set; }
        // Google's "Out of office" entry (it also blocks the time).
        public bool OutOfOffice { get; set; }
    }

    // Finding a time for the review call without asking anyone to click accept or decline: the robot reads the
    // account manager's and the director's calendars and takes the first half hour that is free for both, in working
    // hours on working days. The day before, it looks again for anything that now overlaps the call.
    // Plain logic, no Google calls, so it is tested without a connection (TestCallSlots).
    public static class CallSlots
    {
        public static readonly TimeSpan Jakarta = TimeSpan.FromHours(7);

        // The first free slot of `length` starting at or after `from`, within `workingDays` working days
        // (Monday to Friday), between startHour and endHour local time, skipping the lunch hour. Null if none.
        public static DateTimeOffset? FirstFree(IEnumerable<CalendarBlock> blocks, DateTimeOffset from, int workingDays, TimeSpan length,
            int startHour = 9, int endHour = 17, int stepMinutes = 30, bool skipLunch = true, Func<DateTimeOffset, DateTimeOffset, bool> accept = null)
        {
            var busy = Busy(blocks).ToList();
            var local = from.ToOffset(Jakarta);
            var day = new DateTimeOffset(local.Year, local.Month, local.Day, 0, 0, 0, Jakarta);
            var counted = 0;
            for (var guard = 0; counted < workingDays && guard < 60; guard++, day = day.AddDays(1))
            {
                if (day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday) continue;
                counted++;
                for (var start = day.AddHours(startHour); start.Add(length) <= day.AddHours(endHour); start = start.AddMinutes(stepMinutes))
                {
                    if (start < from) continue;
                    var end = start.Add(length);
                    if (skipLunch && start < day.AddHours(13) && day.AddHours(12) < end) continue;
                    if (!busy.Any(b => Overlaps(b, start, end)) && (accept == null || accept(start, end))) return start;
                }
            }
            return null;
        }

        // ---- Spacing the review calls (added 15 Nov) ----
        // The first full run booked all 7 review calls back to back on one Monday. Rule: the director has at most
        // maxPerDay review calls a day, at least `buffer` apart. The review calls already booked are read from the
        // director's calendar itself (events the robot titled "Retention review: ..."), so the rule holds inside one run
        // and across separate queue jobs, and a call someone deleted or moved by hand is seen as it really is.
        public const string ReviewCallTitle = "Retention review: ";
        // The spacing settings ScheduleReviewCall uses (change them here).
        public const int MaxReviewCallsPerDay = 2;
        public const int ReviewCallBufferMinutes = 60;
        // When spacing pushes a call past the normal window: look this many working days further (3 → 5).
        public const int WidenByWorkingDays = 2;

        public static bool IsReviewCall(CalendarBlock b) =>
            b != null && !b.Free && (b.Title ?? "").StartsWith(ReviewCallTitle.Trim(), StringComparison.OrdinalIgnoreCase);

        // How the slot was found: "spaced" (within the normal window), "widened" (spacing needed more working days),
        // "relaxed" (no spaced slot even in the wider window, so the old first-free rule inside the normal window), "none".
        public class SpacedSlot
        {
            public DateTimeOffset? Start { get; set; }
            public string How { get; set; } = "none";
            public int WorkingDays { get; set; }
            public int ReviewCallsSeen { get; set; }
        }

        // The first slot free for both that also keeps the director's review calls spaced out. Tries the normal window,
        // then widens it to widenTo working days, then falls back to the unspaced first free slot in the normal window,
        // so the rule never costs a call that the old rule would have booked. Null Start means nobody is free at all.
        public static SpacedSlot FirstFreeSpaced(IEnumerable<CalendarBlock> blocks, DateTimeOffset from, int workingDays, TimeSpan length,
            int maxPerDay = 2, TimeSpan? buffer = null, int widenTo = 5, string director = "director")
        {
            var all = (blocks ?? Enumerable.Empty<CalendarBlock>()).ToList();
            var gap = buffer ?? TimeSpan.FromMinutes(60);
            var reviews = all.Where(b => b.Calendar == director && IsReviewCall(b)).ToList();
            bool Spaced(DateTimeOffset start, DateTimeOffset end)
            {
                var day = start.ToOffset(Jakarta).Date;
                if (maxPerDay > 0 && reviews.Count(r => r.Start.ToOffset(Jakarta).Date == day) >= maxPerDay) return false;
                return reviews.All(r => r.End.Add(gap) <= start || end.Add(gap) <= r.Start);
            }
            var result = new SpacedSlot { ReviewCallsSeen = reviews.Count };
            var s = FirstFree(all, from, workingDays, length, accept: Spaced);
            if (s != null) { result.Start = s; result.How = "spaced"; result.WorkingDays = workingDays; return result; }
            if (widenTo > workingDays)
            {
                s = FirstFree(all, from, widenTo, length, accept: Spaced);
                if (s != null) { result.Start = s; result.How = "widened"; result.WorkingDays = widenTo; return result; }
            }
            s = FirstFree(all, from, workingDays, length);
            if (s != null) { result.Start = s; result.How = "relaxed"; result.WorkingDays = workingDays; }
            return result;
        }

        // When no slot fits: why, per calendar, in plain words ("the director is out of office Mon 16 Nov to Wed 18 Nov",
        // "the account manager has no free half hour"), so the email can say who to talk to.
        public static List<string> WhyNoSlot(IEnumerable<CalendarBlock> blocks, DateTimeOffset from, int workingDays, TimeSpan length)
        {
            var reasons = new List<string>();
            foreach (var who in blocks.Select(b => b.Calendar).Distinct())
            {
                var mine = blocks.Where(b => b.Calendar == who).ToList();
                var ooo = mine.Where(b => b.OutOfOffice && !b.Free).OrderBy(b => b.Start).ToList();
                if (ooo.Count > 0)
                {
                    var first = ooo.First().Start.ToOffset(Jakarta); var last = ooo.Max(b => b.End).ToOffset(Jakarta).AddMinutes(-1);
                    reasons.Add("the " + who + " is out of office " + first.ToString("ddd d MMM", System.Globalization.CultureInfo.InvariantCulture) +
                        (last.Date > first.Date ? " to " + last.ToString("ddd d MMM", System.Globalization.CultureInfo.InvariantCulture) : ""));
                }
                else if (FirstFree(mine, from, workingDays, length) == null) reasons.Add("the " + who + " has no free half hour");
            }
            if (reasons.Count == 0) reasons.Add("their free times never line up");
            return reasons;
        }

        // An all-day entry whose title says the person is away ("Out of office", "OOO", "On leave", "Cuti"). Personal
        // Gmail has no out-of-office type, so this is how people mark it; Google shows such entries as free.
        public static bool AwayAllDay(CalendarBlock b) =>
            b.Start.TimeOfDay == TimeSpan.Zero && b.End.TimeOfDay == TimeSpan.Zero && b.End > b.Start && AwayTitle.IsMatch(b.Title ?? "");

        static readonly System.Text.RegularExpressions.Regex AwayTitle = new System.Text.RegularExpressions.Regex(
            @"\b(out of (the )?office|ooo|on leave|annual leave|sick leave|leave|cuti)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        // Whose calendar no longer has the booked call (they deleted or declined it). Empty when no call id is known.
        public static List<string> MissingCall(IEnumerable<CalendarBlock> blocks, string eventId, IEnumerable<string> people) =>
            string.IsNullOrEmpty(eventId) ? new List<string>()
                : people.Where(who => !blocks.Any(b => b.Calendar == who && b.EventId == eventId)).ToList();

        // Anything that blocks time and overlaps [start, end), except the call itself.
        public static List<CalendarBlock> Clashes(IEnumerable<CalendarBlock> blocks, DateTimeOffset start, DateTimeOffset end, string ignoreEventId = null)
        {
            return Busy(blocks).Where(b => Overlaps(b, start, end) && (string.IsNullOrEmpty(ignoreEventId) || b.EventId != ignoreEventId)).ToList();
        }

        static IEnumerable<CalendarBlock> Busy(IEnumerable<CalendarBlock> blocks) => (blocks ?? Enumerable.Empty<CalendarBlock>()).Where(b => !b.Free && b.End > b.Start);

        static bool Overlaps(CalendarBlock b, DateTimeOffset start, DateTimeOffset end) => b.Start < end && start < b.End;

        // "Thu 26 Nov, 10:00–10:30 WIB"
        public static string Show(DateTimeOffset start, TimeSpan length)
        {
            var s = start.ToOffset(Jakarta);
            return s.ToString("ddd d MMM, HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "–" + s.Add(length).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " WIB";
        }
    }
}
