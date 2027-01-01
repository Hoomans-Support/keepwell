using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The mock Arunika Accounts and Tickets pages, driven in headless Chrome by a small script (no UiPath robot needed):
    // the CRM's review panel refuses an incomplete review, saves a complete one and still shows it after a reload; the
    // Arunika Tickets logs a complaint with the next ticket number, lists it under "Complaints logged today", and shows it
    // in the account's tickets. This proves the pages before the robots run on them on a desktop.
    public class TestMockPagesInBrowser : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var chrome = new[]
            {
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
            }.FirstOrDefault(File.Exists);
            if (chrome == null) { Log("No Chrome or Edge on this machine; page test skipped.", LogLevel.Warn); return; }

            // GIVEN freshly written pages and a harness that drives them in a frame
            var pages = MockSystems.Write(DemoBriefs.SystemsData, "output/_test/systems");
            var harness = Path.Combine(Path.GetDirectoryName(pages.Crm), "harness.html");
            File.WriteAllText(harness, Harness.Replace("/*CRM*/", new Uri(pages.Crm).AbsoluteUri).Replace("/*SD*/", new Uri(pages.ServiceDesk).AbsoluteUri));

            // WHEN headless Chrome runs it (a fresh profile, so nothing saved from earlier runs)
            var profile = Path.Combine(Path.GetTempPath(), "rpc-pages-" + Guid.NewGuid().ToString("N"));
            var psi = new ProcessStartInfo(chrome) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "--headless=new", "--disable-gpu", "--allow-file-access-from-files", "--user-data-dir=" + profile, "--virtual-time-budget=30000", "--dump-dom", new Uri(harness).AbsoluteUri })
                psi.ArgumentList.Add(a);
            string dom;
            using (var p = Process.Start(psi))
            {
                p.ErrorDataReceived += (_, __) => { };
                p.BeginErrorReadLine();
                dom = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(90000)) { try { p.Kill(true); } catch { } }
            }
            try { Directory.Delete(profile, true); } catch { }

            var m = Regex.Match(dom, "<pre id=\"harness-result\">(.*?)</pre>", RegexOptions.Singleline);
            testing.VerifyExpression(m.Success, "The harness should report a result");
            if (!m.Success) return;
            var json = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
            Log(json);
            var r = JsonDocument.Parse(json).RootElement;
            string S(params string[] path) { var e = r; foreach (var k in path) { if (!e.TryGetProperty(k, out e)) return null; } return e.ValueKind == JsonValueKind.String ? e.GetString() : e.GetRawText(); }
            testing.VerifyExpression(S("error") == null, "The harness should run without a script error: " + S("error"));

            // THEN the CRM review panel shows under a found account, empty at first
            testing.VerifyExpression(S("panel") == "true" && S("lastBefore") == "", "The review panel should show, with no review yet");
            // ...shows the result read-only, the form only behind "Edit review" (which opens it, never closes it)
            testing.VerifyExpression(S("formHiddenAtFirst") == "true" && S("formOpenAfterEdit") == "true", "The review form should be hidden until Edit review opens it");
            // ...refuses a review with no status
            testing.VerifyExpression(S("errorState") == "error" && (S("errorText") ?? "").Contains("Pick a status"), "A review with no status should be refused: " + S("errorText"));
            // ...saves a complete one and shows what it saved
            testing.VerifyExpression(S("saved", "state") == "saved" && S("saved", "quarter") == "2026-Q4" && S("saved", "status") == "Retention case" && S("saved", "callBy") == "2026-11-27",
                "The saved review should read back as 2026-Q4 / Retention case / 2026-11-27");
            testing.VerifyExpression(S("formClosedAfterSave") == "true", "After saving, the form should close and Saved. stay visible");
            // ...keeps it after a reload, and only for that account
            testing.VerifyExpression(S("afterReload") == "Retention case", "The review should survive a reload");
            testing.VerifyExpression(S("hashChange") == "ENT-2042" && S("otherAccountLast") == "", "Changing the address searches the other account, which has no review");

            // AND Arunika Tickets logs a complaint with the next ticket number
            testing.VerifyExpression(S("recentBefore") == "0", "No complaints logged today at first");
            testing.VerifyExpression(S("logged", "state") == "logged" && S("logged", "ticket") == "SD-58752", "The complaint should be logged as SD-58752; got " + S("logged", "ticket"));
            testing.VerifyExpression(S("logEmpty") == "error", "A complaint with no text should be refused");
            // ...lists it under today's complaints
            testing.VerifyExpression(S("recent", "count") == "1" && S("recent", "id") == "SD-58752" && S("recent", "account") == "ENT-2051", "Today's complaints should list SD-58752 for ENT-2051");
            // ...and shows it first in the account's tickets, open, dated the as-of day
            // 5 since 15 Nov: 3 complaints + 1 request (SD-58470) in the data, plus the one just logged.
            testing.VerifyExpression(S("search", "count") == "5" && S("search", "first") == "SD-58752" && S("search", "status") == "Open" && S("search", "opened") == "20 Nov 2026",
                "ENT-2051 should now show 5 tickets, SD-58752 first, Open, 20 Nov 2026");
        }

        const string Harness = """
<!doctype html><html><head><meta charset="utf-8"><title>harness</title></head><body>
<iframe id="f" style="width:1000px;height:900px"></iframe>
<script>
const CRM = "/*CRM*/", SD = "/*SD*/";
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function until(fn, ms) { const t0 = Date.now(); while (Date.now() - t0 < (ms || 8000)) { try { if (fn()) return true; } catch (e) {} await sleep(50); } return false; }
let n = 0;
function load(src) { return new Promise(res => { const f = document.getElementById("f"); f.onload = () => res(f.contentWindow); f.src = src.replace("#", "?r=" + (++n) + "#") + (src.includes("#") ? "" : "?r=" + n); }); }
(async () => {
  const out = {};
  try {
    let w = await load(CRM), d = w.document;
    d.getElementById("account-search").value = "ENT-2041"; d.getElementById("search-form").requestSubmit();
    await until(() => d.getElementById("result").dataset.state === "found");
    out.panel = !!d.getElementById("review-panel");
    out.lastBefore = d.getElementById("rv-last").dataset.status;
    out.formHiddenAtFirst = d.getElementById("rv-form").hidden;
    d.getElementById("rv-edit").click(); d.getElementById("rv-edit").click();
    out.formOpenAfterEdit = !d.getElementById("rv-form").hidden;
    d.getElementById("rv-quarter").value = "2026-Q4"; d.getElementById("rv-save").click();
    out.errorState = d.getElementById("rv-result").dataset.state; out.errorText = d.getElementById("rv-result").textContent;
    d.getElementById("rv-status-retention-case").click();
    d.getElementById("rv-next-step").value = "Brief to Dewi Lestari."; d.getElementById("rv-call-by").value = "2026-11-27"; d.getElementById("rv-brief").value = "ENT-2041_brief.pdf";
    d.getElementById("rv-save").click();
    await until(() => d.getElementById("rv-result").dataset.state === "saved");
    const last = d.getElementById("rv-last").dataset;
    out.saved = { state: d.getElementById("rv-result").dataset.state, quarter: last.quarter, status: last.status, callBy: last.callBy };
    out.formClosedAfterSave = d.getElementById("rv-form").hidden && d.getElementById("rv-result").offsetParent !== null;

    w = await load(CRM + "#ENT-2041"); d = w.document;
    await until(() => d.getElementById("result").dataset.state === "found");
    out.afterReload = d.getElementById("rv-last").dataset.status;
    w.location.hash = "ENT-2042";
    await until(() => d.getElementById("result").dataset.state === "found" && d.getElementById("account-card").dataset.account === "ENT-2042");
    out.hashChange = d.getElementById("account-card").dataset.account;
    out.otherAccountLast = d.getElementById("rv-last").dataset.status;

    w = await load(SD); d = w.document;
    d.getElementById("recent-btn").click(); await until(() => d.getElementById("recent").dataset.state === "done");
    out.recentBefore = d.getElementById("recent").dataset.count;
    d.getElementById("log-account").value = "ent-2051"; d.getElementById("log-subject").value = "Field sensors offline in Jambi"; d.getElementById("log-form").requestSubmit();
    out.logged = { state: d.getElementById("log-result").dataset.state, ticket: d.getElementById("log-result").dataset.ticket };
    d.getElementById("log-form").requestSubmit();
    out.logEmpty = d.getElementById("log-result").dataset.state;
    d.getElementById("recent-btn").click(); await until(() => d.getElementById("recent").dataset.state === "done");
    out.recent = { count: d.getElementById("recent").dataset.count, id: (d.getElementById("r-1-id") || {}).textContent, account: (d.getElementById("r-1-account") || {}).textContent };
    d.getElementById("ticket-search").value = "ENT-2051"; d.getElementById("search-form").requestSubmit();
    await until(() => d.getElementById("ticket-results").dataset.state === "done");
    out.search = { count: d.getElementById("ticket-count").dataset.count, first: d.getElementById("t-1-id").textContent, status: d.getElementById("t-1-status").textContent, opened: d.getElementById("t-1-opened").textContent };
  } catch (e) { out.error = String(e && e.stack || e); }
  const pre = document.createElement("pre"); pre.id = "harness-result"; pre.textContent = JSON.stringify(out); document.body.appendChild(pre);
})();
</script></body></html>
""";
    }
}
