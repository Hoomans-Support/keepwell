using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace researchcopilot
{
    // The Keepwell look for every email the review robot sends (ReviewCalendar.SendHtml wraps each body in it).
    // Gmail keeps inline styles but not web fonts, <style> blocks are unreliable and inline SVG is dropped, so:
    // inline styles only, a table layout, fonts that fall back to Arial, and a text wordmark instead of the drawn mark.
    // Bodies stay simple HTML (<p>, <b>, <i>, <ul>, <li>); the layout styles those tags and moves the
    // "Sent by the review robot" line into the footer.
    public static class EmailLayout
    {
        const string Marker = "<!--keepwell-email-->";
        public const string Sans = "'Plus Jakarta Sans',Arial,Helvetica,sans-serif";
        public const string Mono = "'Geist Mono',Consolas,'Courier New',monospace";
        const string Ink = "#14161a", Slate = "#5e5e66", Hair = "#e4e4e0", Mist = "#f3f3f1", Thread = "#1f8a5b";
        public const string RobotLine = "Sent by the review robot. Demo, synthetic data.";

        public static string Wrap(string subject, string body)
        {
            body ??= "";
            if (body.Contains(Marker)) return body;
            var footer = RobotLine;
            var robot = new Regex(@"<p>\s*<i>\s*(Sent by the review robot[^<]*)</i>\s*</p>", RegexOptions.IgnoreCase);
            var m = robot.Match(body);
            if (m.Success) { footer = m.Groups[1].Value.Trim(); body = robot.Replace(body, ""); }

            var styled = body
                .Replace("<p>", "<p style=\"margin:0 0 14px;font-family:" + Sans + ";font-size:15px;line-height:1.6;color:" + Ink + ";\">")
                .Replace("<ul>", "<ul style=\"margin:0 0 14px;padding:0 0 0 20px;font-family:" + Sans + ";font-size:15px;line-height:1.6;color:" + Ink + ";\">")
                .Replace("<li>", "<li style=\"margin:0 0 6px;\">")
                .Replace("<b>", "<b style=\"font-weight:700;color:" + Ink + ";\">");

            var preheader = WebUtility.HtmlEncode(Shorten(Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(body, "<[^>]+>", " ")), @"\s+", " ").Trim(), 140));

            return Marker +
                "<div style=\"display:none;max-height:0;overflow:hidden;opacity:0;color:transparent;\">" + preheader + "</div>" +
                "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background:" + Mist + ";\"><tr><td align=\"center\" style=\"padding:28px 12px;\">" +
                "<table role=\"presentation\" width=\"600\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"width:100%;max-width:600px;\">" +
                // Header: text wordmark + label.
                "<tr><td style=\"padding:0 4px 16px;\"><table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"><tr>" +
                "<td style=\"font-family:" + Sans + ";font-size:20px;font-weight:700;letter-spacing:-0.6px;color:" + Ink + ";\">" +
                "<span style=\"color:" + Thread + ";font-size:19px;line-height:1;vertical-align:1px;\">&#9679;</span>&nbsp;keepwell</td>" +
                "<td align=\"right\" style=\"font-family:" + Mono + ";font-size:11px;letter-spacing:1px;text-transform:uppercase;color:" + Slate + ";\">Account review</td>" +
                "</tr></table></td></tr>" +
                // Card.
                "<tr><td style=\"background:#ffffff;border:1px solid " + Hair + ";border-radius:16px;padding:28px 28px 14px;\">" + styled + "</td></tr>" +
                // Footer.
                "<tr><td style=\"padding:16px 4px 0;font-family:" + Sans + ";font-size:12px;line-height:1.5;color:" + Slate + ";\">" +
                WebUtility.HtmlEncode(footer) + "<br><span style=\"color:" + Ink + ";font-weight:600;\">Keepwell</span> &middot; " + WebUtility.HtmlEncode(Brand.Tagline) +
                "</td></tr></table></td></tr></table>";
        }

        // A tier as a word plus a dot. Coral only for a retention case.
        public static string TierChip(string tier)
        {
            var (bg, fg, dot, border) = Brand.TierClass(tier) switch
            {
                "retention" => ("#fdecea", "#b1321d", "#e5533d", "#fdecea"),
                "checkin" => ("#ffffff", Ink, Ink, Hair),
                "noaction" => (Mist, Slate, "#b5b5b0", Mist),
                _ => ("#ffffff", Ink, Slate, Slate),
            };
            return "<span style=\"display:inline-block;padding:3px 11px;border-radius:999px;background:" + bg + ";border:1px solid " + border + ";font-family:" + Sans +
                ";font-size:13px;font-weight:600;color:" + fg + ";white-space:nowrap;\"><span style=\"color:" + dot + ";\">&#9679;</span>&nbsp;" + WebUtility.HtmlEncode(tier ?? "") + "</span>";
        }

        // A small key-value box (mist background), rows of (label, html value).
        public static string Facts(params (string Label, string Html)[] rows)
        {
            var s = "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background:" + Mist + ";border-radius:12px;margin:4px 0 18px;\">";
            for (var i = 0; i < rows.Length; i++)
                s += "<tr><td style=\"padding:" + (i == 0 ? "14px" : "4px") + " 16px " + (i == rows.Length - 1 ? "14px" : "4px") + ";width:120px;vertical-align:top;font-family:" + Mono +
                    ";font-size:11px;letter-spacing:1px;text-transform:uppercase;color:" + Slate + ";\">" + WebUtility.HtmlEncode(rows[i].Label) +
                    "</td><td style=\"padding:" + (i == 0 ? "12px" : "2px") + " 16px " + (i == rows.Length - 1 ? "12px" : "2px") + " 0;vertical-align:top;font-family:" + Sans +
                    ";font-size:14.5px;line-height:1.5;color:" + Ink + ";\">" + rows[i].Html + "</td></tr>";
            return s + "</table>";
        }

        public static string IdTag(string id) =>
            "<span style=\"font-family:" + Mono + ";font-size:12.5px;color:" + Slate + ";\">" + WebUtility.HtmlEncode(id ?? "") + "</span>";

        static string Shorten(string s, int max) => s.Length <= max ? s : s.Substring(0, max - 1) + "…";
    }

    // The bodies of the emails one review job sends (PrepareAccountReview). Plain HTML; SendHtml adds the Keepwell layout.
    public static class ReviewEmails
    {
        static string H(string s) => WebUtility.HtmlEncode(s ?? "");
        static string P(string html) => "<p>" + html + "</p>";
        // "Quarterly review 2026-Q4" reads "quarterly review 2026-Q4" mid-sentence (the quarter keeps its capitals).
        static string LowerFirst(string s) => string.IsNullOrEmpty(s) ? "" : char.ToLowerInvariant(s[0]) + s.Substring(1);
        const string Footer = "<p><i>" + EmailLayout.RobotLine + "</i></p>";

        // The first ask, or the reminder, with the questionnaire page attached.
        public static string AskForAnswers(string manager, string company, string account, string trigger, bool first, string pageFile, string pageProblem) =>
            P("Hi " + H(manager) + ",") +
            P(first ? "It's time for the " + H(LowerFirst(trigger)) + " of <b>" + H(company) + "</b>. Please answer the questions about the account. The attached page opens in your browser, and the systems' figures are already filled in."
                    : "A reminder: the review of <b>" + H(company) + "</b> is still waiting for your answers. The questionnaire is attached again.") +
            EmailLayout.Facts(("Account", H(company) + " &nbsp;" + EmailLayout.IdTag(account)), ("Attached", pageFile == null ? "No questionnaire (see below)" : EmailLayout.IdTag(pageFile))) +
            P("When you finish, press <b>Download my answers</b> and save the file to the review folder. The review team will assess the account; a brief and call are prepared only when the account needs a call.") +
            (pageProblem == null ? "" : P("(The questionnaire page could not be made: " + H(pageProblem) + ")")) + Footer;

        // After MaxChases emails without answers: the director is told.
        public static string DirectorNoAnswers(string company, string account, string manager, int chases) =>
            P("The quarterly review of <b>" + H(company) + "</b> (" + H(account) + ") is waiting for " + H(manager) + "'s answers. The robot asked " + chases +
                " times and has stopped asking. Please follow it up with them; the account stays with a person until it is reviewed.") + Footer;

        // The review email to the director, with the brief for the call attached.
        public static string ReviewReady(string manager, string company, string account, string trigger, string tier, string change, string call) =>
            P("Hello,") +
            P("The review of <b>" + H(company) + "</b> (" + H(trigger) + ") puts the account at <b>" + H((tier ?? "").ToLowerInvariant()) + "</b>. " + H(change ?? "")) +
            EmailLayout.Facts(("Account", H(company) + " &nbsp;" + EmailLayout.IdTag(account)), ("Status", EmailLayout.TierChip(tier)), ("Review call", H(call) + " with " + H(manager))) +
            P("Your brief for the call is attached: the complaint history, what " + H(manager) + " has been asked to prepare, what to settle in the call, and " + H(manager) + "'s review answers word for word.") + Footer;

        // The director's one email for a whole review run: the calls booked (account, status, account manager, time with a
        // link to the event), then the accounts with nothing to do, a person, or answers still to come. Every brief is attached.
        public static string Digest(string trigger, IList<ReviewDigest.Entry> entries)
        {
            var calls = entries.Where(e => e.Kind == "call").ToList();
            var person = entries.Where(e => e.Kind == "person").ToList();
            var waiting = entries.Where(e => e.Kind == "waiting").ToList();
            var noAction = entries.Where(e => e.Kind == "noaction").ToList();
            const string Cell = "padding:12px 10px 12px 0;border-top:1px solid #e4e4e0;vertical-align:top;font-family:'Plus Jakarta Sans',Arial,Helvetica,sans-serif;font-size:14px;line-height:1.45;color:#14161a;";
            var s = P("Hello,") +
                P("The " + H(LowerFirst(trigger)) + " is ready. " + (calls.Count == 0 ? "No account needs a review call this time."
                    : calls.Count + " account" + (calls.Count == 1 ? " needs" : "s need") + " a review call with you; the calls are booked and your brief for each is attached."));
            if (calls.Count > 0)
            {
                s += "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:4px 0 18px;\">";
                foreach (var e in calls)
                    s += "<tr><td style=\"" + Cell + "\"><b>" + H(e.Company) + "</b><br>" + EmailLayout.IdTag(e.Account) + "</td>"
                        + "<td style=\"" + Cell + "\">" + EmailLayout.TierChip(e.Tier) + "<br><span style=\"color:#5e5e66;font-size:13px;\">with " + H(e.Manager) + "</span></td>"
                        + "<td style=\"" + Cell + "padding-right:0;\">" + (string.IsNullOrEmpty(e.CallLink) ? H(e.Call) : "<a href=\"" + H(e.CallLink) + "\" style=\"color:#17714a;font-weight:600;\">" + H(e.Call) + "</a>") + "</td></tr>";
                s += "</table>";
            }
            if (person.Count > 0) s += P("<b>A person takes " + person.Count + ":</b> " + string.Join("; ", person.Select(e => H(e.Company) + ": " + H(LowerFirst(e.Note ?? "")))) + ".");
            if (waiting.Count > 0) s += P("<b>Waiting for answers:</b> " + string.Join("; ", waiting.Select(e => H(e.Company) + " (" + H(e.Manager) + ")")) + ". You get their brief when they answer.");
            if (noAction.Count > 0) s += P("<b>Nothing to do:</b> " + string.Join(", ", noAction.Select(e => H(e.Company))) + ".");
            s += P("Each account manager has the call in their calendar, with what to prepare in the invite.");
            return s + Footer;
        }

        // The director's follow-up after the review call, exactly as they left it in the outcome form: their text, one
        // paragraph per blank-line block and a line break per line.
        public static string FollowUp(string text) =>
            string.Concat(System.Text.RegularExpressions.Regex.Split((text ?? "").Replace("\r\n", "\n").Trim(), @"\n\s*\n")
                .Select(par => P(string.Join("<br>", par.Split('\n').Select(l => H(l.TrimEnd())))))) + Footer;

        // The account manager's email: the call is booked, and what to have done before it. No brief: that is the director's.
        public static string PrepareForCall(string manager, string company, string account, string call, IList<string> before) =>
            P("Hi " + H(manager) + ",") +
            P("Thanks for your answers on <b>" + H(company) + "</b>. The business unit director has a review call with you about the account.") +
            EmailLayout.Facts(("Account", H(company) + " &nbsp;" + EmailLayout.IdTag(account)), ("Review call", H(call))) +
            (before == null || before.Count == 0
                ? P("Nothing to prepare beyond your review answers.")
                : P("Before the call, please:") + "<ol>" + string.Concat(before.Select(t => "<li>" + H(t) + "</li>")) + "</ol>") + Footer;
    }
}
