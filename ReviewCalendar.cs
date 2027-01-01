using System;
using System.Collections.Generic;
using System.Linq;
using UiPath.CodedWorkflows;
using UiPath.GSuite.Activities.Api;

namespace researchcopilot
{
    // The Google side of the review call: reads calendars and books the invite through the Integration Service Gmail
    // connection (the same one the 13 Nov spike proved). The robot's Google account is the account manager in the demo;
    // the director's calendar must be shared with it ("See all event details") so the robot can see their meetings.
    public static class ReviewCalendar
    {
        public const string ConnectionId = "b0fe05b4-d7ce-4b05-848f-f9857d3e7030"; // uipath-google-gmail, My Workspace
        public const string AccountManagerEmail = "account.manager@example.com";
        public const string DirectorEmail = "director@example.com";
        public const string Timezone = "Asia/Jakarta";
        public const string RecordPath = "output/account_risk/review_call.json";
        // What the last dry run or "no slot" run found (never a booking).
        public const string PlanPath = "output/account_risk/review_call_plan.json";

        public static (IGoogleCalendarService Calendar, IGmailService Gmail) Services(ICodedWorkflowsServiceContainer container)
        {
            var google = container.Resolve<IGoogleConnectionsService>();
            var connection = new GmailConnection(ConnectionId, container);
            return (google.Calendar(connection), google.Gmail(connection));
        }

        // Sends an HTML email. WithBody(text) resets the HTML flag, so the flag is set last; the plain
        // SendEmail(to, subject, body, ...) overload always sends plain text, which shows the tags in the inbox.
        // to and cc may hold several addresses separated by commas. Every body gets the Keepwell email layout (EmailLayout).
        // attachmentPath may hold several files separated by "|" (the director's digest attaches every brief).
        public static void SendHtml(IGmailService gmail, string to, string subject, string html, string cc = null, string attachmentPath = null)
        {
            var mail = new SendEmailRequest().WithSubject(subject).WithBody(EmailLayout.Wrap(subject, html));
            foreach (var t in to.Split(',').Select(a => a.Trim()).Where(a => a != "")) mail = mail.WithTo(t);
            foreach (var c in (cc ?? "").Split(',').Select(a => a.Trim()).Where(a => a != "")) mail = mail.WithCc(c);
            foreach (var a in (attachmentPath ?? "").Split('|').Select(a => a.Trim()).Where(a => a != "")) mail = mail.WithAttachment(a);
            mail.IsBodyHtml = true;
            gmail.SendEmail(mail);
        }

        // The calendar whose id is this address: the robot's own (primary) calendar, or one shared with it.
        public static ICalendar Find(IGoogleCalendarService service, string email)
        {
            var own = service.GetDefaultCalendar();
            if (own != null && string.Equals(own.Id, email, StringComparison.OrdinalIgnoreCase)) return own;
            var found = service.GetCalendars().FirstOrDefault(c => string.Equals(c.Id, email, StringComparison.OrdinalIgnoreCase));
            if (found != null) return found;
            throw new InvalidOperationException(email + "'s calendar is not shared with the robot's Google account. In " + email +
                "'s Google Calendar: Settings → the calendar → Share with specific people → add " + AccountManagerEmail +
                " with 'See all event details'; then open the share email in " + AccountManagerEmail + " and add the calendar.");
        }

        public static List<CalendarBlock> Blocks(IGoogleCalendarService service, ICalendar calendar, string who, DateTimeOffset from, DateTimeOffset to)
        {
            return service.GetEvents(from, to, calendar, 250, Timezone, null).Select(e => e.Item).Where(i => i != null).Select(i =>
            {
                var block = new CalendarBlock { Calendar = who, Title = i.Summary, EventId = i.Id, Start = Local(i.StartDateTime), End = Local(i.EndDateTime) };
                // Google's own "Out of office" type exists only in Workspace accounts; on personal Gmail people make an
                // all-day entry called "Out of office" (or OOO, on leave, cuti), which Google shows as free. Both count.
                block.OutOfOffice = string.Equals(i.Type, "outOfOffice", StringComparison.OrdinalIgnoreCase) || CallSlots.AwayAllDay(block);
                block.Free = string.Equals(i.Transparency, "transparent", StringComparison.OrdinalIgnoreCase) && !block.OutOfOffice;
                return block;
            }).ToList();
        }


        // Times come back in the requested time zone (Asia/Jakarta) unless marked UTC.
        static DateTimeOffset Local(DateTime t) =>
            t.Kind == DateTimeKind.Utc ? new DateTimeOffset(t).ToOffset(CallSlots.Jakarta) : new DateTimeOffset(DateTime.SpecifyKind(t, DateTimeKind.Unspecified), CallSlots.Jakarta);
    }
}
