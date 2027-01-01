using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using UiPath.UIAutomationNext.API.Models;

namespace researchcopilot
{
    // Build item 6: the robot reads each account's Arunika Accounts card and Arunika tickets from the screens, as a person
    // would, instead of from the systems' data file. One screen read per section (a small script returns what the
    // section shows as text); if the browser refuses scripts, the robot falls back to reading cell by cell.
    // The parsing is separate from the screen work so it can be tested without a desktop (TestScreenReading).
    public static class SystemsScreens
    {
        // ---------- What the scripts read (the visible text of each field, by the pages' stable ids) ----------

        const string Helpers = "var d = e.ownerDocument; function t(id) { var x = d.getElementById(id); return x ? (x.innerText || x.textContent || '').trim() : ''; } ";

        public const string CrmJs = "function (e, input) { " + Helpers +
            "var card = d.getElementById('account-card'), nf = d.getElementById('not-found'); " +
            "return JSON.stringify({ state: e.getAttribute('data-state') || '', asOf: t('as-of'), " +
            "account: card ? card.getAttribute('data-account') : (nf ? nf.getAttribute('data-account') : ''), " +
            "company: t('crm-company'), segment: t('crm-segment'), products: t('crm-products'), billing: t('crm-billing'), " +
            "contractStart: t('crm-contract-start'), contractEnd: t('crm-contract-end'), contractStatus: t('crm-contract-status'), accountManager: t('crm-am') }); }";

        public const string TicketsJs = "function (e, input) { " + Helpers +
            "var c = d.getElementById('ticket-count'), n = c ? parseInt(c.getAttribute('data-count') || '0', 10) : -1, rows = []; " +
            "for (var i = 1; i <= n; i++) rows.push({ id: t('t-' + i + '-id'), opened: t('t-' + i + '-opened'), category: t('t-' + i + '-category'), " +
            "subject: t('t-' + i + '-subject'), status: t('t-' + i + '-status'), resolved: t('t-' + i + '-resolved'), resolution: t('t-' + i + '-resolution') }); " +
            "return JSON.stringify({ state: e.getAttribute('data-state') || '', account: e.getAttribute('data-account') || '', asOf: t('as-of'), count: n, rows: rows }); }";

        public const string RecentJs = "function (e, input) { " + Helpers +
            "var n = parseInt(e.getAttribute('data-count') || '0', 10), rows = []; " +
            "for (var i = 1; i <= n; i++) rows.push({ id: t('r-' + i + '-id'), account: t('r-' + i + '-account') }); " +
            "return JSON.stringify({ state: e.getAttribute('data-state') || '', count: n, rows: rows }); }";

        // ---------- Turning what the screen shows into records ----------

        public class CrmScreen
        {
            public string State { get; set; }
            public string Account { get; set; }
            public string AsOf { get; set; }
            // Null when the CRM says "No account found".
            public CrmRecord Record { get; set; }
        }

        public class TicketsScreen
        {
            public string State { get; set; }
            public string Account { get; set; }
            public string AsOf { get; set; }
            public List<ServiceTicket> Tickets { get; set; } = new List<ServiceTicket>();
        }

        public static CrmScreen ParseCrm(string json)
        {
            var r = JsonDocument.Parse(json).RootElement;
            var s = new CrmScreen { State = S(r, "state"), Account = S(r, "account"), AsOf = IsoOrEmpty(S(r, "asOf")) };
            if (s.State == "found") s.Record = Crm(s.Account, S(r, "company"), S(r, "segment"), S(r, "products"), S(r, "billing"),
                S(r, "contractStart"), S(r, "contractEnd"), S(r, "contractStatus"), S(r, "accountManager"));
            return s;
        }

        public static CrmRecord Crm(string account, string company, string segment, string products, string billing,
            string contractStart, string contractEnd, string contractStatus, string accountManager) => new CrmRecord
        {
            AccountId = account, Company = company, Segment = segment, Products = products, MonthlyBillingIdr = Rupiah(billing),
            ContractStart = IsoOrEmpty(contractStart), ContractEnd = IsoOrEmpty(contractEnd), ContractStatus = contractStatus, AccountManager = accountManager
        };

        public static TicketsScreen ParseTickets(string json)
        {
            var r = JsonDocument.Parse(json).RootElement;
            var s = new TicketsScreen { State = S(r, "state"), Account = S(r, "account"), AsOf = IsoOrEmpty(S(r, "asOf")) };
            if (!r.TryGetProperty("count", out var count) || count.ValueKind != JsonValueKind.Number || !count.TryGetInt32(out var expected) || expected < 0)
                throw new InvalidOperationException("Arunika Tickets ticket count is missing or invalid");
            if (!r.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() != expected)
                throw new InvalidOperationException("Arunika Tickets ticket rows are incomplete");
            if (rows.ValueKind == JsonValueKind.Array)
                foreach (var t in rows.EnumerateArray())
                    s.Tickets.Add(Ticket(S(t, "id"), S(t, "opened"), S(t, "category"), S(t, "subject"), S(t, "status"), S(t, "resolved"), S(t, "resolution")));
            return s;
        }

        public static ServiceTicket Ticket(string id, string opened, string category, string subject, string status, string resolved, string resolution) => new ServiceTicket
        {
            Id = id, Opened = IsoOrEmpty(opened), Category = category, Subject = subject, Status = status,
            Resolved = IsoOrEmpty(resolved), Resolution = string.IsNullOrEmpty(resolution) ? null : resolution
        };

        public static List<(string Ticket, string Account)> ParseRecent(string json)
        {
            var r = JsonDocument.Parse(json).RootElement;
            return r.GetProperty("rows").EnumerateArray().Select(t => (S(t, "id"), S(t, "account"))).ToList();
        }

        // "Rp 186.000.000" (Indonesian thousands dots) -> 186000000.
        public static long Rupiah(string shown)
        {
            var digits = Regex.Replace(shown ?? "", "[^0-9]", "");
            return digits.Length == 0 ? 0 : long.Parse(digits, CultureInfo.InvariantCulture);
        }

        static string IsoOrEmpty(string shown) => string.IsNullOrWhiteSpace(shown) ? null : ComplaintWatch.IsoDate(shown);

        static string S(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Null ? "" : v.GetRawText()) : "";

        // ---------- On the screen (desktop only) ----------

        // Null until the first script read; false once the browser refused one, so the robot stops trying.
        static bool? scriptsWork;
        public static string ReadMethod => scriptsWork == false ? "cell by cell" : "one read per section";

        static string TryJs(UiTargetApp app, string id, string tag, string script)
        {
            if (scriptsWork == false) return null;
            try { var json = ScreenRobot.Js(app, id, tag, script); scriptsWork = true; return json; }
            catch (Exception) { scriptsWork = false; return null; }
        }

        // Searches the account in Arunika Accounts and reads its card. Record is null when the CRM has no such account.
        public static CrmScreen ReadCrm(UiTargetApp app, string accountId)
        {
            ScreenRobot.TypeInto(app, "account-search", "INPUT", accountId);
            ScreenRobot.ClickOn(app, "search-btn", "BUTTON");
            var state = ScreenRobot.WaitFor(app, "result", "SECTION", "data-state", new[] { "found", "not-found" }, settleMs: 750);
            if (state != "found" && state != "not-found") throw new InvalidOperationException("the CRM showed '" + state + "' for " + accountId);

            var json = TryJs(app, "result", "SECTION", CrmJs);
            var s = json != null ? ParseCrm(json) : CrmCellByCell(app, state);
            // The card must be the account searched for, not one left on screen from before.
            if (!string.Equals(s.Account, accountId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("the CRM showed " + s.Account + " when " + accountId + " was searched");
            if (s.State == "found")
            {
                var c = s.Record;
                var missing = new List<string>();
                if (string.IsNullOrWhiteSpace(s.AsOf)) missing.Add("as-of date");
                if (c == null || string.IsNullOrWhiteSpace(c.Company)) missing.Add("company");
                if (c == null || string.IsNullOrWhiteSpace(c.Segment)) missing.Add("segment");
                if (c == null || string.IsNullOrWhiteSpace(c.Products)) missing.Add("products");
                if (c == null || string.IsNullOrWhiteSpace(c.ContractStart)) missing.Add("contract start");
                if (c == null || string.IsNullOrWhiteSpace(c.ContractEnd)) missing.Add("contract end");
                if (c == null || string.IsNullOrWhiteSpace(c.ContractStatus)) missing.Add("contract status");
                if (c == null || string.IsNullOrWhiteSpace(c.AccountManager)) missing.Add("account manager");
                if (c == null || c.MonthlyBillingIdr <= 0) missing.Add("monthly billing");
                if (missing.Count > 0) throw new InvalidOperationException("the CRM card was incomplete; missing " + string.Join(", ", missing));
            }
            return s;
        }

        static CrmScreen CrmCellByCell(UiTargetApp app, string state)
        {
            string T(string id) => ScreenRobot.Text(app, id, id == "crm-company" ? "H2" : "DD");
            var s = new CrmScreen { State = state, AsOf = IsoOrEmpty(ScreenRobot.Text(app, "as-of", "SPAN")) };
            if (state == "not-found") { s.Account = ScreenRobot.Attr(app, "not-found", "DIV", "data-account"); return s; }
            s.Account = ScreenRobot.Attr(app, "account-card", "ARTICLE", "data-account");
            s.Record = Crm(s.Account, T("crm-company"), T("crm-segment"), T("crm-products"), T("crm-billing"),
                T("crm-contract-start"), T("crm-contract-end"), ScreenRobot.Text(app, "crm-contract-status", "SPAN"), T("crm-am"));
            return s;
        }

        // The account's tickets as Arunika Tickets shows them; the portal sometimes answers 503 first, so retry twice.
        // Null if it never answered.
        public static TicketsScreen ReadTickets(UiTargetApp app, string accountId)
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                ScreenRobot.TypeInto(app, "ticket-search", "INPUT", accountId);
                ScreenRobot.ClickOn(app, "ticket-search-btn", "BUTTON");
                var state = ScreenRobot.WaitFor(app, "ticket-results", "SECTION", "data-state", new[] { "done", "error" }, settleMs: 750);
                if (state != "done") continue;
                var json = TryJs(app, "ticket-results", "SECTION", TicketsJs);
                var s = json != null ? ParseTickets(json) : TicketsCellByCell(app, accountId);
                if (!string.Equals(s.Account, accountId, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Arunika Tickets showed " + s.Account + "'s tickets when " + accountId + " was searched");
                if (string.IsNullOrWhiteSpace(s.AsOf)) throw new InvalidOperationException("Arunika Tickets screen has no as-of date");
            if (s.Tickets.Any(t => string.IsNullOrWhiteSpace(t.Id) || string.IsNullOrWhiteSpace(t.Opened) || string.IsNullOrWhiteSpace(t.Category) ||
                string.IsNullOrWhiteSpace(t.Subject) || string.IsNullOrWhiteSpace(t.Status)))
                throw new InvalidOperationException("Arunika Tickets screen has an incomplete ticket row");
                return s;
            }
            return null;
        }

        static TicketsScreen TicketsCellByCell(UiTargetApp app, string accountId)
        {
            var s = new TicketsScreen { State = "done", Account = ScreenRobot.Attr(app, "ticket-results", "SECTION", "data-account"), AsOf = IsoOrEmpty(ScreenRobot.Text(app, "as-of", "SPAN")) };
            if (!int.TryParse(ScreenRobot.Attr(app, "ticket-count", "P", "data-count"), out var count) || count < 0)
                throw new InvalidOperationException("Arunika Tickets ticket count is missing or invalid");
            for (var n = 1; n <= count; n++)
            {
                var id = ScreenRobot.Text(app, "t-" + n + "-id", "TD");
                var opened = ScreenRobot.Text(app, "t-" + n + "-opened", "TD");
                var category = ScreenRobot.Text(app, "t-" + n + "-category", "TD");
                var subject = ScreenRobot.Text(app, "t-" + n + "-subject", "SPAN");
                var status = ScreenRobot.Text(app, "t-" + n + "-status", "SPAN");
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(opened) || string.IsNullOrWhiteSpace(category) ||
                    string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(status))
                    throw new InvalidOperationException("Arunika Tickets screen is incomplete at ticket row " + n);
                var resolved = ScreenRobot.Text(app, "t-" + n + "-resolved", "TD");
                s.Tickets.Add(Ticket(id, opened, category, subject, status, resolved,
                    resolved == "" ? null : ScreenRobot.Text(app, "t-" + n + "-resolution", "DIV")));
            }
            return s;
        }

        // "Complaints logged today": (ticket, account) for every row.
        public static List<(string Ticket, string Account)> ReadRecent(UiTargetApp app)
        {
            ScreenRobot.ClickOn(app, "recent-btn", "BUTTON");
            var state = ScreenRobot.WaitFor(app, "recent", "SECTION", "data-state", new[] { "done" }, settleMs: 750);
            if (state != "done") throw new InvalidOperationException("Arunika Tickets did not show today's complaints (" + state + ").");
            var json = TryJs(app, "recent", "SECTION", RecentJs);
            if (json != null) return ParseRecent(json);
            int.TryParse(ScreenRobot.Attr(app, "recent", "SECTION", "data-count"), out var count);
            var rows = new List<(string, string)>();
            for (var n = 1; n <= count; n++) rows.Add((ScreenRobot.Text(app, "r-" + n + "-id", "TD"), ScreenRobot.Text(app, "r-" + n + "-account", "TD")));
            return rows;
        }
    }

    // What the robot read from the two systems' screens, saved in the same shape as the systems' data file
    // (samples/account_risk/mock_systems.json) so the scorer, the briefs and the write-back read it the same way.
    public class SystemsReading
    {
        public const string Path = "output/account_risk/systems_read.json";

        public string AsOf { get; set; }
        public string ReadAt { get; set; }
        public string Method { get; set; }
        public List<CrmRecord> Crm { get; } = new List<CrmRecord>();
        public List<string> NotInCrm { get; } = new List<string>();
        public Dictionary<string, List<ServiceTicket>> Tickets { get; } = new Dictionary<string, List<ServiceTicket>>(StringComparer.OrdinalIgnoreCase);
        // Accounts the robot could not read on a screen (e.g. Arunika Tickets never answered), with why: a person checks them.
        public Dictionary<string, string> Unread { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Where the reading's time went.
        public double Seconds { get; set; }
        public object Steps { get; set; }

        public void Save(string path = Path) => PipelineSteps.Write(path, new
        {
            about = "What the robot read from the Arunika Accounts and Tickets screens (build item 6). Same shape as the systems' data file.",
            asOf = AsOf, readAt = ReadAt, method = Method, seconds = Seconds,
            crm = Crm.Select(c => new
            {
                accountId = c.AccountId, company = c.Company, segment = c.Segment, products = c.Products, monthlyBillingIdr = c.MonthlyBillingIdr,
                contractStart = c.ContractStart, contractEnd = c.ContractEnd, contractStatus = c.ContractStatus, accountManager = c.AccountManager
            }),
            notInCrm = NotInCrm,
            unread = Unread.Select(kv => new { accountId = kv.Key, reason = kv.Value }),
            tickets = Tickets.SelectMany(kv => kv.Value.Select(t => new
            {
                accountId = kv.Key, ticketId = t.Id, opened = t.Opened, category = t.Category, subject = t.Subject,
                status = t.Status, resolved = t.Resolved, resolution = t.Resolution
            })),
            steps = Steps
        });
    }
}
