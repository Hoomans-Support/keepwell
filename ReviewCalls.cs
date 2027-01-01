using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace researchcopilot
{
    // Every review call the robot booked or found, per account, so the dashboard can say "you have a call about X at 09:00".
    // ScheduleReviewCall adds to output/account_risk/review_calls.json when it books a call (or finds one already booked).
    // Load also reads the review calls the robot saw in the calendars when it last booked (review_call.json), so calls
    // booked before this file existed still show. Times are Jakarta time.
    public static class ReviewCalls
    {
        public const string Path = "output/account_risk/review_calls.json";

        public class Call
        {
            public string AccountId { get; set; }
            public DateTimeOffset Start { get; set; }
            public DateTimeOffset End { get; set; }
            // The event's Google Calendar page (it has the "Join with Google Meet" button); null for calls found, not booked.
            public string Link { get; set; }
            // The call's "Call notes" Google Doc (idea 1, 18 Nov); null when none was made.
            public string Notes { get; set; }
        }

        // The Google Calendar page of a created event. UiPath's Google connector creates the Meet but does not hand back
        // its join link, so the robot links the event page instead: the event's own link (WebLink on the connector's
        // GSuiteEventItem, checked against real events 17 Nov), otherwise the page Google builds from the event id and
        // the calendar id (base64 of "eventId calendarId", with "@gmail.com" shortened to "@m" as Google does).
        public static string EventLink(object ev, string calendarId)
        {
            if (ev == null) return null;
            foreach (var name in new[] { "WebLink", "HtmlLink" })
                if (ev.GetType().GetProperty(name)?.GetValue(ev) is string own && own.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return own;
            var id = ev.GetType().GetProperty("Id")?.GetValue(ev) as string;
            return EventLinkFromIds(id, calendarId);
        }

        public static string EventLinkFromIds(string eventId, string calendarId)
        {
            if (string.IsNullOrEmpty(eventId) || string.IsNullOrEmpty(calendarId)) return null;
            var cal = calendarId.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) ? calendarId.Substring(0, calendarId.Length - "gmail.com".Length) + "m" : calendarId;
            var eid = Convert.ToBase64String(Encoding.UTF8.GetBytes(eventId + " " + cal)).TrimEnd('=');
            return "https://www.google.com/calendar/event?eid=" + Uri.EscapeDataString(eid);
        }

        static readonly Regex IdInTitle = new Regex(@"\((ENT-\d+)\)\s*$");

        public static void Add(string accountId, DateTimeOffset start, DateTimeOffset end, string link = null, string notes = null)
        {
            var all = Stored();
            var old = all.FirstOrDefault(c => c.AccountId == accountId && c.Start == start);
            all.RemoveAll(c => c.AccountId == accountId && c.Start == start);
            all.Add(new Call { AccountId = accountId, Start = start, End = end, Link = link ?? old?.Link, Notes = notes ?? old?.Notes });
            PipelineSteps.Write(Path, all.OrderBy(c => c.Start).Select(c => new { accountId = c.AccountId, start = c.Start.ToString("o"), end = c.End.ToString("o"), link = c.Link, notes = c.Notes }));
        }

        static List<Call> Stored()
        {
            var list = new List<Call>();
            var path = PipelineSteps.Resolve(Path);
            if (!File.Exists(path)) return list;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var e in doc.RootElement.EnumerateArray())
                    list.Add(new Call { AccountId = e.GetProperty("accountId").GetString(), Start = DateTimeOffset.Parse(e.GetProperty("start").GetString(), CultureInfo.InvariantCulture), End = DateTimeOffset.Parse(e.GetProperty("end").GetString(), CultureInfo.InvariantCulture),
                        Link = e.TryGetProperty("link", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null,
                        Notes = e.TryGetProperty("notes", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null });
            }
            catch (Exception) { }
            return list;
        }

        // The latest call per account: stored bookings, plus the booked call and the review calls seen in review_call.json.
        public static Dictionary<string, Call> Load()
        {
            var all = Stored();
            var rec = PipelineSteps.Resolve(ReviewCalendar.RecordPath);
            if (File.Exists(rec))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(rec));
                    var r = doc.RootElement;
                    if (r.TryGetProperty("booked", out var b) && b.ValueKind == JsonValueKind.True && r.TryGetProperty("start", out var s) && s.ValueKind == JsonValueKind.String)
                        all.Add(new Call { AccountId = r.GetProperty("accountId").GetString(), Start = DateTimeOffset.Parse(s.GetString(), CultureInfo.InvariantCulture), End = DateTimeOffset.Parse(r.GetProperty("end").GetString(), CultureInfo.InvariantCulture) });
                    if (r.TryGetProperty("busySeen", out var seen))
                        foreach (var e in seen.EnumerateArray())
                        {
                            var title = e.TryGetProperty("Title", out var t) ? t.GetString() ?? "" : "";
                            var cal = e.TryGetProperty("Calendar", out var c) ? c.GetString() : "";
                            var m = IdInTitle.Match(title);
                            if (cal != "director" || !title.StartsWith(CallSlots.ReviewCallTitle, StringComparison.OrdinalIgnoreCase) || !m.Success) continue;
                            all.Add(new Call { AccountId = m.Groups[1].Value, Start = DateTimeOffset.Parse(e.GetProperty("start").GetString(), CultureInfo.InvariantCulture), End = DateTimeOffset.Parse(e.GetProperty("end").GetString(), CultureInfo.InvariantCulture) });
                        }
                }
                catch (Exception) { }
            }
            // Latest call per account; a found copy of a booked call keeps the booking's link.
            return all.GroupBy(c => c.AccountId).ToDictionary(g => g.Key, g =>
            {
                var latest = g.OrderByDescending(c => c.Start).First();
                latest.Link ??= g.FirstOrDefault(c => c.Start == latest.Start && c.Link != null)?.Link;
                latest.Notes ??= g.FirstOrDefault(c => c.Start == latest.Start && c.Notes != null)?.Notes;
                return latest;
            });
        }
    }
}
