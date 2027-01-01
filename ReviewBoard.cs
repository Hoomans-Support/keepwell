using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace researchcopilot
{
    // One sticky note on an account's review board.
    public class BoardNote
    {
        public const string Systems = "systems", AccountManager = "account_manager", Director = "director", NextSteps = "next_steps";

        public string Account { get; set; }
        public string Quarter { get; set; }
        // Which column: Systems, AccountManager, Director or NextSteps.
        public string Column { get; set; }
        // Who wrote it: "Review robot", the account manager's or the director's name.
        public string Author { get; set; }
        public string Text { get; set; }
        // Where it came from: "Arunika Accounts", "Arunika Tickets", "Questionnaire", "Playbook", "Action Center".
        public string Source { get; set; }
        // yyyy-MM-dd
        public string Created { get; set; }
        // A playbook suggestion nobody has agreed yet (drawn dashed); agreed steps are solid.
        public bool Suggested { get; set; }
    }

    // The shared review board (item 3, option C): everything known about one account before and after the review
    // call, as sticky notes in four columns: what the systems show (the robot), what the account manager says, what the
    // director says, and the next steps (playbook suggestions until someone agrees them). The robot never interprets a
    // person's note; it only places it. Notes live in one list (a file now, Data Fabric on the tenant), so each person's
    // tool can add to it and the robot redraws the board.
    public static class ReviewBoard
    {
        static string H(string s) => WebUtility.HtmlEncode(s ?? "");

        // The robot's own notes for an account: one per warning sign (the first sentence of the playbook's words) and
        // the playbook's to-dos as suggested next steps. Facts only, no interpretation.
        public static List<BoardNote> RobotNotes(BriefInput b, string quarter)
        {
            var r = b.Result;
            var notes = new List<BoardNote>();
            BoardNote N(string column, string text, string source, bool suggested = false) =>
                new BoardNote { Account = r.AccountId, Quarter = quarter, Column = column, Author = "Review robot", Text = text, Source = source, Created = b.PreparedOn, Suggested = suggested };

            if (b.Crm != null)
                notes.Add(N(BoardNote.Systems, "Billing IDR " + b.Crm.MonthlyBillingIdr.ToString("N0", CultureInfo.InvariantCulture) + " a month; contract " + (b.Crm.ContractStatus ?? "").ToLowerInvariant() + ".", "Arunika Accounts"));
            // A rule whose to-do another rule replaced (R1/R2 when R11 fires on a lapsed contract) says the same thing: one note.
            foreach (var h in r.Hits.Where(h => !string.IsNullOrEmpty(h.Insight) && !string.IsNullOrEmpty(h.ToDo)))
                notes.Add(N(BoardNote.Systems, FirstSentence(h.Insight), h.Source == "Account manager" ? "Questionnaire" : h.Source));
            foreach (var h in r.Hits.Where(h => !string.IsNullOrEmpty(h.ToDo)))
                notes.Add(N(BoardNote.NextSteps, h.ToDo, "Playbook", suggested: true));
            return notes;
        }

        // The account manager's free-text answers as notes: one sticky per line, so "one thought per line" on the
        // questionnaire page becomes one note each. Word for word.
        public static List<BoardNote> AccountManagerNotes(BriefInput b, string quarter)
        {
            var r = b.Result;
            var picked = (b.Context ?? new List<ContextAnswer>()).Where(c => c.Question == "L1" || c.Question == "L2").Select(c => new BoardNote
            {
                Account = r.AccountId, Quarter = quarter, Column = BoardNote.AccountManager, Author = r.Manager,
                Text = (c.Question == "L1" ? "Why not renewed: " : "Done so far: ") + c.Answer, Source = "Questionnaire: " + c.Question, Created = b.PreparedOn
            });
            return picked.Concat((b.Notes ?? new List<AmNote>())
                .SelectMany(n => (n.Text ?? "").Split('\n').Select(line => (n, line: line.Trim())))
                .Where(x => x.line != "")
                .Select(x => new BoardNote
                {
                    Account = r.AccountId, Quarter = quarter, Column = BoardNote.AccountManager, Author = r.Manager,
                    Text = x.line, Source = "Questionnaire: " + x.n.Label, Created = b.PreparedOn
                })).ToList();
        }

        static string FirstSentence(string s)
        {
            var m = Regex.Match(s ?? "", @"^.*?[.!?](?=\s|$)");
            return m.Success ? m.Value : s;
        }

        static readonly (string Key, string Title, string Hint, string Css)[] Columns =
        {
            (BoardNote.Systems, "What the systems show", "Arunika Accounts, Arunika Tickets and the review answers, placed by the review robot", "sys"),
            (BoardNote.AccountManager, "Account manager", "From the questionnaire, one thought per note", "am"),
            (BoardNote.Director, "Director", "Before and after the review call", "dir"),
            (BoardNote.NextSteps, "Next steps", "Dashed: the playbook's suggestion. Solid: agreed", "next"),
        };

        public static string Html(BriefInput b, IEnumerable<BoardNote> allNotes)
        {
            var r = b.Result;
            var notes = allNotes.Where(n => string.Equals(n.Account, r.AccountId, StringComparison.OrdinalIgnoreCase)).ToList();
            var company = b.Crm?.Company ?? r.Name;
            var tierClass = Brand.TierClass(r.Tier);
            var s = new StringBuilder();
            s.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>Review board: ").Append(H(company)).Append("</title>")
             .Append(Brand.ThemeBoot).Append(Brand.Head()).Append(Css).Append("</head><body>");
            // Top bar as on the dashboard: logo, a way back, the theme button.
            s.Append("<header class=\"bar\">").Append(Brand.Lockup(22)).Append("<a class=\"back\" href=\"../dashboard.html#").Append(H(r.AccountId)).Append("\" aria-label=\"Dashboard\" title=\"Dashboard\"><svg width=\"20\" height=\"20\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\"><path d=\"M3 11 12 4l9 7\"/><path d=\"M5 10v10h5v-6h4v6h5V10\"/></svg></a>")
             .Append("<span class=\"bar-r\">").Append(Brand.ThemeButton).Append("</span></header><main>");
            s.Append("<div class=\"head\"><p class=\"meta\"><span class=\"mono\">").Append(H(r.AccountId)).Append("</span> &middot; Account manager ").Append(H(r.Manager)).Append("</p>");
            s.Append("<h1>Review board: ").Append(H(company)).Append("</h1>");
            s.Append("<p class=\"lede\"><span class=\"cls ").Append(tierClass).Append("\"><i aria-hidden=\"true\"></i>").Append(H(r.Tier)).Append("</span><span>").Append(H(r.Action)).Append(".</span></p></div>");
            s.Append("<div class=\"board\">");
            foreach (var col in Columns)
            {
                var these = notes.Where(n => n.Column == col.Key).ToList();
                s.Append("<section class=\"col ").Append(col.Css).Append("\" aria-labelledby=\"h-").Append(col.Css).Append("\"><h2 id=\"h-").Append(col.Css).Append("\"><span class=\"sw\" aria-hidden=\"true\"></span>").Append(H(col.Title))
                 .Append("<span class=\"count\">").Append(these.Count).Append("<span class=\"vh\">").Append(these.Count == 1 ? " note" : " notes").Append("</span></span></h2><p class=\"hint\">").Append(H(col.Hint)).Append("</p>");
                if (these.Count == 0) s.Append("<p class=\"empty\">No notes yet.</p>");
                foreach (var n in these)
                    s.Append("<article class=\"note").Append(n.Suggested ? " suggested" : "").Append("\">")
                     .Append("<p class=\"text\">").Append(H(n.Text)).Append("</p><p class=\"by\">").Append(H(n.Author)).Append(" &middot; ").Append(H(n.Source)).Append("</p></article>");
                s.Append("</section>");
            }
            s.Append("</div></main>")
             .Append(Brand.ThemeJs).Append("</body></html>");
            return s.ToString();
        }

        // Keepwell, light and dark (tokens from Brand.Head()), matched to the dashboard (15 Nov): top bar, sentence-case
        // headings, one white card whose four columns are split by hairlines. A note's colour says whose voice it is:
        // the systems (mist, the robot's facts), the account manager (warm paper), the director (ink), next steps (green
        // thread: dashed = suggested, solid = agreed). Coral appears only on the tier dot, when the account is a retention case.
        const string Css = @"<style>
* { box-sizing:border-box; }
body { margin:0; background:var(--mist); color:var(--ink); font:15px/1.5 var(--sans); -webkit-font-smoothing:antialiased; }
@media (prefers-color-scheme: dark) { :root:not([data-theme=light]) body { background:#0f1012; } }
:root[data-theme=dark] body { background:#0f1012; }
a { color:inherit; } a:focus-visible { outline:2px solid var(--ink); outline-offset:2px; border-radius:6px; }
.mono { font-family:var(--mono); font-size:13px; }
.vh { position:absolute; width:1px; height:1px; overflow:hidden; clip:rect(0 0 0 0); white-space:nowrap; }
.bar { position:sticky; top:0; z-index:2; height:60px; display:flex; align-items:center; gap:20px; padding:0 20px 0 24px; background:var(--card); border-bottom:1px solid var(--hair); }
.back { font-size:14px; color:var(--slate); text-decoration:none; padding:0; width:44px; justify-content:center; min-height:44px; display:inline-flex; align-items:center; border-radius:8px; }
.back:hover { background:var(--mist); color:var(--ink); }
.bar-r { margin-left:auto; display:flex; align-items:center; }
main { max-width:1400px; padding:28px 32px 40px; }
.meta { margin:0; font-size:13px; color:var(--slate); }
h1 { font-size:28px; font-weight:500; letter-spacing:-.025em; line-height:1.2; margin:4px 0 8px; }
.lede { margin:0; display:flex; align-items:center; gap:8px 16px; flex-wrap:wrap; }
.lede > span:last-child { color:var(--slate); }
.cls { display:inline-flex; align-items:center; gap:7px; font-weight:600; white-space:nowrap; }
.cls i { width:8px; height:8px; border-radius:50%; background:var(--ink); flex:none; }
.cls.retention i { background:var(--spark); } .cls.noaction i { background:var(--idle); } .cls.person i { background:transparent; border:1.5px solid var(--ink); }
.board { margin-top:22px; display:grid; grid-template-columns:repeat(4, minmax(0, 1fr)); background:var(--card); border:1px solid var(--hair); border-radius:14px; }
.col { padding:18px 20px 20px; border-left:1px solid var(--hair); min-width:0; }
.col:first-child { border-left:0; }
h2 { margin:0; font-size:15px; font-weight:600; letter-spacing:-.01em; display:flex; align-items:center; gap:8px; }
h2 .sw { width:10px; height:10px; border-radius:3px; flex:none; }
.sys h2 .sw { background:var(--mist); border:1px solid var(--slate); } .am h2 .sw { background:#f2d98d; } .dir h2 .sw { background:var(--ink); } .next h2 .sw { background:var(--thread); }
.count { margin-left:auto; font-size:13px; font-weight:500; color:var(--slate); }
.hint { margin:2px 0 14px; color:var(--slate); font-size:13px; line-height:1.4; }
.empty { color:var(--slate); font-size:13px; margin:0; padding:12px 0; }
.note { border-radius:10px; padding:12px 14px 10px; margin:0 0 10px; border:1px solid transparent; animation:rise .45s ease both; transition:transform .15s ease, box-shadow .15s ease; }
.note:hover { transform:translateY(-2px); box-shadow:0 6px 16px rgba(15,16,18,.10); }
.col:nth-child(2) .note { animation-delay:.08s; } .col:nth-child(3) .note { animation-delay:.16s; } .col:nth-child(4) .note { animation-delay:.24s; }
.note + .note { animation-delay:calc(var(--d, 0s) + .06s); }
@keyframes rise { from { opacity:0; transform:translateY(8px); } to { opacity:1; transform:none; } }
@media (prefers-reduced-motion: reduce) { .note { animation:none; transition:none; } .note:hover { transform:none; } }
.note .text { margin:0 0 6px; font-size:14px; line-height:1.45; }
.note .by { margin:0; font-size:12px; line-height:1.35; color:var(--slate); }
.sys .note { background:var(--mist); }
.am .note { background:#fcf3d6; color:#1d1a10; } .am .note .by { color:#5e5640; }
.dir .note { background:var(--ink); color:var(--page); } .dir .note .by { color:var(--page); opacity:.8; }
.next .note { background:var(--thread-soft); }
.note.suggested { background:transparent !important; border:1.5px dashed var(--thread); color:var(--ink); }
.note.suggested .by { color:var(--slate); }
.foot { margin:16px 0 0; color:var(--slate); font-size:13px; }
@media (prefers-color-scheme: dark) { :root:not([data-theme=light]) .am .note { background:#3a3320; color:#f3ecd6; } :root:not([data-theme=light]) .am .note .by { color:#c9bd98; } }
:root[data-theme=dark] .am .note { background:#3a3320; color:#f3ecd6; } :root[data-theme=dark] .am .note .by { color:#c9bd98; }
@media (max-width:1100px) { .board { grid-template-columns:1fr 1fr; } .col:nth-child(3) { border-left:0; } .col:nth-child(n+3) { border-top:1px solid var(--hair); } }
@media (max-width:640px) { .bar { padding:0 12px 0 16px; gap:8px; } .back { padding:0 8px; } main { padding:20px 16px 32px; } h1 { font-size:24px; }
  .board { grid-template-columns:1fr; } .col { border-left:0; padding:16px; } .col + .col { border-top:1px solid var(--hair); } }
@media print { .bar-r, .back { display:none; } .bar { position:static; } }
</style>";
    }
}
