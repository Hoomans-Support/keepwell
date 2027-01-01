using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace researchcopilot
{
    // One Arunika Tickets ticket, as shown on Arunika Tickets screen.
    public class ServiceTicket
    {
        public string Id { get; set; }
        public string Opened { get; set; }
        public string Category { get; set; }
        public string Subject { get; set; }
        public string Status { get; set; }
        public string Resolved { get; set; }
        public string Resolution { get; set; }
        public bool IsComplaint => string.Equals(Category, "Complaint", StringComparison.OrdinalIgnoreCase);
        public bool IsOpen => string.Equals(Status, "Open", StringComparison.OrdinalIgnoreCase);
    }

    // One account's record on the Arunika Accounts screen.
    public class CrmRecord
    {
        public string AccountId { get; set; }
        public string Company { get; set; }
        public string Segment { get; set; }
        public string Products { get; set; }
        public long MonthlyBillingIdr { get; set; }
        public string ContractStart { get; set; }
        public string ContractEnd { get; set; }
        public string ContractStatus { get; set; }
        public string AccountManager { get; set; }
    }

    // A free-text answer from the account manager's questionnaire, shown word for word (never interpreted).
    public class AmNote
    {
        public string Question { get; set; }
        public string Label { get; set; }
        public string Text { get; set; }
    }

    // Everything the brief needs for one account.
    public class BriefInput
    {
        public Playbook Book { get; set; }
        public Account Account { get; set; }
        public RiskResult Result { get; set; }
        public CrmRecord Crm { get; set; }
        public List<ServiceTicket> Tickets { get; set; } = new List<ServiceTicket>();
        public ReviewChange Change { get; set; }
        // "Quarterly review 2026-Q4" or "Complaint SD-58733".
        public string Trigger { get; set; }
        // yyyy-MM-dd; also the as-of date for "complaints in the past 3 months".
        public string PreparedOn { get; set; }
        public List<AmNote> Notes { get; set; } = new List<AmNote>();
        // Context answers that feed no rule (A5, L1, L2...), and whether nothing has been done about a lapsed renewal.
        public List<ContextAnswer> Context { get; set; } = new List<ContextAnswer>();
        public bool NothingYet { get; set; }
        // The footnote's name for the playbook, e.g. "the commercial team's playbook (playbook.xlsx)".
        public string PlaybookLabel { get; set; }
        // The booked review call, when the brief is written after booking (the review job); null in the quarterly run.
        public DateTimeOffset? CallStart { get; set; }
        public string CallLink { get; set; }
    }

    // The director's brief for the review call, one landscape page: what the account is, the complaint history, what the
    // account manager was asked to prepare, what to settle in the call (the same lines the director ticks in the
    // outcome form) and the account manager's own answers word for word. No points, no discount: the audit trail is on
    // the dashboard, and people decide prices in the call.
    public static class AccountBrief
    {
        static string H(string s) => WebUtility.HtmlEncode(s ?? "");

        // What the brief lists: complaints opened in the 3 months before the as-of date, plus any still open, oldest first.
        public static List<ServiceTicket> ComplaintsToShow(IEnumerable<ServiceTicket> tickets, string asOf)
        {
            var since = Date(asOf).AddMonths(-3);
            return (tickets ?? Enumerable.Empty<ServiceTicket>())
                .Where(t => t.IsComplaint && (t.IsOpen || Date(t.Opened) >= since))
                .OrderBy(t => t.Opened, StringComparer.Ordinal).ToList();
        }

        // Last quarter vs now, in tiers only (the brief carries no points).
        public static string ChangeLine(ReviewChange c)
        {
            if (c == null || c.Direction == ReviewChange.First) return "First review for this account.";
            if (c.Direction == ReviewChange.Up) return "Up from " + c.BeforeTier + " in " + c.BeforeQuarter + " to " + c.NowTier + ".";
            if (c.Direction == ReviewChange.Down) return "Down from " + c.BeforeTier + " in " + c.BeforeQuarter + " to " + c.NowTier + ".";
            return "Same as " + c.BeforeQuarter + ": " + c.NowTier + ".";
        }

        // The call plan from the fired rules' "To do": what the account manager prepares (a To do that starts "Before the
        // call:"), what to settle in the call (the rest), and questions to ask (0-point discussion rules). A rule whose To do
        // is replaced by another fired rule (R11 replaces R1 and R2 on a lapsed contract) gives one item, the replacing rule's.
        // The brief and the account manager's "please prepare" email both use it.
        public class CallPlan
        {
            public List<string> Before { get; } = new List<string>();
            public List<string> InCall { get; } = new List<string>();
            public List<string> Ask { get; } = new List<string>();
        }

        public static CallPlan Plan(BriefInput b)
        {
            var r = b.Result;
            var plan = new CallPlan();
            var rules = b.Book?.Rules ?? new List<RuleDef>();
            RuleHit Replacer(RuleHit h) => r.Hits.FirstOrDefault(x => rules.FirstOrDefault(d => d.Id == x.Rule)?.ReplacesToDo
                .Any(id => id.Equals(h.Rule, StringComparison.OrdinalIgnoreCase)) == true);
            const string Prep = "Before the call:";
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // The account manager said nothing has been done about the lapsed renewal: that call comes first.
            if (b.NothingYet) plan.Before.Add("Phone the client about the renewal.");
            foreach (var h in r.Hits.Where(h => !h.IsDiscussion))
            {
                var show = string.IsNullOrEmpty(h.ToDo) ? (Replacer(h) ?? h) : h;
                if (!used.Add(show.Rule)) continue;
                var text = string.IsNullOrEmpty(show.ToDo) ? show.Why : show.ToDo;
                if (text.StartsWith(Prep, StringComparison.OrdinalIgnoreCase)) plan.Before.Add(Cap(text.Substring(Prep.Length).Trim()));
                else plan.InCall.Add(text);
            }
            plan.Ask.AddRange(r.Hits.Where(h => h.IsDiscussion && !used.Contains(h.Rule)).Select(h => string.IsNullOrEmpty(h.ToDo) ? h.Why : h.ToDo));
            return plan;
        }

        public static string Html(BriefInput b)
        {
            var r = b.Result ?? throw new ArgumentException("No scored result.");
            if (r.Status != RiskResult.Scored)
                throw new InvalidOperationException(r.AccountId + " was not scored (" + string.Join(" ", r.Problems) + "). A person fixes the data first; no brief goes out.");

            var plan = Plan(b);
            var complaints = ComplaintsToShow(b.Tickets, b.PreparedOn);
            var notes = (b.Notes ?? new List<AmNote>()).Where(n => !string.IsNullOrWhiteSpace(n.Text)).ToList();
            var lapse = (b.Context ?? new List<ContextAnswer>()).Where(c => c.Question == "L1" || c.Question == "L2").ToList();
            var company = b.Crm?.Company ?? r.Name;
            var am = string.IsNullOrEmpty(r.Manager) ? "the account manager" : r.Manager;
            var signals = b.Account?.Signals ?? new Dictionary<string, string>();
            string Sig(string k) => signals.TryGetValue(k, out var v) ? v : null;

            var s = new StringBuilder();
            s.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Review call brief: ").Append(H(company)).Append("</title>");
            s.Append(Brand.Head(lightOnly: true)).Append(Css);
            s.Append("</head><body><main class=\"sheet\">");

            // Header: who it is for, the tier and company, what the call is and why now, then the facts in one line.
            var callText = b.CallStart == null ? null : "Call " + b.CallStart.Value.ToOffset(CallSlots.Jakarta).ToString("ddd d MMM, HH:mm", CultureInfo.InvariantCulture);
            var callHtml = callText == null ? "" : (string.IsNullOrEmpty(b.CallLink) ? "<b>" + H(callText) + "</b>"
                : "<a class=\"call\" href=\"" + H(b.CallLink) + "\">" + H(callText) + "</a>") + " &middot; ";
            s.Append("<header class=\"hd\"><div class=\"top\">").Append(Brand.Lockup(20)).Append("<p class=\"crumb\">Review call brief &middot; ").Append(callHtml).Append("<span class=\"kw-mono\">")
             .Append(H(Pretty(b.PreparedOn))).Append("</span></p></div>");
            s.Append("<h1><b class=\"tier ").Append(Brand.TierClass(r.Tier)).Append("\">").Append(H(r.Tier)).Append("</b> for ").Append(H(company)).Append(" <span class=\"id\">").Append(H(r.AccountId)).Append("</span></h1>");
            s.Append("</header>");

            // Four plain columns, the same on every brief. A column with a lot to say shrinks its type to fit (script at
            // the end); nothing is cut, and the account manager's words stay word for word.
            s.Append("<div class=\"cols\">");

            s.Append("<section class=\"col fit\"><h2>Complaint history</h2><p class=\"sub\">Arunika Tickets, past 3 months and any still open</p>");
            if (complaints.Count == 0) s.Append("<p class=\"muted\">No complaints in the past 3 months.</p>");
            else
            {
                s.Append("<ul class=\"tickets\">");
                foreach (var t in complaints)
                {
                    s.Append("<li class=\"").Append(t.IsOpen ? "open" : "done").Append("\"><p class=\"tt\"><b>").Append(H(t.Id)).Append("</b> ").Append(H(t.Subject)).Append("</p>");
                    s.Append("<p class=\"td\">Opened ").Append(H(Pretty(t.Opened)));
                    if (t.IsOpen) s.Append(" &middot; <b class=\"still\">still open</b>, ").Append(DaysSince(t.Opened, b.PreparedOn)).Append(" days");
                    else if (!string.IsNullOrEmpty(t.Resolved)) s.Append(" &middot; resolved ").Append(H(Pretty(t.Resolved))).Append(" (").Append(Days((Date(t.Resolved) - Date(t.Opened)).Days)).Append(")");
                    s.Append("</p>");
                    if (!string.IsNullOrEmpty(t.Resolution)) s.Append("<p class=\"res\">").Append(H(t.Resolution)).Append("</p>");
                    s.Append("</li>");
                }
                s.Append("</ul>");
            }
            // What eased since last quarter.
            var rules = b.Book?.Rules ?? new List<RuleDef>();
            var gone = b.Change == null || b.Change.Direction == ReviewChange.First ? new List<string>()
                : b.Change.GoneRules.Select(id => rules.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase))?.Why).Where(w => !string.IsNullOrEmpty(w)).ToList();
            if (gone.Count > 0)
                s.Append("<p class=\"eased\">No longer a warning sign since ").Append(H(b.Change.BeforeQuarter)).Append(": ").Append(string.Join("; ", gone.Select(H))).Append(".</p>");
            s.Append("</section>");

            s.Append("<section class=\"col fit\"><h2>Before the call</h2><p class=\"sub\">Asked of ").Append(H(am)).Append(" by email</p>");
            if (plan.Before.Count == 0) s.Append("<p class=\"muted\">Nothing to prepare this time.</p>");
            else
            {
                s.Append("<ol class=\"items\">");
                var n = 0;
                foreach (var t in plan.Before) s.Append("<li><span class=\"num\">").Append(++n).Append("</span><p class=\"t\">").Append(H(t)).Append("</p></li>");
                s.Append("</ol>");
            }
            s.Append("</section>");

            s.Append("<section class=\"col fit\"><h2>In the call</h2><p class=\"sub\">Tick these in the outcome form afterwards</p>");
            if (plan.InCall.Count == 0 && plan.Ask.Count == 0) s.Append("<p class=\"muted\">No warning sign to settle this time.</p>");
            if (plan.InCall.Count > 0)
            {
                s.Append("<ul class=\"items\">");
                foreach (var t in plan.InCall) s.Append("<li><span class=\"box\" aria-hidden=\"true\"></span><p class=\"t\">").Append(H(t)).Append("</p></li>");
                s.Append("</ul>");
            }
            // Signs that change nothing on their own: questions to ask, not boxes to tick.
            if (plan.Ask.Count > 0)
            {
                s.Append("<h3>Also ask</h3><ul class=\"items\">");
                foreach (var t in plan.Ask) s.Append("<li class=\"ask\"><span class=\"num q\">?</span><p class=\"t\">").Append(H(t)).Append("</p></li>");
                s.Append("</ul>");
            }
            s.Append("</section>");

            s.Append("<section class=\"col fit\"><h2>From ").Append(H(am)).Append("</h2><p class=\"sub\">Review answers, word for word</p>");
            if (notes.Count == 0 && lapse.Count == 0) s.Append("<p class=\"muted\">No notes in the review this time.</p>");
            foreach (var c in lapse)
                s.Append("<div class=\"note\"><p class=\"ql\">").Append(H(c.Text)).Append("</p><p class=\"ans\">").Append(H(c.Answer)).Append("</p></div>");
            foreach (var note in notes)
                s.Append("<blockquote class=\"note\"><p class=\"ql\">").Append(H(note.Label)).Append("</p><p>&ldquo;").Append(H(note.Text.Trim())).Append("&rdquo;</p></blockquote>");
            s.Append("</section></div>");

            // About the account, in a few plain sentences along the bottom: who the client is and what they buy, what the
            // account is worth and when the contract ends, the client's size (demo figures for the fictional companies,
            // annual-report figures for the two listed ones) and what started this review.
            var prof = LoadProfile(r.AccountId);
            var about = new List<string>();
            if (b.Crm != null)
            {
                var seg = (b.Crm.Segment ?? "").Trim();
                about.Add((seg.Length > 0 && "aeiouAEIOU".IndexOf(seg[0]) >= 0 ? "An " : "A ") + H(seg.ToLowerInvariant() == seg ? seg : char.ToLowerInvariant(seg[0]) + seg.Substring(1)) + " client"
                    + (prof?.Director != null ? " (" + H(string.IsNullOrEmpty(prof.DirectorTitle) ? "director" : prof.DirectorTitle.ToLowerInvariant()) + ": " + H(prof.Director) + ")" : "")
                    + " buying " + H(b.Crm.Products) + ".");
                var left = string.IsNullOrEmpty(b.Crm.ContractEnd) ? (int?)null : (Date(b.Crm.ContractEnd) - Date(b.PreparedOn)).Days;
                var worth = "Worth <b>" + H(Money(b.Crm.MonthlyBillingIdr * 12)) + " a year</b> (" + H(Money(b.Crm.MonthlyBillingIdr)) + " a month)";
                if (left == null) about.Add(worth + ".");
                else if (left < 0) about.Add(worth + "; the contract <b class=\"warn\">ended " + Days(-left.Value) + " ago</b> (" + H(Pretty(b.Crm.ContractEnd)) + ")"
                    + (TermsAfterExpiry(b.Crm.ContractStatus) is string terms ? "; the client is now on " + H(terms) + " terms" : "") + ".");
                else about.Add(worth + "; the contract ends " + H(Pretty(b.Crm.ContractEnd)) + ", " + (left < 90 ? "<b class=\"warn\">in " + Days(left.Value) + "</b>" : "in " + Days(left.Value)) + ".");
            }
            if (prof?.Revenue != null)
                about.Add("The client's revenue was IDR " + prof.Revenue.Value.ToString("#,0.#", CultureInfo.InvariantCulture) + " B in " + H(prof.Year) + (prof.Real ? " (annual report)." : " (demo figure)."));
            about.Add("This review: " + H(LowerFirst(TriggerLine(b.Trigger, b.Tickets))) + "; " + H(LowerFirst(ChangeLine(b.Change))));
            s.Append("<section class=\"about fit\" aria-labelledby=\"about-h\"><h2 id=\"about-h\">About the account</h2><ul>");
            foreach (var line in about) s.Append("<li>").Append(line).Append("</li>");
            s.Append("</ul></section>");

            s.Append("</main>").Append(FitScript).Append("</body></html>");
            return s.ToString();
        }

        // The client's director and latest revenue from samples/account_risk/company_profiles.json (the dashboard's
        // Accounts register reads the same file). Null when the file or the account is missing.
        class BriefProfile { public string Director, DirectorTitle, Year; public double? Revenue; public bool Real; }
        static BriefProfile LoadProfile(string accountId)
        {
            try
            {
                var file = PipelineSteps.Resolve("samples/account_risk/company_profiles.json");
                if (!File.Exists(file)) return null;
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                foreach (var p in doc.RootElement.GetProperty("profiles").EnumerateArray())
                {
                    string S(string k) => p.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                    if (!string.Equals(S("accountId"), accountId, StringComparison.OrdinalIgnoreCase)) continue;
                    var pr = new BriefProfile { Director = S("director"), DirectorTitle = S("directorTitle"),
                        Real = (S("source") ?? "").StartsWith("annual report", StringComparison.OrdinalIgnoreCase) };
                    if (p.TryGetProperty("revenueB", out var rev) && rev.ValueKind == JsonValueKind.Object)
                    {
                        var last = rev.EnumerateObject().Where(x => x.Value.ValueKind == JsonValueKind.Number).OrderBy(x => x.Name, StringComparer.Ordinal).LastOrDefault();
                        if (last.Name != null) { pr.Year = last.Name; pr.Revenue = last.Value.GetDouble(); }
                    }
                    return pr;
                }
            }
            catch (Exception) { }
            return null;
        }

        // Arunika's status after a contract ends, e.g. "Expired - month-to-month" -> "month-to-month"; null when it says nothing more.
        static string TermsAfterExpiry(string status)
        {
            var i = (status ?? "").IndexOf('-');
            var t = i < 0 ? "" : status.Substring(i + 1).Trim().ToLowerInvariant();
            return t.Length == 0 ? null : t;
        }

        // IDR 186,000,000 -> "IDR 186 M"; IDR 2,232,000,000 -> "IDR 2.23 B" (B for billions, as on the dashboard).
        static string Money(long idr) =>
            idr >= 1_000_000_000 ? "IDR " + (idr / 1e9).ToString("0.##", CultureInfo.InvariantCulture) + " B"
            : idr >= 1_000_000 ? "IDR " + (idr / 1e6).ToString("0.#", CultureInfo.InvariantCulture) + " M"
            : "IDR " + idr.ToString("N0", CultureInfo.InvariantCulture);

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        // "Quarterly review 2026-Q4" -> "quarterly review 2026-Q4" mid-sentence; an ID or a capitalised name keeps its case.
        static string LowerFirst(string s) => string.IsNullOrEmpty(s) || (s.Length > 1 && char.IsUpper(s[1])) ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);

        // Writes <outDir>/<account>_brief.html and, when Chrome or Edge is installed, the PDF next to it.
        public static (string Html, string Pdf) Write(BriefInput b, string outDir)
        {
            var dir = PipelineSteps.Resolve(outDir);
            Directory.CreateDirectory(dir);
            var html = Path.Combine(dir, b.Result.AccountId + "_brief.html");
            File.WriteAllText(html, Html(b));
            var pdf = Path.Combine(dir, b.Result.AccountId + "_brief.pdf");
            return (html, Fieldwork.TryPrintPdf(html, pdf) ? pdf : null);
        }

        // Pages in a PDF printed by Chrome (its page objects are not compressed into object streams).
        public static int PdfPageCount(string pdfPath)
        {
            var text = Encoding.Latin1.GetString(File.ReadAllBytes(pdfPath));
            return Regex.Matches(text, @"/Type\s*/Page(?![a-zA-Z])").Count;
        }

        // ---------- helpers ----------

        // "Complaint SD-58733" -> "why now: new complaint SD-58733 (subject)"; "Quarterly review 2026-Q4" stays as is.
        static string TriggerLine(string trigger, List<ServiceTicket> tickets)
        {
            if (string.IsNullOrEmpty(trigger)) return "";
            var m = Regex.Match(trigger, @"^Complaint\s+(\S+)$", RegexOptions.IgnoreCase);
            if (!m.Success) return trigger;
            var t = tickets?.FirstOrDefault(x => x.Id.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
            return "triggered by complaint " + m.Groups[1].Value + (t != null ? ": " + t.Subject : "");
        }

        static DateTime Date(string iso) => DateTime.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        static string Pretty(string iso) =>
            DateTime.TryParseExact(iso ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? d.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : (iso ?? "");
        static string Days(int n) => n == 0 ? "same day" : n + (n == 1 ? " day" : " days");
        static int DaysSince(string from, string to) => (Date(to) - Date(from)).Days;

        // Print-first: one A4 landscape sheet, always the same shape, light only. On screen the sheet is zoomed to fit the
        // window (or the dashboard's brief viewer), so nobody scrolls; in print it is the page itself. Plain like a memo:
        // text, thin dividers, no filled boxes or tags. Coral only on the tier word of a retention case, amber only where
        // something needs attention (contract running out, an open complaint).
        const string Css = @"<style>
@page { size: A4 landscape; margin: 9mm; }
* { box-sizing: border-box; }
html, body { background:var(--mist); margin:0; height:100%; }
body { color:var(--ink); font:9pt/1.5 var(--sans); -webkit-print-color-adjust:exact; print-color-adjust:exact; overflow:hidden; display:grid; place-items:center; }
.sheet { zoom:var(--z,1); width:278mm; height:190mm; background:#fff; border:1px solid var(--hair); border-radius:14px; padding:16px 24px 18px; display:flex; flex-direction:column; overflow:hidden; }
@media print { html, body { background:#fff; height:auto; overflow:visible; display:block; } .sheet { zoom:1; border:0; border-radius:0; padding:0; } }
p { margin:0; }
.hd { flex:none; padding-bottom:12px; border-bottom:1px solid var(--hair); }
.top { display:flex; justify-content:space-between; align-items:center; gap:16px; margin-bottom:12px; }
.top .kw-lockup { font-size:12.5pt; }
.crumb { color:var(--slate); font-size:7.8pt; text-align:right; }
.crumb .kw-mono { font-size:7.4pt; } .crumb b, .crumb .call { color:var(--ink); font-weight:600; } .crumb .call { color:var(--thread-ink); text-decoration:underline; text-underline-offset:2px; }
h1 { font-weight:600; font-size:17pt; line-height:1.15; margin:0; letter-spacing:-.025em; }
h1 b { font-weight:700; } h1 .tier.retention { color:var(--spark-ink); }
.id { font:500 8pt var(--mono); color:var(--slate); letter-spacing:.02em; vertical-align:2px; margin-left:2px; }
.warn { color:var(--wait); font-weight:600; }
.cols { flex:1; min-height:0; display:grid; grid-template-columns:repeat(4, minmax(0, 1fr)); padding-top:14px; }
.col { --k:1; font-size:calc(9pt * var(--k)); line-height:1.5; min-height:0; overflow:hidden; padding:0 16px; border-left:1px solid var(--hair); }
.col:first-child { padding-left:0; border-left:0; } .col:last-child { padding-right:0; }
h2 { font-size:10.5pt; font-weight:700; letter-spacing:-.015em; margin:0; }
.sub { font-size:7.8pt; color:var(--slate); margin:2px 0 12px; }
h3 { font-size:1em; font-weight:700; margin:16px 0 8px; }
ol, ul { margin:0; padding:0; list-style:none; }
.items li { display:flex; gap:9px; margin-bottom:10px; }
.t { font-size:1em; line-height:1.45; }
.num { flex:none; width:1.1em; font:600 1em/1.45 var(--mono); color:var(--slate); }
.items li.ask { align-items:center; }
.num.q { width:1.75em; height:1.75em; border:1.5px solid var(--thread); border-radius:50%; display:grid; place-items:center; font:700 .85em/1 var(--sans); color:var(--thread-ink); }
.box { flex:none; width:1.15em; height:1.15em; border:1.5px solid var(--ink); border-radius:3px; margin-top:.18em; }
.tickets li { padding-left:10px; border-left:2px solid var(--hair); margin-bottom:10px; } .tickets li.open { border-left-color:var(--wait); }
.tt { font-size:1em; line-height:1.4; } .tt b { font:500 .9em var(--mono); }
.td { font-size:.9em; color:var(--slate); } .res { font-size:.9em; color:var(--slate); font-style:italic; }
.still { color:var(--wait); font-weight:600; }
.eased { font-size:.9em; color:var(--slate); margin-top:12px; }
.note { margin:0 0 12px; }
blockquote.note { padding:0; }
blockquote p:not(.ql) { font-style:italic; line-height:1.45; }
.ql { font-size:.88em; font-weight:600; color:var(--slate); margin-bottom:2px; }
.ans { font-weight:600; }
.muted { color:var(--slate); font-size:.95em; }
.about { --k:1; flex:none; height:41mm; overflow:hidden; background:var(--mist); border-radius:12px; padding:13px 20px; margin-top:14px; font-size:calc(9.6pt * var(--k)); }
.about h2 { margin-bottom:8px; }
.about ul { list-style:disc; padding-left:18px; line-height:1.55; }
.about li { margin-bottom:5px; } .about li::marker { color:var(--slate); } .about b { font-weight:600; }
</style>";

        // Shrinks a column's type in small steps until its content fits (never below 60%), then zooms the sheet to the
        // window on screen. Runs again once the web fonts are in. Print ignores the zoom.
        const string FitScript = @"<script data-fit>(function(){
function fit(){document.querySelectorAll('.fit').forEach(function(c){var k=1;c.style.setProperty('--k','1');while(c.scrollHeight>c.clientHeight+1&&k>0.6){k=Math.round((k-0.03)*100)/100;c.style.setProperty('--k',String(k));}});}
function zoom(){var z=Math.min((innerWidth-24)/1051,(innerHeight-24)/718);document.documentElement.style.setProperty('--z',String(z>0.2?z:1));}
fit();zoom();addEventListener('resize',zoom);if(document.fonts&&document.fonts.ready)document.fonts.ready.then(fit);
})();</script>";
    }

    // Reads the mock systems' data file. Until the robot reads the Arunika Accounts and Tickets screens (build item 6), the
    // demo brief and its test take the same records from here; the screen-reading robot is checked against the same data.
    public static class MockSystemsData
    {
        public static string AsOf(string dataPath) => Root(dataPath).GetProperty("asOf").GetString();

        public static CrmRecord Crm(string dataPath, string accountId)
        {
            foreach (var c in Root(dataPath).GetProperty("crm").EnumerateArray())
                if (Str(c, "accountId") == accountId)
                    return new CrmRecord
                    {
                        AccountId = accountId, Company = Str(c, "company"), Segment = Str(c, "segment"), Products = Str(c, "products"),
                        MonthlyBillingIdr = c.TryGetProperty("monthlyBillingIdr", out var m) ? m.GetInt64() : 0,
                        ContractStart = Str(c, "contractStart"), ContractEnd = Str(c, "contractEnd"), ContractStatus = Str(c, "contractStatus"), AccountManager = Str(c, "accountManager")
                    };
            return null;
        }

        public static List<ServiceTicket> Tickets(string dataPath, string accountId) =>
            Root(dataPath).GetProperty("tickets").EnumerateArray().Where(t => Str(t, "accountId") == accountId)
                .Select(t => new ServiceTicket
                {
                    Id = Str(t, "ticketId"), Opened = Str(t, "opened"), Category = Str(t, "category"), Subject = Str(t, "subject"),
                    Status = Str(t, "status"), Resolved = Str(t, "resolved"), Resolution = Str(t, "resolution")
                }).ToList();

        // Accounts the robot could not read on a screen, with why (only in a screen reading; none in the data file).
        public static Dictionary<string, string> Unread(string dataPath)
        {
            var unread = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (Root(dataPath).TryGetProperty("unread", out var u))
                foreach (var x in u.EnumerateArray()) unread[Str(x, "accountId")] = Str(x, "reason");
            return unread;
        }

        // The five system signals, by the counting rules written in expected_signals.json. crm may be null.
        public static Dictionary<string, string> Signals(CrmRecord crm, List<ServiceTicket> tickets, string asOf)
        {
            var now = DateTime.ParseExact(asOf, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            DateTime D(string s) => DateTime.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var recent = tickets.Where(t => t.IsComplaint && D(t.Opened) >= now.AddMonths(-3)).ToList();
            var resolved = recent.Where(t => !t.IsOpen && !string.IsNullOrEmpty(t.Resolved)).ToList();
            var signals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["complaints_3m"] = recent.Count.ToString(CultureInfo.InvariantCulture),
                ["open_complaints"] = tickets.Count(t => t.IsComplaint && t.IsOpen).ToString(CultureInfo.InvariantCulture),
                ["complaints_resolved_3m"] = resolved.Count.ToString(CultureInfo.InvariantCulture)
            };
            // Not in the CRM (e.g. renamed after a merger): no contract date, so the scorer sends the account to a person.
            if (!string.IsNullOrEmpty(crm?.ContractEnd))
                signals["contract_days_left"] = (D(crm.ContractEnd) - now).Days.ToString(CultureInfo.InvariantCulture);
            if (resolved.Count > 0)
                signals["avg_days_to_resolve"] = Math.Round(resolved.Average(t => (D(t.Resolved) - D(t.Opened)).Days), 1, MidpointRounding.AwayFromZero)
                    .ToString("0.#", CultureInfo.InvariantCulture);
            return signals;
        }

        static JsonElement Root(string dataPath)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(PipelineSteps.Resolve(dataPath)));
            return doc.RootElement.Clone();
        }

        static string Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }
}
