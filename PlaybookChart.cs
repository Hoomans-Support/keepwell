using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;

namespace researchcopilot
{
    // Draws the playbook as a flowchart page, straight from playbook.xlsx, so the picture is always exactly what the
    // robot applies: change a threshold in Excel and the chart changes with it. Nothing here decides anything;
    // it only shows the path AccountRisk.Score follows, in the same order. Optionally one example account is walked
    // through it: its values appear next to the signals, its fired rules light up and the points add up.
    public static class PlaybookChart
    {
        static readonly Dictionary<string, string> Words = new Dictionary<string, string>
        {
            ["<="] = "at most", ["<"] = "under", [">="] = "at least", [">"] = "over", ["="] = "is"
        };

        // How each source reaches the robot. Sources not listed here are shown without a note.
        static readonly Dictionary<string, string> HowCollected = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["Arunika Accounts"] = "read from the Accounts screen by the robot",
            ["Arunika Tickets"] = "read from the Arunika Tickets screen by the robot",
            ["Account manager"] = "answered in the review questionnaire (link by email; a reminder if there's no answer)",
            ["Client survey"] = "from the client's own survey, when there is one"
        };

        public static string Html(Playbook book, RiskResult example = null, int testAccounts = 0, Account exampleAccount = null)
        {
            string E(string s) => WebUtility.HtmlEncode(s ?? "");
            string Plain(SignalDef s) => string.IsNullOrEmpty(s?.Meaning) ? s?.Name : s.Meaning.Split(new[] { ". " }, System.StringSplitOptions.None)[0].TrimEnd('.');
            var fired = example?.Hits.Select(h => h.Rule).ToHashSet() ?? new HashSet<string>();
            var top = book.Tiers.FirstOrDefault();
            var lowest = book.Tiers.LastOrDefault();
            var sb = new StringBuilder();
            sb.Append(Head.Replace("/*BOOT*/", Brand.ThemeBoot).Replace("/*BRAND*/", Brand.Head()).Replace("/*LOCKUP*/", Brand.Lockup(22)).Replace("/*THEME*/", Brand.ThemeButton));

            // Lane A: once per playbook change, not per account.
            sb.Append("<section class=\"lane\" id=\"lane-change\"><div class=\"lane-title\">When the commercial team changes the playbook</div>")
              .Append("<div class=\"step gate\" id=\"step-gate\"><h2><span class=\"n\">✓</span>The change is tested before it goes live</h2><p>The robot scores ")
              .Append(testAccounts > 0 ? testAccounts + " " : "the ")
              .Append("hand-written test accounts with the changed playbook. If any lands in a different tier than the commercial team wrote down, the change is stopped and those accounts are named. ")
              .Append("This happens once per change, not for every account.</p></div></section>");

            // Lane B: every account.
            sb.Append("<section class=\"lane\" id=\"lane-account\"><div class=\"lane-title\">For every account, steps 1 to 6</div>");
            sb.Append("<div class=\"step trigger\" id=\"step-trigger\"><b>Starts</b> every quarter for every account. Between quarters, a new complaint re-scores its account with the fresh Arunika Tickets numbers ")
              .Append("and the account manager's answers from the last review. If that makes a new rule fire or lifts the tier, a review is queued and the account manager answers only the complaint questions. ")
              .Append("Otherwise the complaint is recorded and nobody is asked.</div>");

            if (example != null)
            {
                var sum = example.Hits.Where(h => !h.IsDiscussion).ToList();
                sb.Append("<div class=\"example\" id=\"example\"><b>Worked example: ").Append(E(example.Name)).Append("</b>. Its values are shown next to each signal in step 1, ")
                  .Append("the rules that fire are highlighted in step 3: ")
                  .Append(sum.Count == 0 ? "no rule fires" : string.Join(" + ", sum.Select(h => h.Points)) + " = " + example.Points)
                  .Append(" points → <b>").Append(E(example.Tier)).Append("</b>.</div>");
            }

            // 1. Signals, grouped by where they come from and how they're collected; plain meaning first, name small.
            sb.Append("<div class=\"arrow\"></div><div class=\"step\" id=\"step-signals\"><h2><span class=\"n\">1</span>Gather the signals</h2><div class=\"sources\">");
            foreach (var g in book.Signals.GroupBy(s => s.Source))
            {
                sb.Append("<div class=\"source\"><h3>").Append(E(g.Key)).Append("</h3>");
                if (HowCollected.TryGetValue(g.Key, out var how)) sb.Append("<p class=\"how\">").Append(E(how)).Append("</p>");
                sb.Append("<ul>");
                foreach (var s in g)
                {
                    sb.Append("<li>").Append(E(Plain(s))).Append(s.Required ? "" : " <span class=\"opt\">optional</span>");
                    if (exampleAccount != null && exampleAccount.Signals.TryGetValue(s.Name, out var v))
                        sb.Append(" <span class=\"val\">").Append(E(v.Replace('_', ' '))).Append("</span>");
                    sb.Append("<br><code class=\"small\">").Append(E(s.Name)).Append("</code></li>");
                }
                sb.Append("</ul></div>");
            }
            sb.Append("</div></div>");

            // 2. Missing required signal: a named person fixes it; the account comes back on the next run.
            sb.Append("<div class=\"arrow\"></div><div class=\"row\"><div class=\"step decision\" id=\"step-missing\"><h2><span class=\"n\">2</span>Any required signal missing or unreadable?</h2>")
              .Append("<p>Checked before any points are added, including a value outside its allowed range.</p></div><div class=\"branch\"><span class=\"yes\">yes</span><div class=\"end human\" id=\"end-human\">")
              .Append("<b>A person fixes the data</b><br>Sales operations finds the account in the CRM, or the account manager answers after the reminder. ")
              .Append("The account is checked again on the next run. It is never scored as zero.</div></div></div>");

            // 3. Scored rules, how they stack, then discussion points.
            sb.Append("<div class=\"arrow\"><span>no</span></div><div class=\"step\" id=\"step-rules\"><h2><span class=\"n\">3</span>Each rule that fires adds its points</h2><table><thead><tr><th>Rule</th><th>Fires when</th><th>Points</th></tr></thead><tbody>");
            foreach (var r in book.Rules.Where(r => r.Points != 0))
                sb.Append("<tr id=\"rule-").Append(E(r.Id)).Append("\"").Append(fired.Contains(r.Id) ? " class=\"hit\"" : "").Append("><td><b>").Append(E(r.Id)).Append("</b></td><td>")
                  .Append(E(r.Why)).Append(string.IsNullOrEmpty(r.AtLeastTier) ? "" : " <span class=\"lift\">at least " + E(r.AtLeastTier) + "</span>")
                  .Append("<br><code class=\"small\">").Append(E(r.Signal)).Append(" ").Append(E(Words.TryGetValue(r.Test, out var w) ? w : r.Test)).Append(" ").Append(E(r.Value))
                  .Append("</code></td><td class=\"pts\">+").Append(r.Points).Append("</td></tr>");
            sb.Append("</tbody></table>");
            var stacks = book.Rules.Where(r => r.Points > 0).GroupBy(r => r.Signal).Where(g => g.Count() > 1).ToList();
            if (stacks.Count > 0)
                sb.Append("<p class=\"note\" id=\"stacking\">Rules add up. ")
                  .Append(string.Join(" ", stacks.Select(g => string.Join(" and ", g.Select(r => E(r.Id))) + " can fire together on the same signal (+"
                      + g.Sum(r => r.Points) + (g.Count() == 2 ? " when both do)." : " when all of them do)."))))
                  .Append("</p>");
            var discuss = book.Rules.Where(r => r.Points == 0).ToList();
            if (discuss.Count > 0)
            {
                sb.Append("<div class=\"discuss\" id=\"step-discuss\"><b>Discussion points (0 points, never change the tier):</b><ul>");
                foreach (var r in discuss)
                    sb.Append("<li id=\"rule-").Append(E(r.Id)).Append("\"").Append(fired.Contains(r.Id) ? " class=\"hit\"" : "").Append("><b>").Append(E(r.Id)).Append("</b> ")
                      .Append(E(r.Why)).Append(" <code class=\"small\">").Append(E(r.Signal)).Append(" ").Append(E(Words.TryGetValue(r.Test, out var w) ? w : r.Test))
                      .Append(" ").Append(E(r.Value)).Append("</code></li>");
                sb.Append("</ul></div>");
            }
            sb.Append("</div>");

            // 4. Tiers as point ranges, with the "at least tier" lift.
            sb.Append("<div class=\"arrow\"></div><div class=\"step\" id=\"step-tiers\"><h2><span class=\"n\">4</span>Total points pick the tier</h2><div class=\"tiers\">");
            for (var i = 0; i < book.Tiers.Count; i++)
            {
                var t = book.Tiers[i];
                var range = i == 0 ? t.FromPoints + " or more"
                    : i == book.Tiers.Count - 1 ? "under " + book.Tiers[i - 1].FromPoints
                    : t.FromPoints + " to " + (book.Tiers[i - 1].FromPoints - 1);
                sb.Append("<div class=\"tier").Append(example != null && example.Tier == t.Name ? " hit" : "").Append("\" id=\"tier-").Append(E(Slug(t.Name)))
                  .Append("\"><div class=\"from\">").Append(range).Append(" points</div><b>").Append(E(t.Name)).Append("</b><p>").Append(E(t.Action)).Append("</p></div>");
            }
            sb.Append("</div>");
            var lifts = book.Rules.Where(r => !string.IsNullOrEmpty(r.AtLeastTier)).ToList();
            if (lifts.Count > 0)
                sb.Append("<p class=\"note\">Then a fired rule can lift the tier: ")
                  .Append(string.Join("; ", lifts.Select(r => E(r.Id) + " means at least " + E(r.AtLeastTier)))).Append(", whatever the points.</p>");
            sb.Append("</div>");

            // 5. Branch: only tiers that need a call get a brief; the lowest tier is just recorded.
            var withCall = book.Tiers.Where(t => t != lowest).Select(t => E(t.Name)).ToList();
            sb.Append("<div class=\"arrow\"></div><div class=\"row\"><div class=\"step\" id=\"step-prepare\"><h2><span class=\"n\">5</span>")
              .Append(string.Join(" or ", withCall)).Append(": the robot prepares the call</h2>")
              .Append("<p>The director gets a brief for the review call: the complaint history, what the account manager prepares, a checklist for the call and the account manager's answers word for word; the account manager gets the preparation list by email. ")
              .Append("The robot never proposes a discount; people decide in the call.</p>");
            if (book.Authority.Count > 0)
                sb.Append("<p class=\"note\">Discount authority, for reference (the playbook's Authority sheet): ")
                  .Append(string.Join(" · ", book.Authority.Select(a => E(a.Key) + ": up to " + a.Value + "%"))).Append(". Above that, the business unit director decides.</p>");
            sb.Append("</div>");
            if (lowest != null)
                sb.Append("<div class=\"branch\"><span class=\"yes\">").Append(E(lowest.Name)).Append("</span><div class=\"end\" id=\"end-quiet\"><b>Recorded</b><br>")
                  .Append(E(lowest.Action)).Append(".</div></div>");
            sb.Append("</div>");

            // 6. The outcome, recorded; only the top tier needs the director's sign-off.
            sb.Append("<div class=\"arrow\"></div><div class=\"step outcome\" id=\"step-outcome\"><h2><span class=\"n\">6</span>After the call, the outcome is recorded in Action Center</h2>")
              .Append("<p>The checklist ticked, the agreed action (renew as is, renegotiate, escalate or no action), an owner and a due date. ");
            if (top != null && withCall.Count > 1)
                sb.Append("A ").Append(E(top.Name.ToLowerInvariant())).Append(" is signed off by the business unit director; ")
                  .Append(string.Join(" and ", withCall.Skip(1).Select(n => "a " + n.ToLowerInvariant()))).Append(" is recorded by the account manager. ");
            sb.Append("Each outcome is kept in the review register, so next quarter's review can compare.</p></div></section>");

            sb.Append("<p class=\"foot\">" + Brand.Mark(16) + "<span>Drawn by the robot from <code>").Append(E(System.IO.Path.GetFileName(book.Path ?? "")))
              .Append("</code>. The commercial team owns every number and sentence; the robot only checks and applies them.</span></p></main>" + Brand.ThemeJs + "</body></html>");
            return sb.ToString();
        }

        static string Slug(string s) => new string((s ?? "").ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());

        const string Head = """
<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Retention playbook</title>
/*BOOT*/
/*BRAND*/
<style>
  /* Keepwell look (Brand.cs tokens), matched to the dashboard (15 Nov): top bar, sentence-case headings, one white
     card per step on the canvas, hairlines inside instead of nested boxes. The green thread marks the worked
     example's path; coral stays reserved for a retention case. */
  :root { --canvas:var(--mist); }
  @media (prefers-color-scheme: dark) { :root:not([data-theme=light]) { --canvas:#0f1012; } }
  :root[data-theme=dark] { --canvas:#0f1012; }
  * { box-sizing: border-box; }
  body { margin:0; font:15px/1.55 var(--sans); color:var(--ink); background:var(--canvas); -webkit-font-smoothing:antialiased; }
  a { color:inherit; } a:focus-visible { outline:2px solid var(--ink); outline-offset:2px; border-radius:6px; }
  .bar { position:sticky; top:0; z-index:2; height:60px; display:flex; align-items:center; gap:20px; padding:0 20px 0 24px; background:var(--card); border-bottom:1px solid var(--hair); }
  .back { font-size:14px; color:var(--slate); text-decoration:none; padding:0 12px; min-height:44px; display:inline-flex; align-items:center; border-radius:8px; }
  .back:hover { background:var(--mist); color:var(--ink); }
  .bar-r { margin-left:auto; display:flex; align-items:center; }
  main { max-width:1040px; margin:0 auto; padding:28px 24px 40px; }
  h1 { font-size:28px; font-weight:500; letter-spacing:-.025em; line-height:1.2; margin:0 0 6px; } .sub { color:var(--slate); margin:0 0 28px; max-width:720px; }
  .lane { margin-bottom:28px; }
  .lane-title { font-size:18px; font-weight:600; letter-spacing:-.015em; color:var(--ink); margin:0 0 12px; }
  .step { background:var(--card); border:1px solid var(--hair); border-radius:14px; padding:20px 24px; }
  .step h2 { font-size:18px; font-weight:600; letter-spacing:-.015em; margin:0 0 10px; display:flex; align-items:center; gap:12px; } .step p { margin:0 0 6px; }
  .n { display:inline-grid; place-items:center; width:28px; height:28px; border-radius:50%; background:var(--ink); color:var(--card); font:600 13px/1 var(--sans); flex:none; }
  .gate .n { background:var(--thread); }
  .trigger p, .decision p { color:var(--slate); }
  .row { display:flex; gap:12px; align-items:stretch; flex-wrap:wrap; } .row > .step { flex:1; min-width:280px; }
  .branch { display:flex; align-items:center; gap:10px; } .yes { font-size:13px; font-weight:500; color:var(--slate); }
  .arrow { height:28px; position:relative; margin-left:37px; border-left:1.5px solid var(--slate); }
  .arrow::after { content:''; position:absolute; left:-5px; bottom:0; width:7px; height:7px; border-right:1.5px solid var(--slate); border-bottom:1.5px solid var(--slate); transform:rotate(45deg); }
  .arrow span { position:absolute; left:10px; top:4px; font-size:13px; font-weight:500; color:var(--slate); }
  .sources { display:grid; grid-template-columns:repeat(auto-fit, minmax(210px, 1fr)); gap:0; border-top:1px solid var(--hair); }
  .source { padding:14px 18px 4px 0; }
  .source + .source { padding-left:18px; border-left:1px solid var(--hair); }
  .source h3 { font-size:15px; font-weight:600; color:var(--ink); margin:0; }
  .how { font-size:13px; color:var(--slate); margin:2px 0 8px !important; }
  .source ul { margin:0; padding-left:18px; } .source li { margin-bottom:8px; font-size:14px; } .opt { font-size:12px; color:var(--slate); }
  .val { display:inline-block; font:500 12px/1.5 var(--mono); padding:0 8px; border-radius:6px; background:var(--thread-soft); color:var(--thread-ink); }
  code { font-family: var(--mono); font-size: 12.5px; } code.small { font-size:12px; color:var(--slate); }
  table { width:100%; border-collapse:collapse; font-size:14px; } th, td { text-align:left; padding:10px 12px 10px 0; border-top:1px solid var(--hair); vertical-align:top; }
  th { font-size:12px; font-weight:500; color:var(--slate); border-top:0; padding-top:4px; }
  td:first-child b { font-family:var(--mono); font-weight:500; }
  td:first-child, th:first-child { padding-left:8px; }
  .pts { font-weight:600; white-space:nowrap; text-align:right; }
  tr.hit td { background:var(--thread-soft); } li.hit { background:var(--thread-soft); border-radius:6px; padding:2px 6px; }
  .lift { display:inline-block; font-size:12px; font-weight:500; padding:0 8px; border-radius:6px; border:1px solid var(--hair); color:var(--ink); }
  .discuss { margin-top:16px; padding-top:14px; border-top:1px solid var(--hair); }
  .discuss ul { margin:8px 0 0; padding-left:18px; } .discuss li { margin-bottom:4px; }
  .tiers { display:grid; grid-template-columns:repeat(auto-fit, minmax(220px, 1fr)); border-top:1px solid var(--hair); }
  .tier { padding:14px 18px 6px 0; } .tier + .tier { padding-left:18px; border-left:1px solid var(--hair); } .tier p { margin:4px 0 0; color:var(--slate); font-size:14px; }
  .tier b { display:inline-flex; align-items:center; gap:8px; font-size:16px; }
  .tier b::before { content:''; width:8px; height:8px; border-radius:50%; background:var(--idle); }
  #tier-retention-case b::before { background:var(--spark); } #tier-check-in-call b::before { background:var(--ink); }
  .tier.hit { background:var(--thread-soft); border-radius:8px; padding-left:12px; padding-right:12px; }
  .from { font-size:13px; font-weight:500; color:var(--slate); margin-bottom:4px; }
  .note { margin:12px 0 0; color:var(--slate); font-size:14px; }
  .example { margin:12px 0 0; padding:14px 18px; border-radius:10px; background:var(--thread-soft); color:var(--ink); }
  .end { border:1.5px dashed var(--hair); border-radius:12px; padding:12px 14px; font-size:14px; max-width:290px; background:var(--card); }
  .foot { color:var(--slate); font-size:13px; margin:8px 0 0; display:flex; align-items:center; gap:10px; }
  @media (max-width:700px) { .bar { padding:0 12px 0 16px; gap:8px; } .back { padding:0 8px; } main { padding:20px 16px 32px; } h1 { font-size:24px; } .step { padding:16px; }
    .source + .source, .tier + .tier { padding-left:0; border-left:0; border-top:1px solid var(--hair); } .branch { flex-wrap:wrap; } }
  @media print { .bar-r, .back { display:none; } .bar { position:static; } }
</style></head>
<body><header class="bar">/*LOCKUP*/<a class="back" href="dashboard.html#scoring" aria-label="Dashboard" title="Dashboard"><svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 11 12 4l9 7"/><path d="M5 10v10h5v-6h4v6h5V10"/></svg></a><span class="bar-r">/*THEME*/</span></header>
<main><h1>How the retention playbook decides</h1><p class="sub">Every account goes through steps 1 to 6, in order. The playbook itself is tested whenever it changes.</p>
""";
    }
}
