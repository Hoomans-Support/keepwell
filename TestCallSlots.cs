using System;
using System.Collections.Generic;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The review call goes in the first half hour free for both the account manager and the director, in working
    // hours on working days, never over lunch; "free" entries (Show as: free) don't block it. The day before, anything
    // new that overlaps the call is caught, but the call itself is not counted as a clash.
    public class TestCallSlots : CodedWorkflow
    {
        static readonly TimeSpan W = CallSlots.Jakarta;
        static DateTimeOffset At(int day, int hour, int minute = 0) => new DateTimeOffset(2026, 11, day, hour, minute, 0, W);
        static CalendarBlock B(string who, int day, int h1, int m1, int h2, int m2, bool free = false, string id = null) =>
            new CalendarBlock { Calendar = who, Title = who + " meeting", Start = At(day, h1, m1), End = At(day, h2, m2), Free = free, EventId = id };

        [TestCase]
        public void Execute()
        {
            var half = TimeSpan.FromMinutes(30);

            // GIVEN Monday 23 Nov 2026: the account manager is busy 9:00–10:00, the director 10:00–11:30
            var blocks = new List<CalendarBlock> { B("am", 23, 9, 0, 10, 0), B("director", 23, 10, 0, 11, 30) };
            // THEN the call goes at 11:30, the first half hour free for both
            Same(CallSlots.FirstFree(blocks, At(23, 8), 5, half), At(23, 11, 30), "first slot free for both");

            // AND it never sits over lunch: with the morning full, it goes at 13:00, not 12:00
            var morning = new List<CalendarBlock> { B("am", 23, 9, 0, 12, 0) };
            Same(CallSlots.FirstFree(morning, At(23, 8), 5, half), At(23, 13, 0), "after lunch");

            // AND a "free" entry (an all-day reminder shown as free) does not block the slot
            var reminder = new List<CalendarBlock> { B("director", 23, 0, 0, 23, 59, free: true) };
            Same(CallSlots.FirstFree(reminder, At(23, 8), 5, half), At(23, 9, 0), "free entries ignored");

            // AND a full Friday moves the call to Monday, skipping the weekend
            var friday = new List<CalendarBlock> { B("director", 27, 9, 0, 17, 0) };
            Same(CallSlots.FirstFree(friday, At(27, 8), 5, half), At(30, 9, 0), "weekend skipped");

            // AND it never books in the past: asked at 14:10, the first slot is 14:30
            Same(CallSlots.FirstFree(new List<CalendarBlock>(), At(23, 14, 10), 5, half), At(23, 14, 30), "not in the past");

            // AND when nothing is free within the window, it says so instead of double-booking
            var full = new List<CalendarBlock>();
            for (var d = 23; d <= 27; d++) full.Add(B("director", d, 8, 0, 18, 0));
            testing.VerifyExpression(CallSlots.FirstFree(full, At(23, 8), 5, half) == null, "A fully booked week should give no slot");

            // AND when there is no slot it says why: the director out of office Mon to Wed, or the account manager fully booked
            var away = new List<CalendarBlock> { new CalendarBlock { Calendar = "director", Title = "Out of office", Start = At(23, 0), End = At(26, 0), OutOfOffice = true }, B("account manager", 23, 9, 0, 9, 30) };
            var whyAway = CallSlots.WhyNoSlot(away, At(23, 8), 3, half);
            testing.VerifyExpression(CallSlots.FirstFree(away, At(23, 8), 3, half) == null && whyAway.Count == 1 && whyAway[0] == "the director is out of office Mon 23 Nov to Wed 25 Nov",
                "Out of office Mon–Wed should give no slot in 3 working days, and say so; got " + string.Join(" | ", whyAway));
            var busyAm = new List<CalendarBlock>(); for (var d = 23; d <= 25; d++) busyAm.Add(B("account manager", d, 8, 0, 18, 0));
            var whyBusy = CallSlots.WhyNoSlot(busyAm, At(23, 8), 3, half);
            testing.VerifyExpression(whyBusy.Count == 1 && whyBusy[0] == "the account manager has no free half hour", "A fully booked account manager should be named; got " + string.Join(" | ", whyBusy));

            // AND an all-day "Out of office" (or OOO, Cuti) entry is an away day; an all-day reminder or a short "OOO sync" is not
            CalendarBlock Day(string title, int d1, int d2) => new CalendarBlock { Calendar = "director", Title = title, Start = At(d1, 0), End = At(d2, 0) };
            testing.VerifyExpression(CallSlots.AwayAllDay(Day("Out of office", 16, 19)) && CallSlots.AwayAllDay(Day("Cuti", 16, 17)) && CallSlots.AwayAllDay(Day("OOO - Bali", 16, 17)),
                "All-day 'Out of office', 'Cuti' and 'OOO - Bali' should be away days");
            testing.VerifyExpression(!CallSlots.AwayAllDay(Day("Mum's birthday", 16, 17)) && !CallSlots.AwayAllDay(B("director", 16, 9, 0, 10, 0)) && !CallSlots.AwayAllDay(Day("Leaver lunch planning", 16, 17)),
                "A birthday, a timed meeting and 'Leaver lunch planning' are not away days");

            // AND the day before: a meeting added over the call is a clash; the call itself is not
            var call = B("am", 26, 10, 0, 10, 30, id: "call-1");
            var later = new List<CalendarBlock> { call, B("director", 26, 10, 15, 11, 0, id: "budget") };
            var clashes = CallSlots.Clashes(later, call.Start, call.End, "call-1");
            testing.VerifyExpression(clashes.Count == 1 && clashes[0].EventId == "budget", "The director's new 10:15 meeting should be the one clash; got " + clashes.Count);
            testing.VerifyExpression(CallSlots.Clashes(new List<CalendarBlock> { call }, call.Start, call.End, "call-1").Count == 0, "The call alone is no clash");
            // AND a call the director deleted or declined is caught: it is still in the account manager's calendar only
            var both = new[] { "am", "director" };
            var onlyAm = new List<CalendarBlock> { call, B("director", 26, 15, 0, 15, 30, id: "other") };
            var gone = CallSlots.MissingCall(onlyAm, "call-1", both);
            testing.VerifyExpression(gone.Count == 1 && gone[0] == "director", "The director's missing copy should be caught; got " + string.Join(",", gone));
            var intact = new List<CalendarBlock> { call, B("director", 26, 10, 0, 10, 30, id: "call-1") };
            testing.VerifyExpression(CallSlots.MissingCall(intact, "call-1", both).Count == 0, "A call in both calendars is not missing");
            testing.VerifyExpression(CallSlots.Show(At(26, 10), half) == "Thu 26 Nov, 10:00–10:30 WIB", "Shown as " + CallSlots.Show(At(26, 10), half));

            Spacing(half);
        }

        // Spacing (15 Nov): the director gets at most 2 review calls a day, at least 60 minutes apart. The robot learns which
        // calls are already booked from the director's calendar, so each queue job sees what the jobs before it booked.
        void Spacing(TimeSpan half)
        {
            // GIVEN the demo's 7 accounts that need a call, each prepared by its own queue job on Monday 23 Nov 08:00,
            // with empty calendars; each job books into both calendars, and the next job reads them again
            var accounts = new[] { "ENT-2041", "ENT-2043", "ENT-2044", "ENT-2045", "ENT-2047", "ENT-2049", "ENT-2051" };
            var calendars = new List<CalendarBlock>();
            var booked = new List<(string Account, DateTimeOffset Start, string How)>();
            foreach (var a in accounts)
            {
                var s = CallSlots.FirstFreeSpaced(calendars, At(23, 8), 3, half);
                testing.VerifyExpression(s.Start != null, a + " should get a slot");
                if (s.Start == null) return;
                booked.Add((a, s.Start.Value, s.How));
                foreach (var who in new[] { "account manager", "director" })
                    calendars.Add(new CalendarBlock { Calendar = who, Title = CallSlots.ReviewCallTitle + "PT Demo (" + a + ")", Start = s.Start.Value, End = s.Start.Value.Add(half), EventId = "call-" + a });
            }
            foreach (var b in booked) Log("Spaced demo schedule: " + b.Account + " " + CallSlots.Show(b.Start, half) + " (" + b.How + ")");

            // THEN no day has more than 2, they are at least 60 minutes apart, and the 7 spread over Mon–Thu as 2+2+2+1
            var perDay = booked.GroupBy(b => b.Start.Date).Select(g => g.Count()).ToList();
            testing.VerifyExpression(perDay.SequenceEqual(new[] { 2, 2, 2, 1 }), "Expected 2+2+2+1 over four days; got " + string.Join("+", perDay));
            var ordered = booked.OrderBy(b => b.Start).ToList();
            var tightest = ordered.Zip(ordered.Skip(1), (x, y) => y.Start.Date == x.Start.Date ? (y.Start - x.Start.Add(half)).TotalMinutes : 9999).Min();
            testing.VerifyExpression(tightest >= 60, "Calls on the same day should be at least 60 minutes apart; tightest gap " + tightest + " min");
            Same(booked[0].Start, At(23, 9, 0), "first call"); Same(booked[1].Start, At(23, 10, 30), "second call, an hour after the first ends");
            Same(booked[6].Start, At(26, 9, 0), "seventh call on Thursday");
            // AND only the 7th needed the wider window (3 working days hold 6 calls at 2 a day)
            testing.VerifyExpression(booked.Take(6).All(b => b.How == "spaced") && booked[6].How == "widened", "Only the 7th should widen the window; got " + string.Join(",", booked.Select(b => b.How)));

            // AND a review call booked by an earlier job today counts towards today's limit, even though it is already over
            var earlier = new List<CalendarBlock> {
                new CalendarBlock { Calendar = "director", Title = "Retention review: PT A (ENT-1)", Start = At(23, 9), End = At(23, 9, 30) },
                new CalendarBlock { Calendar = "director", Title = "retention review: PT B (ENT-2)", Start = At(23, 10, 30), End = At(23, 11) } };
            Same(CallSlots.FirstFreeSpaced(earlier, At(23, 12), 3, half).Start, At(24, 9, 0), "two review calls today already, so tomorrow");

            // AND the director's ordinary meetings still block time but do not count as review calls
            var meetings = new List<CalendarBlock> { B("director", 23, 9, 0, 10, 0), B("director", 23, 11, 0, 12, 0) };
            Same(CallSlots.FirstFreeSpaced(meetings, At(23, 8), 3, half).Start, At(23, 10, 0), "ordinary meetings are not review calls");

            // AND a different limit and buffer can be set: 1 a day pushes the second call to Tuesday; 30 minutes buffer allows 10:00
            var one = new List<CalendarBlock> { new CalendarBlock { Calendar = "director", Title = "Retention review: PT A (ENT-1)", Start = At(23, 9), End = At(23, 9, 30) } };
            Same(CallSlots.FirstFreeSpaced(one, At(23, 8), 3, half, maxPerDay: 1).Start, At(24, 9, 0), "one a day");
            Same(CallSlots.FirstFreeSpaced(one, At(23, 8), 3, half, buffer: TimeSpan.FromMinutes(30)).Start, At(23, 10, 0), "30-minute buffer");

            // AND if the calls cannot be spaced even over 5 working days, the old rule still books the first time free for both
            var tight = new List<CalendarBlock> {
                new CalendarBlock { Calendar = "director", Title = "Retention review: PT A (ENT-1)", Start = At(23, 9), End = At(23, 9, 30) },
                new CalendarBlock { Calendar = "director", Title = "Retention review: PT B (ENT-2)", Start = At(23, 10, 30), End = At(23, 11) },
                B("director", 23, 11, 0, 17, 0) };
            for (var d = 24; d <= 30; d++) tight.Add(B("director", d, 8, 0, 18, 0));
            var relaxed = CallSlots.FirstFreeSpaced(tight, At(23, 8), 3, half);
            testing.VerifyExpression(relaxed.Start == At(23, 9, 30) && relaxed.How == "relaxed", "Expected the relaxed 9:30 slot; got " + relaxed.Start + " " + relaxed.How);

            // AND nobody free at all still gives no slot (so the robot emails both, as before)
            var away = new List<CalendarBlock>(); for (var d = 23; d <= 30; d++) away.Add(B("account manager", d, 8, 0, 18, 0));
            var none = CallSlots.FirstFreeSpaced(away, At(23, 8), 3, half);
            testing.VerifyExpression(none.Start == null && none.How == "none", "A fully booked account manager should give no slot; got " + none.Start);
        }

        void Same(DateTimeOffset? got, DateTimeOffset want, string what) =>
            testing.VerifyExpression(got == want, what + ": expected " + want.ToString("ddd d MMM HH:mm") + ", got " + (got?.ToString("ddd d MMM HH:mm") ?? "none"));
    }
}
