using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;

namespace researchcopilot
{
    // The read-only dashboard (build item 11): one page the robot writes at the end of a run, for the business unit
    // director and the account managers. Decisions stay in Action Center; this page only shows them.
    // Shell (15 Nov night, owner: like the squint app): top bar (logo, sun/moon theme button, initials circle), a
    // collapsible sidebar of four views switched by #hash, one white card per block.
    //   Overview: a takeaway sentence with three plain figures, then the priority accounts (filter by classification)
    //   Accounts: the company register (sector, contract, due, value, notes); a company opens its profile
    //   Pipeline: where each review stands, who acts next
    //   Playbook check: the pass line, the control test (the planted 90 -> 9 catch) and the playbook facts
    // An account name elsewhere opens its risk record (why it is flagged, next action, what was said, after the call).
    // Classification uses round dots (coral only for a retention case); review status uses small squares in their own
    // colours, so the two can't be mixed up.
    public static class RiskDashboard
    {
        public class Inputs
        {
            public string Quarter { get; set; }
            public List<BriefInput> Accounts { get; set; } = new List<BriefInput>();
            public PlaybookCheck Check { get; set; }
            public Dictionary<string, ReviewRecord> Register { get; set; } = new Dictionary<string, ReviewRecord>();
            // From systems_read.json, when the robot read the screens (else null: the systems' data file was used).
            public string ReadAt { get; set; }
            public string ReadMethod { get; set; }
            public double? ReadSeconds { get; set; }
            public string SystemsAsOf { get; set; }
            public int? CrmFound { get; set; }
            public int? NotInCrm { get; set; }
            public int? Unread { get; set; }
            public int? Tickets { get; set; }
            public string WrittenAt { get; set; }
            // Account id -> notes found in its latest annual report, each a sentence with its source ("p. 14").
            public Dictionary<string, List<AnnualReportNote>> AnnualReports { get; set; }
        }

        public class AnnualReportNote
        {
            public string Text { get; set; }
            public string Source { get; set; }
        }

        // A company's profile for the Accounts register (samples/account_risk/company_profiles.json): director and three
        // years of revenue. Demo data for the fictional companies; for the two listed ones, from their annual report.
        class Profile
        {
            public string Director, DirectorTitle, Source, EbitLabel; public int? DirectorPage, RevenuePage, EbitPage, LiabilitiesPage;
            public SortedDictionary<string, double> RevenueB = new SortedDictionary<string, double>(StringComparer.Ordinal);
            public SortedDictionary<string, double> EbitB = new SortedDictionary<string, double>(StringComparer.Ordinal);
            public SortedDictionary<string, double> LiabilitiesB = new SortedDictionary<string, double>(StringComparer.Ordinal);
            public bool Real => Source != null && Source.StartsWith("annual report", StringComparison.OrdinalIgnoreCase);
        }
        const string ProfilesPath = "samples/account_risk/company_profiles.json";
        static Dictionary<string, Profile> LoadProfiles()
        {
            var map = new Dictionary<string, Profile>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var file = PipelineSteps.Resolve(ProfilesPath);
                if (!File.Exists(file)) return map;
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                foreach (var p in doc.RootElement.GetProperty("profiles").EnumerateArray())
                {
                    string S(string k) => p.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                    int? I(string k) => p.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : (int?)null;
                    var pr = new Profile { Director = S("director"), DirectorTitle = S("directorTitle"), Source = S("source"), DirectorPage = I("directorPage"), RevenuePage = I("revenuePage"),
                        EbitLabel = S("ebitLabel"), EbitPage = I("ebitPage"), LiabilitiesPage = I("liabilitiesPage") };
                    if (p.TryGetProperty("revenueB", out var rev)) foreach (var y in rev.EnumerateObject()) pr.RevenueB[y.Name] = y.Value.GetDouble();
                    if (p.TryGetProperty("ebitB", out var eb) && eb.ValueKind == JsonValueKind.Object) foreach (var y in eb.EnumerateObject()) pr.EbitB[y.Name] = y.Value.GetDouble();
                    if (p.TryGetProperty("liabilitiesB", out var lb) && lb.ValueKind == JsonValueKind.Object) foreach (var y in lb.EnumerateObject()) pr.LiabilitiesB[y.Name] = y.Value.GetDouble();
                    map[S("accountId") ?? ""] = pr;
                }
            }
            catch { }
            return map;
        }

        static string H(string s) => WebUtility.HtmlEncode(s ?? "");
        // Billions as "B", millions as "M" (owner, 15 Nov: "IDR 16.66 B", the same on every surface).
        static string Idr(long v) => v >= 1_000_000_000 ? "IDR " + (v / 1e9).ToString("0.00", CultureInfo.InvariantCulture) + " B"
            : "IDR " + (v / 1e6).ToString("0", CultureInfo.InvariantCulture) + " M";
        static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static string TierClass(string tier) => Brand.TierClass(tier);
        // The brand's name for the fourth tier (the playbook code calls it "Needs human").
        static string Display(string tier) => tier == AccountRisk.NeedsHumanTier ? "Needs a person" : tier;
        static bool TryDate(string iso, out DateTime d) => DateTime.TryParseExact(iso ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
        // "2026-12-15" -> "15 Dec"
        static string Day(string iso) => TryDate(iso, out var d) ? d.ToString("d MMM", CultureInfo.InvariantCulture) : iso;
        static string DayYear(string iso) => TryDate(iso, out var d) ? d.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : iso;
        static string MonthYear(string iso) => TryDate(iso, out var d) ? d.ToString("MMM yyyy", CultureInfo.InvariantCulture) : iso;
        // "2026-11-15 15:27:46" -> "15 Nov 2026, 15:27"
        static string When(string stamp) => DateTime.TryParseExact(stamp ?? "", "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture) : stamp;

        // Contract length in whole months (a contract ending the day before its anniversary counts as the full year).
        static int Months(CrmRecord c)
        {
            if (c == null || !TryDate(c.ContractStart, out var s) || !TryDate(c.ContractEnd, out var e)) return 0;
            // By days, so a leap year (1 Mar 2025 to 28 Feb 2028) still reads as 3 years.
            return Math.Max(0, (int)Math.Round((e.AddDays(1) - s).TotalDays / 30.4375));
        }
        static string Duration(int months) => months <= 0 ? "" : months % 12 == 0 ? months / 12 + (months == 12 ? " year" : " years")
            : months > 12 ? months / 12 + " yr " + months % 12 + " mo" : months + " months";

        // The account manager's answer to "who do we know there" (playbook signal am_relationship).
        static string Contact(BriefInput a) =>
            a.Account?.Signals != null && a.Account.Signals.TryGetValue("am_relationship", out var v) ? v switch
            {
                "senior_sponsor" => "Senior sponsor",
                "manager_level" => "Manager level",
                "procurement_only" => "Procurement only",
                _ => v.Replace('_', ' ')
            } : null;

        // The latest register record for each account (one record per review).
        public static Dictionary<string, ReviewRecord> LatestByAccount(Dictionary<string, ReviewRecord> register) =>
            register.Values.GroupBy(r => r.AccountId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.ReviewedOn, StringComparer.Ordinal).First(), StringComparer.OrdinalIgnoreCase);

        // The control test: the same check run on a copy of the playbook with one value changed, and the rule that
        // differs. Null when the copy isn't there (or can't be read).
        class Guard { public string Rule, Signal, Word, Live, Planted; public List<Mismatch> Named; }
        const string PlantedPath = "samples/account_risk/playbook_planted_error.xlsx";
        static Guard PlantedGuard(string playbookPath)
        {
            const string tests = "samples/account_risk/test_accounts.xlsx";
            try
            {
                if (playbookPath == null || !File.Exists(PipelineSteps.Resolve(PlantedPath)) || !File.Exists(PipelineSteps.Resolve(tests))) return null;
                var live = AccountRisk.LoadPlaybook(playbookPath);
                var typo = AccountRisk.LoadPlaybook(PlantedPath);
                var diff = typo.Rules.FirstOrDefault(p => live.Rules.Any(r => r.Id == p.Id && r.Value != p.Value));
                var check = AccountRisk.Check(PlantedPath, tests);
                if (diff == null || check.Passed) return null;
                var was = live.Rules.First(r => r.Id == diff.Id);
                string Word(RuleDef r) => r.Test switch { "<=" => "at most", "<" => "under", ">=" => "at least", ">" => "over", "=" => "is", _ => r.Test };
                return new Guard { Rule = diff.Id, Signal = diff.Signal, Word = Word(diff), Live = was.Value, Planted = diff.Value, Named = check.Mismatches };
            }
            catch { return null; }
        }

        // One account's place in the review: status, who acts, the recommended next action, its due date and stage.
        class Row
        {
            public BriefInput A; public ReviewRecord Rec; public bool Scored; public string Tier, Status, Next, Who, Due = "", Stage, Reason;
            public long Billing => A.Crm != null ? A.Crm.MonthlyBillingIdr * 12 : 0;
            public string Id => A.Result.AccountId;
        }
        static Row Classify(BriefInput a, ReviewRecord rec, string noActionTier)
        {
            var r = a.Result;
            var row = new Row { A = a, Rec = rec, Scored = r.Status == RiskResult.Scored, Who = r.Manager };
            row.Tier = row.Scored ? r.Tier : AccountRisk.NeedsHumanTier;
            if (!row.Scored) { row.Status = "Not scored"; row.Next = "Chase " + r.Manager + " for answers; a person checks the account"; row.Stage = "person"; }
            else if (rec == null && r.Tier == noActionTier) { row.Status = "No call needed"; row.Next = "None this quarter"; row.Stage = "quiet"; }
            else if (rec == null) { row.Status = "Awaiting answers"; row.Next = "Chase the account manager's answers"; row.Stage = "answers"; }
            else if (rec.Status == ReviewRecord.OutcomeRecorded)
            {
                row.Status = "Outcome recorded"; row.Stage = "done";
                if (rec.AgreedAction != "No action") { row.Who = rec.Owner; row.Due = Day(rec.DueDate); }
                row.Next = rec.AgreedAction + (row.Due.Length > 0 ? " · due " + row.Due : "");
            }
            else if (rec.Status == ReviewRecord.WaitingForCall) { row.Status = "Call booked"; row.Next = r.Action; row.Stage = "call"; }
            else { row.Status = rec.Status; row.Next = "None this quarter"; row.Stage = "quiet"; }
            var top = r.Hits.Where(h => !h.IsDiscussion).OrderByDescending(h => h.Points).FirstOrDefault();
            row.Reason = !row.Scored ? string.Join(" ", r.Problems) : top != null ? (string.IsNullOrWhiteSpace(top.Insight) ? top.Why : top.Insight) : "No rule fired";
            return row;
        }

        // The fact half of a reason ("Renewal is due: the contract ended 19 days ago. Start..." -> "Contract ended 19 days ago").
        static string Fact(Row r)
        {
            if (!r.Scored) return r.A.Crm == null ? "Not in Arunika Accounts" : "Not scored";
            var s = r.Reason ?? "";
            if (s == "No rule fired") return "No rule triggered";
            int stop = s.IndexOf(". ", StringComparison.Ordinal); if (stop > 0) s = s.Substring(0, stop);
            s = s.TrimEnd('.');
            int colon = s.IndexOf(": ", StringComparison.Ordinal); if (colon > 0) s = s.Substring(colon + 2);
            if (s.StartsWith("the ", StringComparison.Ordinal)) s = s.Substring(4);
            return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        // Since the last review, from the review history ("Up from Check-in call, 40").
        static string Since(BriefInput a)
        {
            var c = a.Change;
            if (c == null) return "";
            return c.Direction switch
            {
                ReviewChange.First => "First review",
                ReviewChange.Up => "Up from " + (c.BeforeTier ?? "").ToLowerInvariant() + " last quarter",
                ReviewChange.Down => "Down from " + (c.BeforeTier ?? "").ToLowerInvariant() + " last quarter",
                ReviewChange.Same => "Same as last quarter",
                _ => c.Summary ?? ""
            };
        }

        static List<AmNote> Notes(BriefInput a) => (a.Notes ?? new List<AmNote>()).Where(n => !string.IsNullOrWhiteSpace(n.Text)).ToList();
        static string GuardSignal(string signal) => signal == "contract_days_left" ? "contract ends within" : signal.Replace('_', ' ');
        static string Cls(string tier) => "<span class='cls " + TierClass(tier) + "'><i aria-hidden='true'></i>" + H(Display(tier)) + "</span>";
        static string StatusClass(string status) => status switch
        {
            "Outcome recorded" => "s-done", "Call booked" => "s-call", "Awaiting answers" => "s-wait", "Not scored" => "s-person", _ => "s-quiet"
        };
        static string St(string status) => "<span class='st " + StatusClass(status) + "'><i aria-hidden='true'></i>" + H(status) + "</span>";
        // An account name: opens the risk record (kind "d") or, in the register, the company profile (kind "p").
        static string NameCell(Row r, bool listed, string kind = "d", string under = null, bool link = true) =>
            (link ? "<a class='acct' href='#" + H(r.Id) + "' data-" + (kind == "p" ? "prof" : "acct") + "='" + H(r.Id) + "'>" + H(r.A.Result.Name) + "</a>" : "<span class='acct plain'>" + H(r.A.Result.Name) + "</span>") + (listed ? "<span class='listed'>Listed</span>" : "")
            + "<span class='id'>" + H(r.Id) + (under != null ? " · " + under : "") + "</span>";

        // Sidebar icons: the brand's own step icons (brand guide section 06), one per view.
        const string IcoSvg = "<svg width='20' height='20' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.5' stroke-linecap='round' stroke-linejoin='round' aria-hidden='true'>";
        const string IcoRead = IcoSvg + "<rect x='3' y='4' width='18' height='13' rx='2'/><path d='M8 21h8M12 17v4M7 9h6M7 12h10'/></svg>";
        const string IcoScore = IcoSvg + "<path d='M4 20V10M10 20V4M16 20v-7M22 20H2'/></svg>";
        const string IcoCall = IcoSvg + "<rect x='3' y='5' width='18' height='16' rx='2'/><path d='M3 10h18M8 3v4M16 3v4M9 15h2'/></svg>";
        const string IcoRecord = IcoSvg + "<path d='M5 12l4 4 10-10'/><path d='M5 20h14'/></svg>";
        // Three boxes joined top to bottom: the scoring steps.
        const string IcoFlow = IcoSvg + "<rect x='8' y='2.5' width='8' height='5' rx='1.5'/><rect x='8' y='9.5' width='8' height='5' rx='1.5'/><rect x='8' y='16.5' width='8' height='5' rx='1.5'/></svg>";
        const string IcoDoc = "<svg width='16' height='16' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round' aria-hidden='true'><path d='M6 3h9l4 4v14H6z'/><path d='M15 3v4h4M9 12h6M9 16h6'/></svg>";
        const string IcoBoard = "<svg width='16' height='16' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round' aria-hidden='true'><rect x='3' y='4' width='18' height='16' rx='2'/><path d='M9 4v16M15 4v16'/></svg>";
        const string IcoFunnel = "<svg width='18' height='18' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round' aria-hidden='true'><path d='M3 5h18l-7 8v6l-4 2v-8z'/></svg>";
        // A panel with its left column marked: the usual "sidebar" glyph, so the button reads as "this panel".
        const string IcoPanel = IcoSvg + "<rect x='3' y='4' width='18' height='16' rx='2'/><path d='M9 4v16'/><path class='chev' d='M15.5 10l-2 2 2 2'/></svg>";
        const string IcoMoon = "<svg width='20' height='20' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round' aria-hidden='true'><path d='M20 14.5A8 8 0 1 1 9.5 4a6.5 6.5 0 0 0 10.5 10.5z'/></svg>";
        const string IcoLock = "<svg width='16' height='16' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round' aria-hidden='true'><rect x='5' y='11' width='14' height='10' rx='2'/><path d='M8 11V7a4 4 0 0 1 8 0v4'/></svg>";

        // The classification filter above a table: one pressed button at a time; rows/groups carry data-cls.
        static string FilterMenu(string table, IEnumerable<(string Cls, string Label, int N)> options, int all) =>
            "<div class='fm' data-for='" + table + "'><button type='button' class='fm-b' aria-haspopup='true' aria-expanded='false' aria-controls='" + table + "-fm' aria-label='Filter by classification' title='Filter'>" + IcoFunnel
            + "<span class='fm-cur vh'>All classifications</span></button><div class='fm-p' id='" + table + "-fm' role='menu' aria-label='Filter by classification' hidden>"
            + "<button type='button' role='menuitemradio' aria-checked='true' data-f='' data-l='All classifications'>All<span class='n'>" + all + "</span></button>"
            + string.Concat(options.Where(o => o.N > 0).Select(o => "<button type='button' role='menuitemradio' aria-checked='false' data-f='" + o.Cls + "' data-l='" + H(o.Label) + "'>" + H(o.Label) + "<span class='n'>" + o.N + "</span></button>"))
            + "</div></div>";
        static string Empty(string table) => "<p class='empty' id='" + table + "-empty' hidden>No accounts with this classification this quarter.</p>";

        public static string Html(Inputs x)
        {
            var totals = ReviewWorkbook.Count(x.Accounts);
            var latest = LatestByAccount(x.Register);
            var book = x.Accounts.First().Book;
            var tiers = book.Tiers.Select(t => t.Name).ToList();
            string noAction = tiers.Last();
            var rows = x.Accounts.Select(a => Classify(a, latest.TryGetValue(a.Result.AccountId, out var rec) ? rec : null, noAction))
                .OrderByDescending(r => r.Scored ? r.A.Result.Points : -1).ThenBy(r => r.Id).ToList();
            var ar = x.AnnualReports ?? new Dictionary<string, List<AnnualReportNote>>();
            var profiles = LoadProfiles();
            int axisMax = Math.Max(100, (int)Math.Ceiling((rows.Where(r => r.Scored).Select(r => r.A.Result.Points).DefaultIfEmpty(0).Max() + 5) / 10.0) * 10);
            var callTiers = tiers.Where(t => t != noAction).ToList();
            int Count(string t) => totals.Accounts.GetValueOrDefault(t);
            int needCall = callTiers.Sum(Count), quietCount = Count(noAction), person = rows.Count(r => !r.Scored);
            int booked = rows.Count(r => r.Stage == "call"), held = rows.Count(r => r.Stage == "done");
            long allBilling = totals.AnnualBillingIdr.Values.Sum();
            var check = x.Check;
            var guard = check != null && check.Passed ? PlantedGuard(book.Path) : null;
            var ordered = book.Tiers.OrderBy(t => t.FromPoints).ToList();
            string Bands() => string.Join(" · ", ordered.Select((t, i) => t.Name + " " + t.FromPoints + (i + 1 < ordered.Count ? "–" + (ordered[i + 1].FromPoints - 1) : "+")));
            bool Listed(Row r) => ar.ContainsKey(r.Id) || (profiles.TryGetValue(r.Id, out var p) && p.Real);
            // Classification filter options in tier order, then the fourth tier.
            var clsOptions = tiers.Concat(new[] { AccountRisk.NeedsHumanTier }).Select(t => (Cls: TierClass(t), Label: Display(t), N: rows.Count(r => r.Tier == t))).ToList();

            var sb = new StringBuilder();
            sb.Append("<!doctype html><html lang='en'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>");
            // Apply the saved theme and sidebar state before the page paints (no flash). Without a theme, the system decides.
            sb.Append("<script>try{var t=localStorage.getItem('kw-theme');if(t==='dark'||t==='light')document.documentElement.setAttribute('data-theme',t);if(localStorage.getItem('kw-side')==='collapsed')document.documentElement.setAttribute('data-side','collapsed')}catch(e){}</script>");
            sb.Append("<title>Account Risk Review " + H(x.Quarter) + "</title>" + Brand.Head() + "<style>" + Css + "</style></head><body>");

            // App shell: top bar, sidebar of views, the views.
            sb.Append("<div class='app' id='page'><header class='top'>" + Brand.Lockup(22)
                + "<span class='top-r'><button type='button' class='icon-btn' id='theme' aria-label='Switch to dark mode'>" + IcoMoon + "</button>"
                + "<span class='avatar' role='img' aria-label='Signed in as HS' title='HS'>HS</span></span></header>");
            string Link(string view, string ico, string label, string badge = "") =>
                "<a href='#" + view + "' data-view='" + view + "' title='" + label + "'>" + ico + "<span class='lbl'>" + label + "</span>" + badge + "</a>";
            sb.Append("<nav class='side' id='side' aria-label='Views'>"
                + Link("overview", IcoRead, "Overview", "<span class='badge'><span aria-hidden='true'>" + needCall + "</span><span class='vh'>, " + needCall + " accounts need a call</span></span>")
                + Link("accounts", IcoScore, "Accounts") + Link("playbook", IcoRecord, "Playbook check") + Link("scoring", IcoFlow, "How scoring works")
                + "<button type='button' class='side-tg' id='side-tg' aria-controls='side' aria-expanded='true'>" + IcoPanel + "<span class='lbl'>Collapse sidebar</span></button></nav><main>");

            string Head(string id, string title, string right = "") =>
                "<div class='v-head'><h1 id='" + id + "'>" + title + "</h1>" + (right.Length > 0 ? "<p class='v-meta'>" + right + "</p>" : "") + "</div>";
            int infoN = 0;
            // A small (i) next to a heading: the explanation shows on hover, keyboard focus or tap.
            string Info(string text) { var id = "info-" + (++infoN); return "<span class='info'><button type='button' class='info-b' aria-label='About this' aria-expanded='false' aria-controls='" + id + "'><span aria-hidden='true'>i</span></button><span class='info-t' role='tooltip' id='" + id + "'>" + text + "</span></span>"; }
            string CardHead(string title, int n, string info, string right = "") =>
                "<div class='c-head'><h2>" + title + (n >= 0 ? "<span class='c-n'>" + n + "</span>" : "") + Info(info) + "</h2>" + right + "</div>";

            // ---------- Overview: your calls, then what needs a person, then the three lists ----------
            var now = DateTimeOffset.Now.ToOffset(CallSlots.Jakarta);
            var calls = ReviewCalls.Load();
            string DayLabel(DateTimeOffset d) => d.Date == now.Date ? "Today, " + d.ToString("ddd d MMM", CultureInfo.InvariantCulture)
                : d.Date == now.Date.AddDays(1) ? "Tomorrow, " + d.ToString("ddd d MMM", CultureInfo.InvariantCulture) : d.ToString("dddd d MMM", CultureInfo.InvariantCulture);
            var bookedRows = rows.Where(r => r.Stage == "call").ToList();
            var upcoming = bookedRows.Where(r => calls.TryGetValue(r.Id, out var c) && c.End > now).OrderBy(r => calls[r.Id].Start).ToList();
            var heldNoOutcome = bookedRows.Where(r => calls.TryGetValue(r.Id, out var c) && c.End <= now).OrderBy(r => calls[r.Id].Start).ToList();
            var noTime = bookedRows.Where(r => !calls.ContainsKey(r.Id)).ToList();
            int today = upcoming.Count(r => calls[r.Id].Start.Date == now.Date);
            string Who(Row r) => r.A.Result.Manager;
            string CallLine(Row r, string when) =>
                "<li><span class='ag-t num'>" + when + "</span><span class='ag-b'><a class='acct' href='#" + H(r.Id) + "' data-acct='" + H(r.Id) + "'>" + H(r.A.Result.Name) + "</a> "
                + Cls(r.Tier) + "<span class='sub'>With " + H(Who(r)) + " · " + H(Fact(r)) + "</span></span></li>";
            sb.Append("<section class='view' id='overview' data-view='overview' aria-labelledby='h-ov'>" + Head("h-ov", "Overview", H(now.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture))));
            // The headline names the most urgent thing: calls still to come today, then outcomes not yet recorded, then the next call.
            var parts = new List<string>();
            if (today > 0) parts.Add(today + " review call" + (today == 1 ? "" : "s") + " today");
            if (heldNoOutcome.Count > 0) parts.Add(heldNoOutcome.Count + " outcome" + (heldNoOutcome.Count == 1 ? "" : "s") + " to record");
            if (today == 0 && upcoming.Count > 0) parts.Add("next call " + H(calls[upcoming[0].Id].Start.ToString("ddd d MMM, HH:mm", CultureInfo.InvariantCulture)));
            else if (upcoming.Count > today) parts.Add((upcoming.Count - today) + " more booked");
            var summary = parts.Count > 0 ? char.ToUpperInvariant(parts[0][0]) + string.Join(", ", parts).Substring(1) + "." : "No review calls booked.";
            var headline = "Priorities for today";
            bool Dr(Row r) => HasDrawer(r, profiles.TryGetValue(r.Id, out var pq) ? pq : null);
            string Name(Row r) => Dr(r) ? "<a class='acct' href='#" + H(r.Id) + "' data-acct='" + H(r.Id) + "'>" + H(r.A.Result.Name) + "</a>" : "<span class='acct plain'>" + H(r.A.Result.Name) + "</span>";
            string Card(string kind, string when, Row r, string why, string todo) =>
                "<article class='act " + kind + "'><p class='act-when'>" + when + "</p><p class='act-name'>" + Name(r) + "</p><p class='act-cls'>" + Cls(r.Tier) + "</p>"
                + "<p class='act-why'>" + H(why) + "</p><p class='act-do'>" + todo + "</p></article>";
            string T(DateTimeOffset d) => H(d.ToString("HH:mm", CultureInfo.InvariantCulture)) + "<span> · " + H(d.Date == now.Date ? "today" : d.ToString("ddd d MMM", CultureInfo.InvariantCulture)) + "</span>";
            var cardList = new List<string>();
            foreach (var r in heldNoOutcome) cardList.Add(Card("record", T(calls[r.Id].Start), r, Fact(r), "Record the outcome"));
            // An upcoming call's last line opens the event in Google Calendar, where "Join with Google Meet" is one click.
            string CallDo(Row r, ReviewCalls.Call c) => string.IsNullOrEmpty(c.Link) ? "Review call with " + H(r.A.Result.Manager)
                : "<a class='act-join' href='" + H(c.Link) + "' target='_blank' rel='noopener' title='Opens the event in Google Calendar; join with Google Meet there'>Join the call with " + H(r.A.Result.Manager) + "</a>";
            foreach (var r in upcoming) cardList.Add(Card("call", T(calls[r.Id].Start), r, Fact(r), CallDo(r, calls[r.Id])));
            foreach (var r in noTime) cardList.Add(Card("call", "Call booked", r, Fact(r), "Time is in the calendar invite"));
            foreach (var r in rows.Where(r => r.Stage == "answers")) cardList.Add(Card("wait", "Waiting", r, Fact(r), "Chase " + H(r.A.Result.Manager) + "'s answers"));
            // Up to four cards show; a busy day folds the rest behind "+N more" (they keep their times).
            const int shown = 4;
            var visible = string.Concat(cardList.Take(shown));
            var extra = cardList.Count > shown ? "<div class='acts-more' id='acts-more' hidden>" + string.Concat(cardList.Skip(shown)) + "</div><button type='button' class='act more' id='acts-btn' aria-expanded='false' aria-controls='acts-more'><span class='act-when'>+" + (cardList.Count - shown) + " more</span><span class='act-why'>" + H(string.Join(", ", cardList.Skip(shown).Count() > 0 ? new[] { "later today and this week" } : new string[0])) + "</span></button>" : "";
            sb.Append("<section class='todo-s' aria-labelledby='h-ag'><h2 id='h-ag'>" + headline + Info("Calls that happened but have no recorded outcome, calls coming up (booked by the robot in both Google calendars, Jakarta time) and answers still to chase. Accounts a person has to check are in Needs a person below.") + "</h2><p class='todo-sub'>" + H(summary) + "</p>"
                + (cardList.Count > 0 ? "<div class='acts'>" + visible + extra + "</div>" : "<p class='muted'>Nothing needs you right now.</p>") + "</section>");

            string Since2(Row r) { var s = Since(r.A); return s.Length > 0 ? "<span class='sub'>" + H(s) + "</span>" : ""; }
            void ListCard(string id, string title, string info, List<Row> list, bool person, bool fold = false)
            {
                if (list.Count == 0) return;
                sb.Append(fold ? "<details class='card fold'><summary>" + CardHead(title, list.Count, info) + "<span class='fold-c' aria-hidden='true'></span></summary>" : "<div class='card'>" + CardHead(title, list.Count, info));
                sb.Append("<div class='tbl'><table class='grid pri' id='" + id + "'><colgroup><col class='c-acct'><col class='c-reason'>" + (person ? "" : "<col class='c-score'>") + "<col class='c-bill'><col class='c-owner'><col class='c-next'></colgroup>"
                    + "<thead><tr><th scope='col'>Account</th><th scope='col'>" + (person ? "Why" : "Risk reason") + "</th>" + (person ? "" : "<th scope='col' class='r'>Score</th>") + "<th scope='col' class='r'>Annual billing</th><th scope='col'>Owner</th><th scope='col'>Next action</th></tr></thead><tbody>");
                foreach (var r in list)
                    sb.Append("<tr" + (Dr(r) ? " data-acct='" + H(r.Id) + "'" : "") + "><td>" + NameCell(r, Listed(r), link: Dr(r)) + "</td>"
                        + "<td>" + H(Fact(r)) + Since2(r) + "</td>"
                        + (person ? "" : "<td class='r'>" + Score(r, book, axisMax) + "</td>")
                        + "<td class='r num'>" + (r.Billing > 0 ? H(Idr(r.Billing)) : "<span class='na'>Not in Arunika</span>") + "</td>"
                        + "<td>" + H(r.Who) + "<span class='sub'>" + (r.Stage == "done" && r.Due.Length > 0 ? "Agreed owner" : "Account manager") + "</span></td>"
                        + "<td>" + H(r.Next) + "<span class='sub'>" + St(r.Status) + "</span></td></tr>");
                sb.Append("</tbody></table></div>" + (fold ? "</details>" : "</div>"));
            }
            var topTier = callTiers.FirstOrDefault();
            ListCard("t-pri", "Priority accounts", "Retention cases, highest score first. The robot booked a review call with the director for each. Select an account for its full record.",
                rows.Where(r => r.Scored && r.Tier == topTier).ToList(), false);
            ListCard("t-person", "Needs a person", "The robot could not score these accounts (a missing answer, or not found in Arunika Accounts). A person checks them; they are never scored as zero.",
                rows.Where(r => !r.Scored).ToList(), true, true);
            foreach (var t in callTiers.Skip(1))
                ListCard("t-" + TierClass(t), Display(t) + "s", Display(t) + "s, highest score first. Select an account for its full record.", rows.Where(r => r.Scored && r.Tier == t).ToList(), false, true);
            sb.Append("</section>");

            // ---------- Accounts: the company register ----------
            sb.Append("<section class='view' id='accounts' data-view='accounts' aria-labelledby='h-ac' hidden>" + Head("h-ac", "Accounts"));
            string Th(string label, string type, bool right = false, string sort = null) => type == null
                ? "<th scope='col'" + (right ? " class='r'" : "") + ">" + label + "</th>"
                : "<th scope='col' data-type='" + type + "'" + (right ? " class='r'" : "") + (sort != null ? " aria-sort='" + sort + "'" : "") + "><button type='button'>" + label + "</button></th>";
            sb.Append("<div class='card'>" + CardHead("Company register", rows.Count, "Every business customer in this review. Select a company for its profile; select a column heading to sort.", FilterMenu("t-reg", clsOptions, rows.Count)));
            sb.Append("<div class='tbl'><table class='grid reg' id='t-reg' data-sort><colgroup><col class='c-acct'><col class='c-sector'><col class='c-owner'><col class='c-dur'><col class='c-due'><col class='c-bill'><col class='c-notes'></colgroup><thead><tr>"
                + Th("Company", "text", false, "ascending") + Th("Sector", "text") + Th("Account manager", "text") + Th("Contract", "num") + Th("Due", "num") + Th("Annual value", "num", true) + Th("Notes", null) + "</tr></thead><tbody>");
            foreach (var r in rows.OrderBy(r => r.A.Result.Name, StringComparer.OrdinalIgnoreCase))
            {
                var c = r.A.Crm; int months = Months(c);
                var notes = Notes(r.A);
                string dueSub = c == null ? "" : (c.ContractStatus ?? "").StartsWith("Expired", StringComparison.OrdinalIgnoreCase) ? "Expired, month-to-month"
                    : TryDate(c.ContractEnd, out var end) && TryDate(r.A.PreparedOn, out var asOf) ? ((end - asOf).Days >= 0 ? "In " + (end - asOf).Days + " days" : "Ended " + (asOf - end).Days + " days ago") : "";
                sb.Append("<tr" + (Dr(r) ? " data-prof='" + H(r.Id) + "'" : "") + " data-cls='" + TierClass(r.Tier) + "'>"
                    + "<td data-v='" + H(r.A.Result.Name) + "'>" + NameCell(r, Listed(r), "p", Cls(r.Tier), Dr(r)) + "</td>"
                    + "<td data-v='" + H(c?.Segment ?? "") + "'>" + (c != null ? H(c.Segment) : "<span class='na'>Not in Arunika</span>") + "</td>"
                    + "<td data-v='" + H(r.A.Result.Manager) + "'>" + H(r.A.Result.Manager) + "</td>"
                    + "<td data-v='" + months + "'>" + (months > 0 ? H(Duration(months)) + "<span class='sub'>Since " + H(MonthYear(c.ContractStart)) + "</span>" : "<span class='na'>Not recorded</span>") + "</td>"
                    + "<td data-v='" + H(c?.ContractEnd?.Replace("-", "") ?? "0") + "' class='num'>" + (c != null ? H(DayYear(c.ContractEnd)) + (dueSub.Length > 0 ? "<span class='sub'>" + H(dueSub) + "</span>" : "") : "<span class='na'>Not recorded</span>") + "</td>"
                    + "<td class='r num' data-v='" + r.Billing + "'>" + (r.Billing > 0 ? H(Idr(r.Billing)) : "<span class='na'>Not in Arunika</span>") + "</td>"
                    + "<td>" + (notes.Count > 0 ? H(notes[0].Text.Replace("\n", " ")) + (notes.Count > 1 ? "<span class='sub'>" + (notes.Count - 1) + " more in the profile</span>" : "") : "<span class='na'>" + (r.Scored ? "No notes" : "No answers yet") + "</span>") + "</td></tr>");
            }
            sb.Append("</tbody></table>" + Empty("t-reg") + "</div></div></section>");

            // ---------- Playbook check: what it is for, the result, the proof, the rules ----------
            sb.Append("<section class='view' id='playbook' data-view='playbook' aria-labelledby='h-pb' hidden>" + Head("h-pb", "Playbook check"));
            int nTests = check?.Results.Count ?? 0, nWrong = check?.Mismatches.Count ?? 0;
            sb.Append("<div class='card pb-hero'><p class='pb-q'>Before it scores a single customer, Keepwell tests its own rules.</p>"
                + "<p class='pb-note'>The commercial team wrote down the right tier for " + nTests + " sample accounts. Every run scores those first; if even one comes out wrong, the run stops.</p>");
            if (check != null)
                sb.Append("<div class='pb-row'><div class='pb-n'><b>" + nTests + "</b><span>test accounts</span></div><div class='pb-n'><b>" + (nTests - nWrong) + "</b><span>came out right</span></div>"
                    + "<div class='pb-n " + (check.Passed ? "ok" : "fail") + "'><b>" + (check.Passed ? "Safe" : "Stopped") + "</b><span>" + (check.Passed ? nTests + " of " + nTests + " test accounts classified as expected" : "wrong for " + H(string.Join(", ", check.Mismatches.Select(m => m.AccountId)))) + "</span></div></div>");
            sb.Append("</div><div class='pb-grid'>");
            if (guard != null)
            {
                sb.Append("<div class='card pb'>" + CardHead("Does the check really catch mistakes?", -1, "Control test: every run, the robot also tries a copy of the playbook with one value changed on purpose. If the check didn't stop that copy, it couldn't be trusted.")
                    + "<ol class='story'>"
                    + "<li><span class='st-n'>1</span><p class='st-h'>We change one number on purpose</p><p>Rule " + H(guard.Rule) + ": " + H(GuardSignal(guard.Signal)) + " <s>" + H(guard.Live) + "</s> <b class='bad'>" + H(guard.Planted) + "</b> days</p></li>"
                    + "<li><span class='st-n'>2</span><p class='st-h'>" + guard.Named.Count + " test accounts come out wrong</p><p>" + string.Join(", ", guard.Named.Select(m => H(m.AccountId) + " " + H(m.Expected.ToLowerInvariant()) + " → " + H(m.Got.ToLowerInvariant()))) + "</p></li>"
                    + "<li class='ok'><span class='st-n'>3</span><p class='st-h'>The check stops the run</p><p>Nobody is scored or contacted with the broken copy.</p></li>"
                    + "</ol></div>");
            }
            sb.Append("<div class='card pb'>" + CardHead("The playbook today", -1, "The rules come from the commercial team's playbook file; the robot only checks and applies them.")
                + "<dl class='facts'><dt>Scoring rules</dt><dd>" + book.Rules.Count(r => r.Points > 0) + "<span class='sub'>plus " + book.Rules.Count(r => r.Points == 0) + " discussion points that never change the tier</span></dd>"
                + "<dt>Tiers</dt><dd><ul class='tierl'>" + string.Concat(ordered.Select((t, i) => "<li>" + Cls(t.Name) + "<span class='sub'>" + t.FromPoints + (i + 1 < ordered.Count ? "–" + (ordered[i + 1].FromPoints - 1) : "+") + " points</span></li>").Reverse()) + "</ul></dd>"
                + "<dt>File check</dt><dd>" + (book.Flags.Count == 0 ? "No problems found" : H(string.Join("; ", book.Flags))) + "</dd></dl>"
                + "<p class='c-foot'><a href='#scoring'>How scoring works, step by step</a></p></div></div></section>");

            // ---------- How scoring works: the playbook as steps, opened one at a time ----------
            sb.Append("<section class='view' id='scoring' data-view='scoring' aria-labelledby='h-sc' hidden>" + Head("h-sc", "How scoring works"));
            sb.Append("<div class='card flow-c'><div class='flow-bar'><p>Every account goes through these six steps, in order.</p><span class='flow-btns'><button type='button' class='kw-btn ghost' id='flow-all'>Open all</button></span></div><ol class='flow' id='flow'>");
            string FlowStep(int n, string title, string summary, string body, string cls = "") =>
                "<li class='fs" + (cls.Length > 0 ? " " + cls : "") + "'><button type='button' class='fs-h' aria-expanded='false' aria-controls='fs-" + n + "'><span class='fs-n'>" + n + "</span><span class='fs-t'><b>" + title + "</b><span class='sub'>" + summary + "</span></span><span class='fs-c' aria-hidden='true'></span></button>"
                + "<div class='fs-b' id='fs-" + n + "'><div class='fs-in'>" + body + "</div></div></li>";
            string Plain(SignalDef s) => string.IsNullOrEmpty(s?.Meaning) ? s?.Name.Replace('_', ' ') : s.Meaning.Split(new[] { ". " }, StringSplitOptions.None)[0].TrimEnd('.');
            var how = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Arunika Accounts"] = "The robot reads the account's card on the Accounts screen.",
                ["Arunika Tickets"] = "The robot reads the customer's tickets on the Tickets screen.",
                ["Account manager"] = "Answered in the review questionnaire (a link by email, a reminder if there's no answer).",
                ["Client survey"] = "From the client's own survey, when there is one."
            };
            var srcHtml = string.Concat(book.Signals.GroupBy(s => s.Source).Select(g => "<div class='fsrc' tabindex='0'><b>" + H(g.Key) + "</b>" + (how.TryGetValue(g.Key, out var hw) ? "<p class='fhow'>" + H(hw) + "</p>" : "")
                + "<ul>" + string.Concat(g.Select(s => "<li>" + H(Plain(s)) + (s.Required ? "" : " <span class='na'>optional</span>") + "</li>")) + "</ul></div>"));
            sb.Append(FlowStep(1, "Read the signals", H(string.Join(", ", book.Signals.Select(s => s.Source).Distinct())),
                "<p>Every quarter, for every account; a new complaint between quarters re-scores just that account.</p><div class='fsrcs'>" + srcHtml + "</div>"));
            sb.Append(FlowStep(2, "Anything missing?", "If a required signal is missing, a person fixes it first", "<p>Checked before any points are added, including a value outside its allowed range. The account goes to a person and comes back on the next run. It is never scored as zero.</p>", "person"));
            var scoring = book.Rules.Where(r => r.Points > 0).ToList();
            sb.Append(FlowStep(3, "Add up the points", scoring.Count + " rules; each one that fires adds its points",
                "<table class='grid mini fr'><thead><tr><th scope='col'>Rule</th><th scope='col'>Fires when</th><th scope='col' class='r'>Points</th></tr></thead><tbody>"
                + string.Concat(scoring.Select(r => "<tr><td class='mono'>" + H(r.Id) + "</td><td>" + H(r.Why) + (string.IsNullOrEmpty(r.AtLeastTier) ? "" : "<span class='sub'>Always at least " + H(r.AtLeastTier.ToLowerInvariant()) + "</span>") + "</td><td class='r num'>+" + r.Points + "</td></tr>"))
                + "</tbody></table>"
));
            sb.Append(FlowStep(4, "Points pick the tier", H(Bands()) + " points",
                "<div class='ftiers'>" + string.Concat(ordered.AsEnumerable().Reverse().Select(t => "<div>" + Cls(t.Name) + "<span class='sub'>" + t.FromPoints + "+ points · " + H(t.Action) + "</span></div>")) + "</div>"));
            sb.Append(FlowStep(5, "Prepare the call", string.Join(" or ", callTiers.Select(t => H(Display(t).ToLowerInvariant()))) + ": a brief, an email and a call in both calendars",
                "<p>The director gets a brief for the review call (complaint history, what the account manager prepares, a checklist, the account manager's answers word for word); the account manager gets the preparation list by email. The robot books the first half hour free for both. It never proposes a discount; people decide in the call.</p>"
                + (book.Authority.Count > 0 ? "<p class='fr-n'>Discount authority, for reference: " + H(string.Join(" · ", book.Authority.Select(x => x.Key + " up to " + x.Value + "%"))) + ". Above that, the business unit director decides.</p>" : "")));
            sb.Append(FlowStep(6, "Record the outcome", "The director records the decision in Action Center",
                "<p>After the call: the checklist, the agreed action (renew as is, renegotiate, escalate or no action), an owner and a due date. The robot then closes the register record, adds notes to the review board and refreshes this dashboard.</p>", "last"));
            sb.Append("</ol></div></section>");
            sb.Append("</main></div>");

            // Drawer (a modal dialog) + per-account templates: d- the risk record, p- the company profile.
            sb.Append("<div class='viewer' id='viewer' role='dialog' aria-modal='true' aria-labelledby='viewer-t' hidden><div class='v-bar'><span id='viewer-t'>Account brief</span><a class='kw-btn ghost' id='viewer-pdf' href='#' download>Download PDF</a><button type='button' class='close v-close' id='viewer-close' aria-label='Close the brief'>×</button></div><iframe id='viewer-f' title='Account brief'></iframe></div>");
            sb.Append("<div class='scrim' id='scrim'></div><aside class='drawer' id='drawer' role='dialog' aria-modal='true' aria-labelledby='drawer-title' aria-hidden='true' inert><button type='button' class='close' id='close' aria-label='Close'>×</button><div id='drawer-body'></div></aside>");
            foreach (var r in rows)
            {
                var pr = profiles.TryGetValue(r.Id, out var pp) ? pp : null;
                if (!HasDrawer(r, pr)) continue;
                sb.Append("<template id='d-" + H(r.Id) + "'>" + Drawer(r, pr, Listed(r), ar.TryGetValue(r.Id, out var notes) ? notes : null, calls.TryGetValue(r.Id, out var cl) ? cl : null) + "</template>");
            }
            sb.Append("<script>" + Js + "</script></body></html>");
            return sb.ToString();
        }

        // Score with a small bar; ticks mark the tier thresholds.
        static string Score(Row r, Playbook book, int axisMax)
        {
            if (!r.Scored) return "<span class='na'>Not scored</span>";
            var p = r.A.Result.Points;
            var marks = string.Concat(book.Tiers.Where(t => t.FromPoints > 0).Select(t => "<i style='left:" + F(t.FromPoints * 100.0 / axisMax) + "%'></i>"));
            return "<span class='score'><span class='track' aria-hidden='true'>" + marks + "<span class='fill " + TierClass(r.Tier) + "' style='width:" + F(Math.Max(p > 0 ? 3 : 0, p * 100.0 / axisMax)) + "%'></span></span><b>" + p + "</b></span>";
        }

        // The risk record for one account, shown in the drawer: classification and status, the next action (the focal
        // point), why it was flagged, the facts from the systems, what the account manager said, and after the call.
        // Whether an account has anything to show in a drawer: scored, in Arunika Accounts, or with a company profile.
        // An account with nothing on record (ENT-2048 in the demo) opens no drawer; its row says why instead.
        static bool HasDrawer(Row r, Profile p) => r.Scored || r.A.Crm != null || p != null;

        // One drawer per account, action first: what to do next (and when the call is), why (the reasons with their
        // source), what to raise in the call, what was agreed after it, what the account manager said, the contract in one
        // line, then the company (director, level of contact, revenue, annual report). No score: the tier says it.
        static string Drawer(Row row, Profile p, bool listed, List<AnnualReportNote> report, ReviewCalls.Call call)
        {
            var a = row.A; var r = a.Result; var id = r.AccountId; var rec = row.Rec; var c = a.Crm;
            var sb = new StringBuilder();
            string Src(string text) => "<span class='src'>" + H(text) + "</span>";
            sb.Append("<p class='dmeta'><span class='mono'>" + H(id) + "</span>" + (c != null ? " · " + H(c.Segment) : "") + " · " + H(r.Manager) + (listed ? " · Listed" : "") + "</p>");
            sb.Append("<h2 id='drawer-title'>" + H(r.Name) + "</h2><p class='dtags'>" + Cls(row.Tier) + St(row.Status) + "</p>");

            // Next: the one thing to do. A booked call that already happened means: record the outcome.
            string next = row.Next, sub = null;
            if (call != null && row.Stage == "call")
            {
                var start = call.Start.ToOffset(CallSlots.Jakarta);
                var t = start.ToString("ddd d MMM, HH:mm", CultureInfo.InvariantCulture);
                if (start < DateTimeOffset.Now) { next = "Record the outcome in Action Center"; sub = "The review call was " + t + "."; }
                else { next = "Review call " + t; sub = row.Next; }
            }
            sb.Append("<div class='dnext'><p class='dl'>Next</p><p class='dn'>" + H(next) + "</p>" + (sub != null ? "<p class='ds'>" + H(sub) + "</p>" : "")
                + "<p class='ds'>" + H(row.Who) + (row.Stage == "done" && row.Due.Length > 0 ? ", agreed owner" : ", account manager") + "</p>");
            var links = new List<string>();
            if (File.Exists(PipelineSteps.Resolve("output/account_risk/briefs/" + id + "_brief.html")))
                links.Add("<a class='kw-btn' href='briefs/" + id + "_brief.html' data-brief='" + H(id) + "'>" + IcoDoc + "Open the brief</a>");
            else if (File.Exists(PipelineSteps.Resolve("output/account_risk/briefs/" + id + "_brief.pdf"))) links.Add("<a class='kw-btn' href='briefs/" + id + "_brief.pdf' target='_blank' rel='noopener'>Open the brief</a>");
            if (File.Exists(PipelineSteps.Resolve("output/account_risk/boards/" + id + "_board.html"))) links.Add("<a class='kw-btn ghost' href='boards/" + id + "_board.html'>" + IcoBoard + "Review board</a>");
            if (call != null && row.Stage == "call" && !string.IsNullOrEmpty(call.Link) && call.End > DateTimeOffset.Now)
                links.Add("<a class='kw-btn ghost' href='" + H(call.Link) + "' target='_blank' rel='noopener'>Join the call</a>");
            // Idea 1: the call's notes doc, until the outcome is recorded (the robot drafts the outcome form from it).
            if (call != null && row.Stage == "call" && !string.IsNullOrEmpty(call.Notes))
                links.Add("<a class='kw-btn ghost' href='" + H(call.Notes) + "' target='_blank' rel='noopener'>" + IcoDoc + "Call notes</a>");
            sb.Append((links.Count > 0 ? "<div class='dlinks'>" + string.Join("", links) + "</div>" : "") + "</div>");

            // After the call: what was agreed.
            if (rec != null && rec.Status == ReviewRecord.OutcomeRecorded)
            {
                sb.Append("<h3>Agreed in the call</h3><dl class='dfacts'><dt>Decision</dt><dd><b>" + H(rec.AgreedAction) + "</b>" + (rec.AgreedAction == "No action" ? "" : "<span class='sub'>Owner " + H(rec.Owner) + " · due " + H(Day(rec.DueDate)) + "</span>") + "</dd>");
                if (!string.IsNullOrEmpty(rec.Note)) sb.Append("<dt>Director's note</dt><dd class='quote'>&ldquo;" + H(rec.Note.Replace("\n", " ")) + "&rdquo;</dd>");
                if (rec.Checklist.Count > 0)
                    sb.Append("<dt>Checklist</dt><dd>" + rec.Checklist.Count(x => x.Done) + " of " + rec.Checklist.Count + " done<ul class='todo'>" + string.Join("", rec.Checklist.Select(x => "<li class='" + (x.Done ? "y" : "n") + "'>" + H(x.Text) + "</li>")) + "</ul></dd>");
                if (!string.IsNullOrEmpty(rec.SignedOffBy)) sb.Append("<dt>Signed off by</dt><dd>" + H(rec.SignedOffBy) + "</dd>");
                sb.Append("</dl>");
            }

            // Why: the reasons that scored, biggest first, each with where it came from.
            string First(string s) { s = s ?? ""; int i = s.IndexOf(". ", StringComparison.Ordinal); return (i > 0 ? s.Substring(0, i) : s).TrimEnd('.') + "."; }
            var reasons = r.Hits.Where(h => !h.IsDiscussion).OrderByDescending(h => h.Points).Take(3).ToList();
            sb.Append("<h3>Why</h3>");
            if (!row.Scored) sb.Append("<p>" + H("Not scored. " + string.Join(" ", r.Problems)) + "</p><p class='dnote'>A person checks the account; it is never scored as zero.</p>");
            else if (reasons.Count == 0) sb.Append("<p class='muted'>No rule triggered this quarter.</p>");
            else sb.Append("<ul class='why'>" + string.Concat(reasons.Select(h => "<li>" + H(First(string.IsNullOrWhiteSpace(h.Insight) ? h.Why : h.Insight)) + Src(h.Source == "Account manager" ? "Account manager's answers" : h.Source) + "</li>")) + "</ul>");
            if (a.Change != null && a.Change.Direction != ReviewChange.First) sb.Append("<p class='dnote'>" + H(Since(a)) + ".</p>");

            // To raise in the call: the discussion points (0 points) and any reason beyond the top three.
            var raise = r.Hits.Where(h => h.IsDiscussion).Concat(r.Hits.Where(h => !h.IsDiscussion).OrderByDescending(h => h.Points).Skip(3)).ToList();
            if (raise.Count > 0 && row.Stage != "done")
                sb.Append("<h3>Raise in the call</h3><ul class='why'>" + string.Concat(raise.Select(h => "<li>" + H(First(string.IsNullOrWhiteSpace(h.Insight) ? h.Why : h.Insight)) + "</li>")) + "</ul>");

            // What the account manager said, in their words.
            var notes = Notes(a);
            var context = (a.Context ?? new List<ContextAnswer>()).Where(x => !string.IsNullOrWhiteSpace(x.Answer)).ToList();
            if (notes.Count > 0 || context.Count > 0)
            {
                sb.Append("<h3>" + H(r.Manager) + " said</h3><div class='quotes'>");
                foreach (var n in notes) sb.Append("<blockquote class='qcard'><p>" + H(n.Text.Replace("\n", " ")) + "</p></blockquote>");
                sb.Append("</div>");
                if (context.Count > 0) sb.Append("<dl class='dfacts qa'>" + string.Concat(context.Select(x => "<dt>" + H((x.Text ?? "").TrimEnd(':', ' ', '?') + "?") + "</dt><dd>" + H(x.Answer) + "</dd>")) + "</dl>");
            }

            // Contract and billing in one line.
            sb.Append("<h3>Contract</h3>");
            if (c != null)
            {
                int months = Months(c);
                string left = TryDate(c.ContractEnd, out var end) && TryDate(a.PreparedOn, out var asOf) ? ((end - asOf).Days >= 0 ? "ends in " + (end - asOf).Days + " days" : "ended " + (asOf - end).Days + " days ago") : "";
                sb.Append("<p class='dline'>" + (months > 0 ? H(Duration(months)) + " · " : "") + "ends " + H(DayYear(c.ContractEnd)) + (left.Length > 0 ? " (" + H(left) + ")" : "") + " · <b class='num'>" + H(Idr(row.Billing)) + "</b> a year</p>"
                    + "<p class='dnote'>" + H(c.Products) + ". " + H(c.ContractStatus) + ".</p>");
            }
            else sb.Append("<p class='muted'>Not in Arunika Accounts.</p>");

            // The company: the people as avatars (role on hover or focus), our level of contact, the financials folded away.
            sb.Append("<h3>Company</h3>");
            var people = new List<(string Name, string Role)>();
            if (p?.Director != null) people.Add((p.Director, (p.DirectorTitle ?? "Director") + (p.Real ? " · Annual report 2025" + (p.DirectorPage.HasValue ? ", p. " + p.DirectorPage : "") : " · Demo data")));
            people.Add((r.Manager, "Account manager, Arunika"));
            sb.Append("<ul class='ppl'>" + string.Concat(people.Select(x => "<li class='pp' tabindex='0'><span class='pav' aria-hidden='true'>" + H(Initials(x.Name)) + "</span><span class='pn'>" + H(x.Name) + "</span><span class='pr' role='tooltip'>" + H(x.Role) + "</span></li>")) + "</ul>");
            var contact = Contact(a);
            sb.Append("<p class='dline'>Our contact: " + (contact != null ? "<b>" + H(contact) + "</b>" + Src("from " + r.Manager + "'s answers") : "<span class='na'>not answered yet</span>") + "</p>");
            if (p != null && p.RevenueB.Count > 0)
                sb.Append("<details class='fin-d'><summary>Financials " + H(p.RevenueB.Keys.First()) + " to " + H(p.RevenueB.Keys.Last()) + "<span class='fold-c' aria-hidden='true'></span></summary>" + FinChart(p)
                    + "<p class='dnote'>" + (p.Real ? "From the company's 2025 annual report" + (p.RevenuePage.HasValue ? ": revenue p. " + p.RevenuePage : "") + (p.EbitPage.HasValue ? ", " + H((p.EbitLabel ?? "EBIT").ToLowerInvariant()) + " p. " + p.EbitPage : "") + (p.LiabilitiesPage.HasValue ? ", liabilities p. " + p.LiabilitiesPage : "") + "." : "Demo data.") + "</p></details>");
            if (report != null && report.Count > 0)
                sb.Append("<div data-slot='annual-report' class='quotes'>" + string.Concat(report.Select(n => "<blockquote class='qcard ar'><p>" + H(n.Text) + "</p>" + (string.IsNullOrEmpty(n.Source) ? "" : "<footer>" + H(n.Source) + "</footer>") + "</blockquote>")) + "</div>");
            // TODO (after the hackathon): connect a company-data provider; until then the button stays visibly locked.
            sb.Append("<div class='lock'><button type='button' class='kw-btn ghost' disabled aria-describedby='lock-" + H(id) + "'>" + IcoLock + "Purchase to update</button>"
                + "<p id='lock-" + H(id) + "'>Locked in this demo. A paid company-data feed would refresh the director and the financials.</p></div>");
            if (p != null && p.Real) sb.Append("<p class='dnote'>A real listed company: its director and financials come from its own annual report; the Arunika contract and notes are demo data.</p>");
            return sb.ToString();
        }

        static string Initials(string name) => string.Concat((name ?? "").Replace("PT ", "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));

        // One chart: revenue and EBIT as grouped bars (left scale), total liabilities as a line over them on its own
        // right-hand scale (it runs several times revenue, so a shared scale would flatten the bars). Hovering or focusing
        // a year shows all three values for that year. Revenue ink, EBIT thread green, liabilities slate.
        static string FinChart(Profile p)
        {
            var years = p.RevenueB.Keys.ToList();
            bool hasE = p.EbitB.Count > 0, hasL = p.LiabilitiesB.Count > 0;
            if (!hasE && !hasL) return RevenueChart(p);
            string N(double v) => v.ToString("#,0", CultureInfo.InvariantCulture);
            string label = p.EbitLabel ?? "EBIT";
            const int W = 460, Hh = 210, left = 8, right = 52, top = 18, baseY = 176;
            double plot = W - left - right, slot = plot / years.Count, bw = Math.Min(32, slot / 3.6);
            double maxB = years.SelectMany(y => new[] { p.RevenueB.GetValueOrDefault(y), p.EbitB.GetValueOrDefault(y) }).Max() * 1.08;
            double YB(double v) => baseY - (baseY - top) * v / maxB;
            double maxL = hasL ? p.LiabilitiesB.Values.Max() * 1.08 : 1;
            double YL(double v) => baseY - (baseY - top) * v / maxL;
            var sb = new StringBuilder("<figure class='fin3'><p class='lgd'><span><i class='k rev'></i>Revenue</span>" + (hasE ? "<span><i class='k ebit'></i>" + H(label) + "</span>" : "") + (hasL ? "<span><i class='k liab'></i>Total liabilities (right scale)</span>" : "") + "</p>");
            sb.Append("<svg viewBox='0 0 " + W + " " + Hh + "' role='img' aria-label='" + H("IDR billions. " + string.Join("; ", years.Select(y => y + ": revenue " + N(p.RevenueB.GetValueOrDefault(y)) + (hasE ? ", " + label + " " + N(p.EbitB.GetValueOrDefault(y)) : "") + (hasL && p.LiabilitiesB.ContainsKey(y) ? ", total liabilities " + N(p.LiabilitiesB[y]) : "")))) + "'>");
            sb.Append("<line x1='" + left + "' x2='" + (W - right) + "' y1='" + baseY + "' y2='" + baseY + "' class='base'/>");
            if (hasL) foreach (var f in new[] { 0.0, 0.5, 1.0 }) { double v = maxL / 1.08 * f; sb.Append("<text class='ax' x='" + (W - right + 6) + "' y='" + F(YL(v) + 4) + "'>" + N(v) + "</text>"); }
            double Cx(int i) => left + slot * i + slot / 2;
            for (int i = 0; i < years.Count; i++)
            {
                var y = years[i]; double cx = Cx(i), rv = p.RevenueB.GetValueOrDefault(y);
                sb.Append("<rect class='b-rev' x='" + F(hasE ? cx - bw - 2 : cx - bw / 2) + "' y='" + F(YB(rv)) + "' width='" + F(bw) + "' height='" + F(baseY - YB(rv)) + "' rx='3'/>");
                if (hasE && p.EbitB.TryGetValue(y, out var ev)) sb.Append("<rect class='b-ebit' x='" + F(cx + 2) + "' y='" + F(YB(ev)) + "' width='" + F(bw) + "' height='" + F(Math.Max(1, baseY - YB(ev))) + "' rx='3'/>");
                sb.Append("<text class='yr' x='" + F(cx) + "' y='" + (baseY + 20) + "'>" + y + "</text>");
            }
            if (hasL)
            {
                var pts = years.Select((y, i) => (y, i)).Where(t => p.LiabilitiesB.ContainsKey(t.y)).Select(t => F(Cx(t.i)) + "," + F(YL(p.LiabilitiesB[t.y])));
                sb.Append("<polyline class='l-liab' points='" + string.Join(" ", pts) + "'/>");
                for (int i = 0; i < years.Count; i++) if (p.LiabilitiesB.TryGetValue(years[i], out var lv)) sb.Append("<circle class='d-liab' cx='" + F(Cx(i)) + "' cy='" + F(YL(lv)) + "' r='4.5'/>");
            }
            // One hover/focus zone per year, with a small box listing that year's three values.
            for (int i = 0; i < years.Count; i++)
            {
                var y = years[i]; double cx = Cx(i), bx = Math.Min(Math.Max(cx - 104, 2), W - 210);
                var lines = new List<string> { "Revenue " + N(p.RevenueB.GetValueOrDefault(y)) };
                if (hasE && p.EbitB.TryGetValue(y, out var ev2)) lines.Add(label + " " + N(ev2));
                if (hasL && p.LiabilitiesB.TryGetValue(y, out var lv2)) lines.Add("Liabilities " + N(lv2));
                sb.Append("<g class='yz' tabindex='0' aria-label='" + H(y + ": " + string.Join(", ", lines) + " (IDR billions)") + "'><rect class='hit' x='" + F(left + slot * i) + "' y='0' width='" + F(slot) + "' height='" + baseY + "'/>"
                    + "<g class='tt'><rect x='" + F(bx) + "' y='2' width='208' height='" + (24 + lines.Count * 17) + "' rx='8'/><text x='" + F(bx + 12) + "' y='20' class='tt-h'>" + y + " · IDR B</text>"
                    + string.Concat(lines.Select((l, k) => "<text x='" + F(bx + 12) + "' y='" + (38 + k * 17) + "'>" + H(l) + "</text>")) + "</g></g>");
            }
            sb.Append("</svg></figure>");
            return sb.ToString();
        }

        // Three years of revenue as one series of bars (IDR billions), each bar labelled with its value; the latest year
        // in ink, earlier years in slate. One hue, no legend (the heading names the series).
        static string RevenueChart(Profile p)
        {
            var years = p.RevenueB.ToList();
            double max = years.Max(y => y.Value);
            const int W = 360, Hh = 150, top = 22, baseY = 122, bw = 64;
            double gap = (W - years.Count * bw) / (double)(years.Count + 1);
            string N(double v) => v.ToString("#,0", CultureInfo.InvariantCulture);
            var sb = new StringBuilder("<figure class='fin'><svg viewBox='0 0 " + W + " " + Hh + "' role='img' aria-label='Revenue, IDR billions: "
                + H(string.Join(", ", years.Select(y => y.Key + " " + N(y.Value)))) + "'>");
            sb.Append("<line x1='0' x2='" + W + "' y1='" + baseY + "' y2='" + baseY + "' class='base'/>");
            for (int i = 0; i < years.Count; i++)
            {
                double h = Math.Max(2, (baseY - top) * years[i].Value / max), x = gap + i * (bw + gap), y = baseY - h;
                string cls = i == years.Count - 1 ? "bar now" : "bar";
                string r = F(Math.Min(4, h));
                sb.Append("<g><title>" + years[i].Key + ": IDR " + N(years[i].Value) + " B</title>"
                    + "<path class='" + cls + "' d='M" + F(x) + " " + baseY + "V" + F(y + Math.Min(4, h)) + "q0 -" + r + " " + r + " -" + r + "H" + F(x + bw - Math.Min(4, h)) + "q" + r + " 0 " + r + " " + r + "V" + baseY + "Z'/>"
                    + "<text x='" + F(x + bw / 2.0) + "' y='" + F(y - 7) + "' class='v'>" + N(years[i].Value) + "</text>"
                    + "<text x='" + F(x + bw / 2.0) + "' y='" + (baseY + 19) + "' class='yr'>" + years[i].Key + "</text></g>");
            }
            sb.Append("</svg>");
            if (years.Count >= 2)
            {
                double prev = years[years.Count - 2].Value, now = years[years.Count - 1].Value, ch = prev == 0 ? 0 : (now - prev) / prev * 100;
                sb.Append("<figcaption>Revenue, IDR billions. " + years[years.Count - 1].Key + ": " + (ch >= 0 ? "up " : "down ") + Math.Abs(ch).ToString("0.0", CultureInfo.InvariantCulture) + "% on " + years[years.Count - 2].Key + ".</figcaption>");
            }
            return sb.Append("</figure>").ToString();
        }

        // Drawer: a modal dialog (focus moves in, page inert, Escape/scrim/Close shut it, focus returns). It shows either
        // an account's risk record (d-) or its company profile (p-); the button at the bottom swaps between the two.
        // Register: column headings sort the rows (numbers start high to low, text A to Z; aria-sort updated).
        // Filters: one classification at a time; a table with no match shows its empty line.
        // Sidebar: the button collapses it to icons and back, and the choice is remembered (labels stay for screen readers).
        // Theme: the button switches light/dark and remembers the choice; without one the system setting decides.
        const string Js = @"
(function(){
  var dr=document.getElementById('drawer'), sc=document.getElementById('scrim'), body=document.getElementById('drawer-body'), page=document.getElementById('page'), back=null, root=document.documentElement;
  var views=[].slice.call(document.querySelectorAll('.view')), links=[].slice.call(document.querySelectorAll('.side a[data-view]'));
  function show(v){ if(!views.some(function(s){return s.id===v;})) v='overview';
    views.forEach(function(s){ s.hidden = s.id!==v; });
    links.forEach(function(a){ if(a.getAttribute('data-view')===v) a.setAttribute('aria-current','page'); else a.removeAttribute('aria-current'); });
    window.scrollTo(0,0); }
  function route(){ var h=location.hash.slice(1); if(/^ENT-/.test(h)){ show('overview'); open('d-'+h); } else show(h||'overview'); }
  function fill(key){ var t=document.getElementById(key); if(!t) return false; body.innerHTML=t.innerHTML; dr.scrollTop=0; return true; }
  function open(key){ if(!fill(key)) return; if(!dr.classList.contains('open')) back=document.activeElement; dr.removeAttribute('inert'); dr.setAttribute('aria-hidden','false'); dr.classList.add('open'); sc.classList.add('open'); page.setAttribute('inert',''); document.body.classList.add('locked'); var tt=document.getElementById('drawer-title'); if(tt){ tt.setAttribute('tabindex','-1'); tt.focus(); } else document.getElementById('close').focus(); }
  function close(){ if(!dr.classList.contains('open')) return; dr.classList.remove('open'); sc.classList.remove('open'); dr.setAttribute('aria-hidden','true'); dr.setAttribute('inert',''); page.removeAttribute('inert'); document.body.classList.remove('locked'); if(back&&back.focus) back.focus(); back=null; }
  document.addEventListener('click',function(e){
    var sw=e.target.closest('[data-swap]'); if(sw&&dr.contains(sw)){ fill(sw.getAttribute('data-swap')); document.getElementById('close').focus(); return; }
    if(dr.contains(e.target)) return;
    var p=e.target.closest('[data-prof]'); if(p){ e.preventDefault(); open('d-'+p.getAttribute('data-prof')); return; }
    var t=e.target.closest('[data-acct]'); if(t){ e.preventDefault(); open('d-'+t.getAttribute('data-acct')); } });
  document.addEventListener('keydown',function(e){ if(e.key==='Escape') close(); });
  sc.addEventListener('click',close); document.getElementById('close').addEventListener('click',close);
  window.addEventListener('hashchange',route); route();
  [].forEach.call(document.querySelectorAll('table[data-sort] th button'),function(b){ b.addEventListener('click',function(){
    var th=b.parentNode, table=th.closest('table'), i=[].indexOf.call(th.parentNode.children,th), num=th.getAttribute('data-type')==='num';
    var cur=th.getAttribute('aria-sort'), dir=cur==='descending'?'ascending':cur==='ascending'?'descending':(num?'descending':'ascending');
    [].forEach.call(table.querySelectorAll('th[aria-sort]'),function(h){ h.removeAttribute('aria-sort'); }); th.setAttribute('aria-sort',dir);
    var tb=table.tBodies[0], rows=[].slice.call(tb.rows);
    rows.sort(function(a,c){ var x=a.cells[i].getAttribute('data-v'), y=c.cells[i].getAttribute('data-v'); var d=num?(parseFloat(x)-parseFloat(y)):x.localeCompare(y); return dir==='ascending'?d:-d; });
    rows.forEach(function(r){ tb.appendChild(r); });
  }); });
  // Busy day: '+N more' shows the remaining cards.
  var mb=document.getElementById('acts-btn'); if(mb) mb.addEventListener('click',function(){ var m=document.getElementById('acts-more'); m.hidden=false; mb.hidden=true; var f=m.querySelector('a'); if(f) f.focus(); });
  // The brief opens inside Keepwell (its HTML), with the PDF one click away; Close or Escape returns to the drawer.
  var vw=document.getElementById('viewer'), vf=document.getElementById('viewer-f'), vback=null;
  function vOpen(id,from){ vf.src='briefs/'+id+'_brief.html'; document.getElementById('viewer-pdf').href='briefs/'+id+'_brief.pdf'; document.getElementById('viewer-t').textContent='Account brief, '+id; vback=from; vw.hidden=false; dr.setAttribute('inert',''); document.getElementById('viewer-close').focus(); }
  function vClose(){ if(vw.hidden) return false; vw.hidden=true; vf.src='about:blank'; dr.removeAttribute('inert'); if(vback&&vback.focus) vback.focus(); return true; }
  document.getElementById('viewer-close').addEventListener('click',vClose);
  document.addEventListener('click',function(e){ var b=e.target.closest('[data-brief]'); if(b){ e.preventDefault(); vOpen(b.getAttribute('data-brief'),b); } },true);
  document.addEventListener('keydown',function(e){ if(e.key==='Escape'&&vClose()){ e.stopImmediatePropagation(); } },true);
  // Filter menu: the funnel button opens a short list; picking one filters the table and closes the menu.
  [].forEach.call(document.querySelectorAll('.fm'),function(m){ var id=m.getAttribute('data-for'), tbl=document.getElementById(id), empty=document.getElementById(id+'-empty');
    var btn=m.querySelector('.fm-b'), pop=m.querySelector('.fm-p'), cur=m.querySelector('.fm-cur'), items=[].slice.call(pop.querySelectorAll('[role=menuitemradio]'));
    function shut(focus){ pop.hidden=true; btn.setAttribute('aria-expanded','false'); if(focus) btn.focus(); }
    btn.addEventListener('click',function(e){ e.stopPropagation(); var o=pop.hidden; pop.hidden=!o; btn.setAttribute('aria-expanded',o?'true':'false'); if(o){ var c=pop.querySelector('[aria-checked=true]')||items[0]; c.focus(); } });
    pop.addEventListener('keydown',function(e){ var i=items.indexOf(document.activeElement);
      if(e.key==='ArrowDown'){ e.preventDefault(); items[(i+1)%items.length].focus(); } else if(e.key==='ArrowUp'){ e.preventDefault(); items[(i-1+items.length)%items.length].focus(); }
      else if(e.key==='Escape'){ e.stopPropagation(); shut(true); } else if(e.key==='Tab'){ shut(false); } });
    pop.addEventListener('click',function(e){ var b=e.target.closest('[role=menuitemradio]'); if(!b) return; var f=b.getAttribute('data-f'), n=0;
      items.forEach(function(x){ x.setAttribute('aria-checked',x===b?'true':'false'); });
      cur.textContent=b.getAttribute('data-l'); btn.classList.toggle('on',!!f);
      [].forEach.call(tbl.querySelectorAll('[data-cls]'),function(el){ var on=!f||el.getAttribute('data-cls')===f; el.hidden=!on; if(on) n++; });
      empty.hidden=n>0; tbl.tHead.hidden=n===0; shut(true); });
    document.addEventListener('click',function(e){ if(!m.contains(e.target)&&!pop.hidden) shut(false); }); });
  // (i) explanations: hover or focus shows them; a tap toggles; Escape or a tap elsewhere hides them.
  var infos=[].slice.call(document.querySelectorAll('.info'));
  function infoOff(except){ infos.forEach(function(x){ if(x!==except){ x.classList.remove('open'); x.querySelector('.info-b').setAttribute('aria-expanded','false'); } }); }
  infos.forEach(function(x){ var b=x.querySelector('.info-b'); b.addEventListener('click',function(e){ e.stopPropagation(); e.preventDefault(); var o=!x.classList.contains('open'); infoOff(x); x.classList.toggle('open',o); b.setAttribute('aria-expanded',o?'true':'false'); }); });
  document.addEventListener('click',function(){ infoOff(null); });
  document.addEventListener('keydown',function(e){ if(e.key==='Escape') infoOff(null); });
  // How scoring works: each step opens on click (animated height); Step through opens them one by one; Open all toggles.
  var steps=[].slice.call(document.querySelectorAll('#flow .fs')), stepBtn=document.getElementById('flow-step'), allBtn=document.getElementById('flow-all');
  function setStep(li,o){ var h=li.querySelector('.fs-h'); li.classList.toggle('open',o); h.setAttribute('aria-expanded',o?'true':'false'); }
  function sync2(){ var n=steps.filter(function(s){return s.classList.contains('open');}).length; if(allBtn) allBtn.textContent=n===steps.length?'Close all':'Open all'; if(stepBtn) stepBtn.textContent=n===0?'Step through':n<steps.length?'Next step':'Start again'; }
  steps.forEach(function(li){ li.querySelector('.fs-h').addEventListener('click',function(){ var o=!li.classList.contains('open'); setStep(li,o); steps.forEach(function(s){ s.classList.remove('now'); }); if(o){ li.classList.add('now'); } sync2(); }); });
  if(stepBtn) stepBtn.addEventListener('click',function(){ var open=steps.filter(function(s){return s.classList.contains('open');}).length;
    if(open===steps.length){ steps.forEach(function(s){ setStep(s,false); }); sync2(); return; }
    var next=steps.filter(function(s){return !s.classList.contains('open');})[0]; steps.forEach(function(s){ s.classList.remove('now'); }); setStep(next,true); next.classList.add('now');
    next.scrollIntoView({block:'nearest',behavior:window.matchMedia('(prefers-reduced-motion: reduce)').matches?'auto':'smooth'}); sync2(); });
  if(allBtn) allBtn.addEventListener('click',function(){ var all=steps.every(function(s){return s.classList.contains('open');}); steps.forEach(function(s){ setStep(s,!all); s.classList.remove('now'); }); sync2(); });
  sync2();
  var stg=document.getElementById('side-tg'), stl=stg.querySelector('.lbl');
  function side(){ var c=root.getAttribute('data-side')==='collapsed'; stg.setAttribute('aria-expanded',c?'false':'true'); stl.textContent=c?'Expand sidebar':'Collapse sidebar'; stg.title=stl.textContent; }
  stg.addEventListener('click',function(){ var c=root.getAttribute('data-side')!=='collapsed'; if(c) root.setAttribute('data-side','collapsed'); else root.removeAttribute('data-side'); try{localStorage.setItem('kw-side',c?'collapsed':'open')}catch(e){} side(); });
  side();
  var tg=document.getElementById('theme');
  var moon=tg.innerHTML, sun='<svg width=\'20\' height=\'20\' viewBox=\'0 0 24 24\' fill=\'none\' stroke=\'currentColor\' stroke-width=\'1.6\' stroke-linecap=\'round\' aria-hidden=\'true\'><circle cx=\'12\' cy=\'12\' r=\'4\'/><path d=\'M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4\'/></svg>';
  function dark(){ var t=root.getAttribute('data-theme'); return t?t==='dark':window.matchMedia('(prefers-color-scheme: dark)').matches; }
  function sync(){ var d=dark(); tg.innerHTML=d?sun:moon; tg.setAttribute('aria-label',d?'Switch to light mode':'Switch to dark mode'); tg.title=d?'Light mode':'Dark mode'; }
  tg.addEventListener('click',function(){ var n=dark()?'light':'dark'; root.setAttribute('data-theme',n); try{localStorage.setItem('kw-theme',n)}catch(e){} sync(); });
  sync();
})();
";

        // Keepwell tokens (Brand.cs). Type scale: 12 column labels, 13 secondary, 15 body and account names, 18 card
        // headings, 26 the takeaway sentence, 28 page titles and figures. Weights: 400 body, 500 labels, 600 names and
        // figures. Colour carries meaning only: coral for a retention case, ink for check-in, grey for no action; review
        // status has its own four colours on squares (validated for colour-blind separation in both themes, 15 Nov).
        // The only shadowed surface is the record drawer.
        const string Css = @"
:root{--canvas:var(--mist);--idle-mark:#8f8f89;--row-hover:#f7f7f5;--side-w:232px;--st-done:#1f8a5b;--st-call:#3a6fd8;--st-wait:#c08a00;--st-person:#9c4a9e}
@media (prefers-color-scheme:dark){:root:not([data-theme=light]){--canvas:#0f1012;--idle-mark:#7d7d83;--row-hover:#232428;--st-done:#2ea36f;--st-call:#5a8be6;--st-wait:#b0891a;--st-person:#c463b6}}
:root[data-theme=dark]{--canvas:#0f1012;--idle-mark:#7d7d83;--row-hover:#232428;--st-done:#2ea36f;--st-call:#5a8be6;--st-wait:#b0891a;--st-person:#c463b6}
*{box-sizing:border-box}
html{scroll-padding-top:76px}
body{margin:0;background:var(--canvas);color:var(--ink);font:15px/1.5 var(--sans);font-variant-numeric:tabular-nums;-webkit-font-smoothing:antialiased}
body.locked{overflow:hidden}
a{color:inherit}
a:focus-visible,button:focus-visible{outline:2px solid var(--ink);outline-offset:2px;border-radius:6px}
p{margin:0}.muted{color:var(--slate)}.mono{font-family:var(--mono);font-size:13px}
h1,h2,h3{margin:0;font-weight:600;letter-spacing:-.015em}
[hidden]{display:none!important}
.vh{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0);white-space:nowrap}
/* top bar */
.top{position:sticky;top:0;z-index:5;height:60px;display:flex;align-items:center;gap:16px;padding:0 20px 0 24px;background:var(--card);border-bottom:1px solid var(--hair)}
.top-r{margin-left:auto;display:flex;align-items:center;gap:10px}
.icon-btn{width:44px;height:44px;display:grid;place-items:center;border-radius:50%;border:0;background:none;color:var(--slate);cursor:pointer}
.icon-btn:hover{background:var(--mist);color:var(--ink)}
.avatar{width:36px;height:36px;border-radius:50%;display:grid;place-items:center;background:#17714a;color:#fff;font:600 13px var(--sans);letter-spacing:.02em;user-select:none}
/* sidebar */
.side{position:fixed;top:60px;left:0;bottom:0;width:var(--side-w);background:var(--card);border-right:1px solid var(--hair);padding:16px 12px;display:flex;flex-direction:column;gap:2px;z-index:4;transition:width .18s ease}
.side a,.side-tg{display:flex;align-items:center;gap:12px;min-height:44px;padding:0 14px;border-radius:10px;color:var(--slate);text-decoration:none;font:500 15px var(--sans);white-space:nowrap;overflow:hidden}
.side a:hover,.side-tg:hover{background:var(--mist);color:var(--ink)}
.side a[aria-current=page]{background:var(--mist);color:var(--ink);font-weight:700}
.side svg{flex:none}
.side-tg{margin-top:auto;border:0;background:none;cursor:pointer;width:100%;text-align:left}
.side-tg .chev{transition:transform .18s ease;transform-origin:14.5px 12px}
.badge{margin-left:auto;min-width:22px;height:22px;padding:0 7px;border-radius:11px;background:var(--ink);color:var(--card);font:600 12px/22px var(--sans);text-align:center}
@media (min-width:901px){
:root[data-side=collapsed]{--side-w:72px}
[data-side=collapsed] .side a,[data-side=collapsed] .side-tg{justify-content:center;padding:0;position:relative}
[data-side=collapsed] .side .lbl{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0)}
[data-side=collapsed] .badge{position:absolute;top:3px;right:6px;min-width:18px;height:18px;padding:0 5px;font-size:11px;line-height:18px}
[data-side=collapsed] .side-tg .chev{transform:scaleX(-1)}}
@media (prefers-reduced-motion:reduce){.side,main,.side-tg .chev{transition:none}}
/* main */
main{margin-left:var(--side-w);padding:28px 32px 40px;max-width:calc(1320px + var(--side-w));transition:margin-left .18s ease}
.v-head{display:flex;align-items:baseline;justify-content:space-between;gap:8px 24px;flex-wrap:wrap;margin-bottom:20px}
.v-head h1{font-size:28px;font-weight:650;letter-spacing:-.025em}
.v-meta{font-size:13px;color:var(--slate);text-align:right}
.card{background:var(--card);border:1px solid var(--hair);border-radius:14px;padding:20px 24px;margin-bottom:16px}
.c-head{display:flex;align-items:center;justify-content:space-between;gap:8px 24px;flex-wrap:wrap;margin-bottom:8px}
.c-head h2{font-size:18px;display:flex;align-items:center;flex-wrap:wrap}
.c-foot{margin-top:12px;font-size:13px;color:var(--slate)}.c-foot a{color:var(--ink);display:inline-flex;align-items:center;min-height:44px}
.tbl{overflow-x:auto}
.empty{padding:20px 0 6px;color:var(--slate);font-size:15px}
/* to do: one card per thing that needs a person now */
.todo-s{margin-bottom:24px}
.todo-s h2{font-size:22px;font-weight:600;letter-spacing:-.02em;display:flex;align-items:center;flex-wrap:wrap;margin-bottom:12px}
.acts{display:grid;grid-template-columns:repeat(auto-fill,minmax(250px,1fr));gap:12px}
.act{background:var(--card);border:0;border-radius:14px;padding:16px 18px;display:flex;flex-direction:column;gap:4px;box-shadow:0 1px 2px rgba(15,16,18,.06),0 4px 14px rgba(15,16,18,.06);transition:transform .16s ease,box-shadow .16s ease;text-align:left;font:inherit;color:inherit}
.act:hover,.act:focus-within{transform:translateY(-2px);box-shadow:0 2px 4px rgba(15,16,18,.08),0 10px 24px rgba(15,16,18,.10)}
.act.more{cursor:pointer;justify-content:center;align-items:flex-start;background:var(--mist)}
.acts-more{display:contents}
.todo-sub{margin:-6px 0 14px;color:var(--slate);font-size:15px}
@media (prefers-reduced-motion:reduce){.act{transition:none}.act:hover,.act:focus-within{transform:none}}
.act-when{font-size:20px;font-weight:600;letter-spacing:-.015em;line-height:1.2}.act-join{color:var(--thread-ink);text-decoration:underline;text-underline-offset:3px;border-radius:4px}.act-join:hover{text-decoration-thickness:2px}.act-join:focus-visible{outline:2px solid var(--thread);outline-offset:3px}.act-when span{font-size:13px;font-weight:400;color:var(--slate);letter-spacing:0}
.act.person .act-when,.act.wait .act-when{font-size:15px;color:var(--slate);font-weight:500}
.act-name{font-size:16px;margin-top:6px}.act-name .acct{font-weight:600}
.act-cls{font-size:13px;color:var(--slate)}
.act-why{font-size:14px;color:var(--slate);flex:1}
.act-do{margin-top:10px;padding-top:10px;border-top:1px solid var(--hair);font-size:14px;font-weight:600}
.acct.plain{cursor:default}
/* drawer: people, quotes, folded financials */
.ppl{list-style:none;margin:6px 0 10px;padding:0;display:flex;flex-wrap:wrap;gap:8px}
.pp{position:relative;display:inline-flex;align-items:center;gap:8px;padding:4px 12px 4px 4px;border:1px solid var(--hair);border-radius:999px;font-size:14px;cursor:default;outline:none}
.pp:focus-visible{box-shadow:0 0 0 2px var(--ink)}
.pav{width:28px;height:28px;border-radius:50%;display:grid;place-items:center;background:var(--mist);font:600 11px var(--sans);letter-spacing:.02em}
.pr{position:absolute;left:0;top:calc(100% + 6px);white-space:nowrap;background:var(--ink);color:var(--card);font-size:12px;padding:5px 9px;border-radius:7px;display:none;z-index:3}
.pp:hover .pr,.pp:focus .pr{display:block}
.quotes{display:grid;gap:8px;margin-top:6px}
.qcard{position:relative;margin:0;padding:14px 16px 14px 44px;background:#fcf3d6;color:#1d1a10;border-radius:10px;font-size:15px;line-height:1.5}
.qcard::before{content:'\201C';position:absolute;left:12px;top:2px;font:700 36px/1 Georgia,serif;color:#b8952e}
@media (prefers-color-scheme:dark){:root:not([data-theme=light]) .qcard{background:#3a3320;color:#f3ecd6}:root:not([data-theme=light]) .qcard::before{color:#d6b85c}}
:root[data-theme=dark] .qcard{background:#3a3320;color:#f3ecd6}:root[data-theme=dark] .qcard::before{color:#d6b85c}
.qcard.ar,:root .qcard.ar,:root:not([data-theme=light]) .qcard.ar,:root[data-theme=dark] .qcard.ar{background:var(--mist);color:var(--ink)}:root .qcard.ar::before,:root:not([data-theme=light]) .qcard.ar::before{color:var(--slate)}
.qcard p{margin:0}
.qcard footer{margin-top:4px;font-size:12px;opacity:.75}

.dfacts.qa{margin-top:10px;grid-template-columns:1fr}.dfacts.qa dt{padding-bottom:0}.dfacts.qa dd{border-top:0;padding-top:2px}
#drawer-title:focus{outline:none}
.fin-d{margin-top:12px;border-top:1px solid var(--hair);padding-top:4px}
.fin-d>summary{list-style:none;cursor:pointer;display:flex;align-items:center;justify-content:space-between;min-height:44px;font-weight:600;font-size:15px}
.fin-d>summary::-webkit-details-marker{display:none}
.fin-d[open] .fold-c{transform:rotate(225deg);margin-bottom:-4px}
.fin3{margin:4px 0 0;max-width:520px}.fin3 svg{display:block;width:100%;height:auto;overflow:visible}.fin3 .lgd{display:flex;flex-wrap:wrap;gap:6px 16px;font-size:13px;color:var(--slate);margin:4px 0 6px}.fin3 .k{display:inline-block;width:10px;height:10px;border-radius:2px;margin-right:6px;vertical-align:-1px}.fin3 .base{stroke:var(--hair)}.fin3 .yr{font:500 12px var(--sans);fill:var(--slate);text-anchor:middle}.fin3 .ax{font:500 11px var(--sans);fill:var(--slate)}.fin3 .hit{fill:transparent}.fin3 .yz{outline:none;cursor:default}.fin3 .yz:focus .hit{stroke:var(--ink);stroke-width:1.5;stroke-dasharray:3 3}.fin3 .tt{display:none;pointer-events:none}.fin3 .yz:hover .tt,.fin3 .yz:focus .tt{display:block}.fin3 .tt rect{fill:var(--ink)}.fin3 .tt text{font:500 12px var(--sans);fill:var(--card)}.fin3 .tt .tt-h{font-weight:600}
.fin2{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:8px 20px;margin-top:4px}.fin2 figure{margin:0}.fin2 svg{display:block;width:100%;height:auto;overflow:visible}.fin2 .v{font:600 11px var(--sans);fill:var(--ink);text-anchor:middle}.fin2 .v.e{fill:var(--thread-ink)}.fin2 .base{stroke:var(--hair)}.fcap{grid-column:1/-1;font-size:12px;color:var(--slate);margin:0}.fin2 .lgd{display:flex;flex-wrap:wrap;gap:6px 16px;font-size:13px;color:var(--slate);margin:4px 0 6px}
.fin2 .k{display:inline-block;width:10px;height:10px;border-radius:2px;margin-right:6px;vertical-align:-1px}
.k.rev,.b-rev{background:var(--ink);fill:var(--ink)}.k.ebit,.b-ebit{background:var(--thread);fill:var(--thread)}
.k.liab{height:2px;width:14px;border-radius:0;background:var(--slate);vertical-align:3px}
.l-liab{fill:none;stroke:var(--slate);stroke-width:2}.d-liab{fill:var(--card);stroke:var(--slate);stroke-width:2}
.fin2 .yr{font:500 12px var(--sans);fill:var(--slate);text-anchor:middle}
.fin2 g:hover rect,.fin2 g:hover circle{opacity:.8}
/* brief viewer */
.viewer{position:fixed;inset:24px;z-index:12;background:var(--card);border:1px solid var(--hair);border-radius:14px;box-shadow:0 24px 60px rgba(15,16,18,.28);display:flex;flex-direction:column;overflow:hidden}
.viewer[hidden]{display:none}
.v-bar{display:flex;align-items:center;gap:12px;padding:10px 12px 10px 20px;border-bottom:1px solid var(--hair);font-weight:600}
.v-bar .kw-btn{margin-left:auto;min-height:40px;font-size:14px}
.viewer .v-close{position:static;flex:none}
.viewer iframe{flex:1;border:0;width:100%;background:#fff}
/* playbook check */
.pb-hero{padding:24px 28px}
.pb-q{font-size:22px;font-weight:600;letter-spacing:-.02em}
.pb-row{display:flex;flex-wrap:wrap;gap:12px 40px;margin-top:18px}
.pb-n b{display:block;font-size:30px;font-weight:650;letter-spacing:-.03em;line-height:1.1}
.pb-n span{font-size:13px;color:var(--slate)}
.pb-n.ok b{color:var(--thread-ink)}.pb-n.fail b{color:var(--spark-ink)}
.story{list-style:none;margin:8px 0 0;padding:0;display:grid;gap:10px}.story li{display:grid;grid-template-columns:32px 1fr;column-gap:12px;padding:12px 14px;background:var(--mist);border-radius:10px}.story .st-n{grid-row:span 2;width:28px;height:28px;border-radius:50%;display:grid;place-items:center;background:var(--ink);color:var(--card);font:600 13px var(--sans)}.story li.ok{background:var(--thread-soft)}.story li.ok .st-n{background:var(--thread)}.story .st-h{font-weight:600}.story p{margin:0;font-size:14px}.story s{color:var(--slate)}
.tierl{list-style:none;margin:0;padding:0;display:grid;gap:4px}.tierl .sub{display:inline;margin-left:10px}
/* scoring: signal sources as cards */
.fsrc{background:var(--mist);border-radius:10px;padding:12px 14px;transition:transform .16s ease,box-shadow .16s ease;outline:none}
.fsrc:hover,.fsrc:focus-visible{transform:translateY(-2px);box-shadow:0 8px 20px rgba(15,16,18,.10)}
.fsrc:focus-visible{box-shadow:0 0 0 2px var(--ink)}
.fhow{margin:2px 0 0;font-size:13px;color:var(--slate);max-height:0;opacity:0;overflow:hidden;transition:max-height .2s ease,opacity .2s ease}
.fsrc:hover .fhow,.fsrc:focus-visible .fhow{max-height:80px;opacity:1}
@media (hover:none){.fhow{max-height:none;opacity:1}}
@media (prefers-reduced-motion:reduce){.fsrc,.fhow{transition:none}.fsrc:hover{transform:none}}
.fd{display:inline-block;width:8px;height:8px;border-radius:50%;background:var(--ink);margin-right:7px;vertical-align:1px}
.fd.retention{background:var(--spark)}.fd.noaction{background:var(--idle-mark)}.fd.person{background:transparent;border:1.5px solid var(--ink)}
.c-n{margin-left:10px;font-size:15px;font-weight:400;color:var(--slate)}
/* (i) explanations */
.info{position:relative;display:inline-flex;align-items:center;margin-left:4px;vertical-align:middle}
.info-b{width:32px;height:32px;display:grid;place-items:center;border:0;background:none;padding:0;cursor:pointer;color:var(--slate)}
.info-b span{width:15px;height:15px;border-radius:50%;border:1.3px solid currentColor;display:grid;place-items:center;font:italic 600 10px/1 Georgia,serif}
.info-b:hover,.info.open .info-b{color:var(--ink)}
.info-t{position:absolute;left:0;top:calc(100% + 2px);width:max-content;max-width:min(300px,calc(100vw - 48px));background:var(--ink);color:var(--card);font:400 13px/1.45 var(--sans);letter-spacing:0;padding:9px 12px;border-radius:8px;display:none;z-index:6;white-space:normal}
.info:hover .info-t,.info-b:focus-visible+.info-t,.info.open .info-t{display:block}
/* folding lists */
.fold>summary{list-style:none;cursor:pointer;display:flex;align-items:center;gap:12px;margin:-4px 0}
.fold>summary::-webkit-details-marker{display:none}
.fold>summary .c-head{flex:1;margin:0}
.fold[open]>summary{margin-bottom:8px}
.fold-c{width:10px;height:10px;border:solid var(--slate);border-width:0 2px 2px 0;transform:rotate(45deg);margin:0 6px 4px 0;transition:transform .2s}
.fold[open] .fold-c{transform:rotate(225deg);margin-bottom:-4px}
.fold>summary:focus-visible{outline:2px solid var(--ink);outline-offset:4px;border-radius:8px}
/* filter menu */
.fm{position:relative}
.fm-b{display:inline-grid;place-items:center;width:40px;min-height:40px;padding:0;border:1px solid var(--hair);border-radius:999px;background:var(--card);color:var(--slate);font:500 13px var(--sans);cursor:pointer}
.fm-b:hover,.fm-b[aria-expanded=true]{color:var(--ink);border-color:var(--slate)}
.fm-b.on{color:var(--ink);border-color:var(--ink)}
.fm-p{position:absolute;right:0;top:calc(100% + 6px);min-width:220px;background:var(--card);border:1px solid var(--hair);border-radius:12px;box-shadow:0 12px 32px rgba(15,16,18,.14);padding:6px;z-index:6}
.fm-p button{display:flex;align-items:center;width:100%;min-height:40px;padding:0 10px;border:0;border-radius:8px;background:none;color:var(--ink);font:400 14px var(--sans);text-align:left;cursor:pointer}
.fm-p button:hover,.fm-p button:focus-visible{background:var(--mist)}
.fm-p button[aria-checked=true]{font-weight:600}
.fm-p button[aria-checked=true]::after{content:'';width:6px;height:10px;border:solid var(--ink);border-width:0 2px 2px 0;transform:rotate(45deg);margin:-3px 2px 0 10px}
.fm-p .n{margin-left:auto;color:var(--slate);font-weight:400}
/* playbook check: the typo, before and after */
.typo{display:flex;align-items:center;flex-wrap:wrap;gap:12px 20px;margin:4px 0 6px}
.typo>div{padding:12px 16px;border:1px solid var(--hair);border-radius:10px}
.t-l{display:block;font-size:12px;font-weight:500;color:var(--slate)}.t-v{font-size:16px}.t-v b{font-weight:700}.t-v b.bad{color:var(--spark-ink)}
.t-arrow{width:28px;height:2px;background:var(--slate);position:relative}.t-arrow::after{content:'';position:absolute;right:0;top:-4px;width:8px;height:8px;border-top:2px solid var(--slate);border-right:2px solid var(--slate);transform:rotate(45deg)}
/* how scoring works: numbered steps on one line, each opens in place */
.flow-bar{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:10px 16px;margin-bottom:8px}.flow-bar p{color:var(--slate);font-size:15px}
.flow-btns{display:flex;gap:8px}.flow-btns .kw-btn{min-height:44px;font-size:14px}
.flow{list-style:none;margin:0;padding:0;position:relative}
.flow::before{content:'';position:absolute;left:21px;top:28px;bottom:28px;width:2px;background:var(--hair)}
.fs{position:relative}
.fs-h{display:flex;align-items:center;gap:16px;width:100%;min-height:64px;padding:10px 8px 10px 4px;border:0;background:none;color:var(--ink);text-align:left;cursor:pointer;border-radius:10px;font:inherit}
.fs-h:hover{background:var(--row-hover)}
.fs-n{position:relative;z-index:1;width:36px;height:36px;border-radius:50%;display:grid;place-items:center;background:var(--card);border:2px solid var(--ink);font:600 14px var(--sans);flex:none;transition:background .2s,color .2s}
.fs.person .fs-n{border-style:dashed}
.fs.open .fs-n{background:var(--ink);color:var(--card)}
.fs.now .fs-n{box-shadow:0 0 0 5px var(--thread-soft)}
.fs-t{flex:1;min-width:0}.fs-t b{font-size:16px;font-weight:600}
.fs-c{width:10px;height:10px;border:solid var(--slate);border-width:0 2px 2px 0;transform:rotate(45deg);margin:0 10px 4px 0;transition:transform .2s}
.fs.open .fs-c{transform:rotate(225deg);margin-bottom:-4px}
.fs-b{display:grid;grid-template-rows:0fr;transition:grid-template-rows .28s ease}
.fs.open .fs-b{grid-template-rows:1fr}
.fs-in{overflow:hidden;padding-left:56px;opacity:0;transform:translateY(-6px);transition:opacity .22s ease,transform .22s ease}
.fs.open .fs-in{opacity:1;transform:none;padding-bottom:14px}
.fs-in p{color:var(--ink);margin:0 0 4px}
.fs-in .fsrcs{margin-top:16px}
.fsrcs{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px 24px}
.fsrc b{font-size:15px}.fsrc ul{list-style:none;margin:8px 0 0;padding:0;font-size:14px}.fsrc li{padding:6px 0;border-top:1px solid var(--hair)}.fsrc li:first-child{border-top:0}
.ftiers{display:grid;gap:8px}.ftiers .sub{display:inline;margin-left:10px}
.fr{max-width:760px}.fr-n{margin-top:8px}
@media (prefers-reduced-motion:reduce){.fs-b,.fs-in,.fs-n,.fs-c{transition:none}}
/* tables */
.grid{width:100%;border-collapse:collapse;table-layout:fixed;font-size:15px}
.grid th{text-align:left;font-size:12px;font-weight:500;color:var(--slate);padding:8px 16px 8px 0;border-bottom:1px solid var(--hair);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.grid td{padding:12px 16px 12px 0;border-bottom:1px solid var(--hair);vertical-align:top;overflow-wrap:break-word}
.grid tbody:last-of-type tr:last-child td{border-bottom:0}
.grid th:last-child,.grid td:last-child{padding-right:0}
.grid .r{text-align:right}
.grid tr[data-acct],.grid tr[data-prof]{cursor:pointer}.grid tr[data-acct]:hover td,.grid tr[data-prof]:hover td{background:var(--row-hover)}
.num{white-space:nowrap}
.acct{font-weight:600;text-decoration:none}.acct:hover,tr:hover .acct{text-decoration:underline}
.id{display:flex;flex-wrap:wrap;align-items:center;gap:0 6px;font:400 12px var(--mono);color:var(--slate);margin-top:2px}
.id .cls{font:400 13px var(--sans)}
.listed{margin-left:6px;font-size:12px;color:var(--thread-ink);white-space:nowrap}.listed::before{content:'· '}
.na{font-size:13px;color:var(--slate)}
.sub{display:block;font-size:13px;color:var(--slate);margin-top:2px}.sub.quote{font-style:italic}
.grp th{padding:18px 0 8px;font-size:15px;color:var(--ink);font-weight:600;white-space:normal}
.g-n{font-weight:400;color:var(--slate);font-size:13px;margin-left:10px}
.pri .c-acct{width:21%}.pri .c-reason{width:20%}.pri .c-score{width:104px}.pri .c-bill{width:116px}.pri .c-owner{width:14%}.pri .c-next{width:auto}
.reg .c-acct{width:23%}.reg .c-sector{width:11%}.reg .c-owner{width:13%}.reg .c-dur{width:10%}.reg .c-due{width:12%}.reg .c-bill{width:108px}.reg .c-notes{width:auto}
.reg td:last-child{font-size:13px;color:var(--slate)}
.cls{display:inline-flex;align-items:center;gap:7px;white-space:nowrap}
.cls i{width:8px;height:8px;border-radius:50%;background:var(--ink);flex:none}
.cls.retention i{background:var(--spark)}.cls.noaction i{background:var(--idle-mark)}.cls.person i{background:transparent;border:1.5px solid var(--ink)}
.st{display:inline-flex;align-items:center;gap:7px;white-space:nowrap}
.st i{width:9px;height:9px;border-radius:2px;flex:none;background:var(--idle-mark)}
.s-done i{background:var(--st-done)}.s-call i{background:var(--st-call)}.s-wait i{background:var(--st-wait)}.s-person i{background:var(--st-person)}.s-quiet i{background:transparent;border:1.5px solid var(--idle-mark)}
.sub .st{white-space:normal}
.score{display:inline-flex;align-items:center;gap:10px;justify-content:flex-end}
.score b{font-weight:600;min-width:22px;text-align:right}
.track{position:relative;width:52px;height:5px;background:var(--hair);border-radius:3px}
.track i{position:absolute;top:-3px;width:1px;height:11px;background:var(--slate)}
.fill{position:absolute;left:0;top:0;bottom:0;border-radius:3px;background:var(--ink)}
.fill.retention{background:var(--spark)}.fill.noaction{background:var(--idle-mark)}
.reg th{font-weight:650;color:var(--ink)}.reg th button{all:unset;cursor:pointer;display:inline-flex;align-items:center;gap:4px}
.reg th button:focus-visible{outline:2px solid var(--ink);outline-offset:2px;border-radius:4px}
.reg th button::after{content:'';width:0;height:0;border:4px solid transparent;opacity:0}
.reg th[aria-sort=descending] button::after{border-top-color:currentColor;margin-top:4px;opacity:1}
.reg th[aria-sort=ascending] button::after{border-bottom-color:currentColor;margin-bottom:4px;opacity:1}
.reg th button:hover{color:var(--ink)}
/* playbook check */
.pb-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(420px,1fr));gap:16px;align-items:stretch}.pb-grid .card{margin-bottom:0}
.why{margin:4px 0 0;padding-left:18px}.why li{margin:6px 0}.why .src{display:inline;margin-left:6px;white-space:nowrap}
.dline{font-size:15px}.dline b{font-weight:600}
.fr-d{margin:4px 0 0;padding-left:18px;font-size:14px}.fr-d li{margin:3px 0}
.pb h2{font-size:18px;margin:24px 0 8px}.pb .c-head h2{margin:0}
.pb-status{display:flex;align-items:center;gap:10px;font-size:18px;font-weight:600}
.pb-status i{width:10px;height:10px;border-radius:50%;background:var(--thread);flex:none}
.pb-status.ok{color:var(--thread-ink)}.pb-status.fail{color:var(--spark-ink)}.pb-status.fail i{background:var(--spark)}
.pb-note{margin-top:8px;font-size:15px;color:var(--slate);max-width:72ch}.pb-hero .pb-note{max-width:none}
.mini{margin-top:10px;table-layout:auto}.mini td{padding:8px 16px 8px 0}
.facts{display:grid;grid-template-columns:minmax(140px,auto) 1fr;margin:0;font-size:15px}
.facts dt{color:var(--slate);font-size:13px;font-weight:500;padding:9px 16px 9px 0;border-top:1px solid var(--hair)}
.facts dd{margin:0;padding:8px 0;border-top:1px solid var(--hair)}
.facts dt:first-of-type,.facts dd:first-of-type{border-top:0}
/* drawer */
.scrim{position:fixed;inset:0;background:rgba(15,16,18,.36);opacity:0;pointer-events:none;transition:opacity .2s;z-index:8}
.scrim.open{opacity:1;pointer-events:auto}
.drawer{position:fixed;top:0;right:0;bottom:0;width:min(620px,100%);background:var(--card);border-left:1px solid var(--hair);box-shadow:-12px 0 40px rgba(15,16,18,.16);transform:translateX(102%);visibility:hidden;transition:transform .22s ease,visibility 0s linear .22s;z-index:9;overflow-y:auto;padding:28px 32px 40px}
.drawer.open{transform:none;visibility:visible;transition:transform .22s ease}
.close{position:absolute;top:18px;right:20px;width:44px;height:44px;border-radius:8px;border:0;background:none;color:var(--ink);font-size:24px;line-height:1;cursor:pointer}
.dmeta{font-size:13px;color:var(--slate);padding-right:56px}
.drawer h2{font-size:26px;font-weight:500;letter-spacing:-.025em;line-height:1.2;margin-top:4px;padding-right:56px}
.dtags{display:flex;flex-wrap:wrap;align-items:center;gap:8px 20px;margin-top:12px;font-size:15px}
.dscore{display:inline-flex;align-items:center;gap:8px;color:var(--slate);font-size:13px}.dscore .score{color:var(--ink);font-size:15px}
.dnext{margin-top:22px;padding:16px 18px;background:var(--mist);border-radius:10px}
.dnext .dl{font-size:12px;font-weight:500;color:var(--slate)}
.dnext .dn{font-size:18px;font-weight:600;line-height:1.35;margin-top:2px;letter-spacing:-.01em}
.dnext .ds{font-size:13px;color:var(--slate);margin-top:4px}
.dlinks{display:flex;gap:8px;margin:14px 0 0;flex-wrap:wrap}.dlinks .kw-btn{display:inline-flex;align-items:center;gap:8px}.dlinks .kw-btn,.lock .kw-btn{font-size:14px;min-height:44px}
.drawer h3{font-size:15px;margin:28px 0 6px}
.dfacts{display:grid;grid-template-columns:132px 1fr;margin:20px 0 0;font-size:15px}
.drawer h3+.dfacts{margin-top:4px}
.dfacts dt{font-size:13px;font-weight:500;color:var(--slate);padding:10px 16px 10px 0;border-top:1px solid var(--hair)}
.dfacts dd{margin:0;padding:9px 0;border-top:1px solid var(--hair);min-width:0}
.dfacts dt:first-of-type,.dfacts dd:first-of-type{border-top:0}
.dfacts .quote{font-style:italic}
.src{display:block;font-size:12px;color:var(--slate);margin-top:1px}
.said{list-style:none;margin:0;padding:0}
.said li{padding:10px 0;border-top:1px solid var(--hair)}.said li:first-child{border-top:0;padding-top:4px}
.said .q{display:block;font-size:13px;color:var(--slate);margin-bottom:2px}
.said .quote{font-style:italic}
.said .src{display:inline;margin-left:4px}
.dnote{font-size:13px;color:var(--slate);margin-top:10px}
.todo{margin:6px 0 0;padding-left:18px;font-size:15px}.todo li{margin:3px 0}.todo li.y{list-style:'✓  '}.todo li.n{list-style:'○  ';color:var(--slate)}
.fin{margin:4px 0 0;max-width:420px}
.fin svg{display:block;width:100%;height:auto}
.fin .base{stroke:var(--hair);stroke-width:1}
.fin .bar{fill:var(--slate)}.fin .bar.now{fill:var(--ink)}
.fin g:hover .bar{opacity:.85}
.fin text{font:500 12px var(--sans);fill:var(--slate);text-anchor:middle}
.fin text.v{font-weight:600;fill:var(--ink);font-size:13px}
.fin figcaption{font-size:13px;color:var(--ink);margin-top:2px}
.lock{margin-top:24px;padding-top:16px;border-top:1px solid var(--hair);display:flex;flex-wrap:wrap;align-items:center;gap:8px 14px}
.lock .kw-btn[disabled]{cursor:not-allowed;color:var(--slate);border-color:var(--hair);border-style:dashed}
.lock p{font-size:13px;color:var(--slate);flex:1 1 220px}
@media (max-width:1280px){.reg .c-sector{width:12%}.reg .c-dur{width:11%}}
@media (max-width:900px){.side{position:sticky;top:60px;width:auto;height:auto;bottom:auto;flex-direction:row;overflow-x:auto;padding:8px 12px;border-right:0;border-bottom:1px solid var(--hair)}
.side a{flex:none;min-height:44px;padding:0 12px}.side-tg{display:none}main{margin-left:0;padding:20px 16px 36px}.v-head{flex-direction:column;align-items:flex-start;gap:6px}.v-meta{text-align:left}}
@media (max-width:760px){.viewer{inset:0;border-radius:0}.pb-grid{grid-template-columns:minmax(0,1fr)}.pb-grid>.card{min-width:0}.acts{grid-template-columns:1fr}.top{padding:0 12px 0 16px}.v-head h1{font-size:24px}.card{padding:16px}.agenda h2{font-size:19px}.info-b{width:44px;height:44px}.info-t{position:fixed;left:16px;right:16px;bottom:16px;top:auto;max-width:none;width:auto;font-size:14px;padding:12px 14px}.fm-b,.fm-p button{min-height:44px}.ag li{grid-template-columns:52px 1fr;gap:12px}.ag-t{font-size:16px}.fs-in{padding-left:0}
.pri{min-width:820px}.reg{min-width:980px}.drawer{padding:22px 18px 32px}.dfacts{grid-template-columns:1fr}.dfacts dt{padding-bottom:0}.dfacts dd{border-top:0;padding-top:2px}.facts{grid-template-columns:1fr}.facts dt{padding-bottom:0}.facts dd{border-top:0;padding-top:2px}}
@page{size:A4;margin:14mm 12mm 16mm}
@media print{
html:root:not([data-print]){--page:#fff;--card:#fff;--mist:#f3f3f1;--ink:#14161a;--slate:#5e5e66;--hair:#e4e4e0;--idle:#b5b5b0;--thread:#1f8a5b;--thread-ink:#17714a;--thread-soft:#e6f3ec;--spark:#e5533d;--spark-ink:#b1321d;--spark-soft:#fdecea;--idle-mark:#8f8f89;--canvas:#fff;--st-done:#1f8a5b;--st-call:#3a6fd8;--st-wait:#c08a00;--st-person:#9c4a9e;color-scheme:light}
*{-webkit-print-color-adjust:exact;print-color-adjust:exact}
body{background:#fff;font-size:10.5pt}
.top{position:static;height:auto;padding:0 0 6px;border-bottom:1px solid var(--ink)}.top-r,.side,.drawer,.scrim,.fm,.info,.flow-btns{display:none}.fs-b{grid-template-rows:1fr}.fs-in{opacity:1;transform:none}
main{margin:0;padding:0;max-width:none}
.view[hidden]{display:block!important}.view{break-before:page}.view:first-of-type{break-before:auto}
.v-head{margin:10px 0 8px;break-after:avoid}.v-head h1{font-size:16pt}.v-meta{text-align:right}
.card{border:0;border-radius:0;padding:0;margin-bottom:12px}
.agenda{border-top:1px solid var(--ink);padding-top:8px}
.c-head{break-after:avoid}.c-head h2{font-size:13pt}
.tbl{overflow:visible}.pri,.reg{min-width:0}
[data-cls][hidden]{display:table-row-group!important}tr[data-cls][hidden]{display:table-row!important}.empty{display:none!important}thead[hidden]{display:table-header-group!important}
.grid{font-size:9.5pt}.grid th{font-size:8.5pt;white-space:normal;overflow:visible;border-bottom-color:var(--ink)}.grid td{padding:6px 10px 6px 0}.sub,.id,.na,.g-n{font-size:8.5pt}.reg td:last-child{font-size:8.5pt}
thead{display:table-header-group}tr,.grp{break-inside:avoid}.grp{break-after:avoid}.grp th{padding:10px 0 4px}
.pri .c-acct{width:22%}.pri .c-reason{width:21%}.pri .c-score{width:72px}.pri .c-bill{width:80px}.pri .c-owner{width:14%}
.reg .c-bill{width:76px}.reg .c-sector{width:14%}.reg .c-owner{width:12%}.reg .c-acct{width:22%}
.track{width:32px}.score{gap:6px}
.pb{max-width:none}.pb h2{font-size:13pt}.facts{font-size:9.5pt}.facts dt{font-size:8.5pt}
a{text-decoration:none}}
";
    }
}
