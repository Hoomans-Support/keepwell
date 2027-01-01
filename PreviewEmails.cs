using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Writes what the review emails look like as HTML files, with demo values. Sends nothing, touches no tenant.
    // Also checks that the Keepwell layout keeps every word of each body.
    public class PreviewEmails : CodedWorkflow
    {
        [Workflow]
        public string Execute(string outDir = "output/_test/emails")
        {
            outDir = string.IsNullOrEmpty(outDir) ? "output/_test/emails" : outDir;
            var dir = Path.IsPathRooted(outDir) ? outDir : PipelineSteps.Resolve(outDir);
            Directory.CreateDirectory(dir);
            var call = "Mon 23 Nov, 10:30–11:00 WIB, invite sent to the account manager and the director (Google Meet).";
            var mails = new (string File, string Subject, string Body)[]
            {
                ("1_ask.html", "Account review: PT Bumi Raya Mining (ENT-2047)",
                    ReviewEmails.AskForAnswers("Rizky Pratama", "PT Bumi Raya Mining", "ENT-2047", "Quarterly review 2026-Q4", true, "account_review_ENT-2047_account-manager.html", null)),
                ("2_reminder.html", "Reminder, account review: PT Bumi Raya Mining (ENT-2047)",
                    ReviewEmails.AskForAnswers("Rizky Pratama", "PT Bumi Raya Mining", "ENT-2047", "Quarterly review 2026-Q4", false, "account_review_ENT-2047_account-manager.html", null)),
                ("3_director_no_answers.html", "No review answers for PT Bumi Raya Mining after 2 emails",
                    ReviewEmails.DirectorNoAnswers("PT Bumi Raya Mining", "ENT-2047", "Rizky Pratama", 2)),
                ("4_review_retention.html", "Review call brief: PT Pelita Niaga Digital, retention case",
                    ReviewEmails.ReviewReady("Dewi Lestari", "PT Pelita Niaga Digital", "ENT-2041", "Complaint SD-58733", "Retention case",
                        "Up from No action in 2026-Q3 to Retention case.", call)),
                ("5_review_checkin.html", "Review call brief: PT Garuda Prima Logistics, check-in call",
                    ReviewEmails.ReviewReady("Rizky Pratama", "PT Garuda Prima Logistics", "ENT-2043", "Quarterly review 2026-Q4", "Check-in call",
                        "Same tier as 2026-Q3.", call)),
                ("5b_digest.html", "2026-Q4 review: 3 review calls booked",
                    ReviewEmails.Digest("Quarterly review 2026-Q4", new System.Collections.Generic.List<ReviewDigest.Entry> {
                        new ReviewDigest.Entry { Account = "ENT-2041", Company = "PT Pelita Niaga Digital", Kind = "call", Tier = "Retention case", Manager = "Dewi Lestari", Call = "Wed 18 Nov, 09:00", CallLink = "https://www.google.com/calendar/event?eid=preview" },
                        new ReviewDigest.Entry { Account = "ENT-2044", Company = "PT Sinar Bahari Shipping", Kind = "call", Tier = "Retention case", Manager = "Dewi Lestari", Call = "Thu 19 Nov, 09:00", CallLink = "https://www.google.com/calendar/event?eid=preview" },
                        new ReviewDigest.Entry { Account = "ENT-2043", Company = "PT Garuda Prima Logistics", Kind = "call", Tier = "Check-in call", Manager = "Rizky Pratama", Call = "Wed 18 Nov, 10:30", CallLink = "https://www.google.com/calendar/event?eid=preview" },
                        new ReviewDigest.Entry { Account = "ENT-2048", Company = "PT Angkasa Edu Group", Kind = "person", Note = "Not in Arunika Accounts (no contract date)" },
                        new ReviewDigest.Entry { Account = "ENT-2042", Company = "PT Tirta Kencana Beverages", Kind = "noaction" },
                        new ReviewDigest.Entry { Account = "ENT-2046", Company = "PT Mutiara Retail Nusantara", Kind = "noaction" } })),
                // The scheduling emails are built in ScheduleReviewCall / CheckReviewCall; this is a copy of one, for the look only.
                ("6_pick_a_time.html", "Review call for PT Delta Fintech Indonesia: please pick a time",
                    "<p>The review call for <b>PT Delta Fintech Indonesia</b> (ENT-2049) needs to happen soon, but there is no half hour free for both of you in the next 3 working days: the director is out of office until Thu 26 Nov.</p><p>Please agree a time between you (or move something), and send the invite. The director has the brief for the call.</p><p><i>Sent by the review robot. Demo, synthetic data.</i></p>"),
            };
            var index = "<!doctype html><meta charset=utf-8><title>Email previews</title><body style=\"margin:0;font-family:Arial\">";
            foreach (var (file, subject, body) in mails)
            {
                var html = EmailLayout.Wrap(subject, body);
                // Every word of the body must survive the layout.
                string Words(string h) => Regex.Replace(System.Net.WebUtility.HtmlDecode(Regex.Replace(h, "<[^>]+>", " ")), @"\s+", " ").Trim();
                var lost = Words(body).Split(' ').Where(w => !Words(html).Contains(w)).Distinct().ToList();
                if (lost.Count > 0) throw new InvalidOperationException(file + " lost words in the layout: " + string.Join(", ", lost));
                if (EmailLayout.Wrap(subject, html) != html) throw new InvalidOperationException(file + " was wrapped twice");
                File.WriteAllText(Path.Combine(dir, file), "<!doctype html><html><head><meta charset=\"utf-8\"><title>" + subject + "</title></head><body style=\"margin:0\">" + html + "</body></html>");
                index += "<div style=\"padding:12px 20px;background:#222;color:#fff;font:13px Arial\">Subject: " + System.Net.WebUtility.HtmlEncode(subject) + "</div>" + html;
            }
            File.WriteAllText(Path.Combine(dir, "all.html"), index + "</body>");
            return mails.Length + " email previews written to " + dir + "; every body kept all its words.";
        }
    }
}
