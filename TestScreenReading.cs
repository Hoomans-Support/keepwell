using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Build item 6 without a desktop: the exact scripts the robot runs on the Arunika Accounts and Tickets screens are run
    // on the real pages in headless Chrome, for every queued account (ENT-2049's first Arunika Tickets search answers 503
    // and is retried). What they read is parsed and saved the way the robot saves it, and the review scored on that
    // reading must give every account the same signals, tier and points as the review scored on the systems' data file.
    // An account the robot could not read goes to a person, with the reason.
    public class TestScreenReading : CodedWorkflow
    {
        const string Queue = "samples/account_risk/review_queue_demo.json";
        const string Responses = "samples/account_risk/responses";

        [TestCase]
        public void Execute()
        {
            // GIVEN what the screens show, as text
            testing.VerifyExpression(SystemsScreens.Rupiah("Rp 186.000.000") == 186000000, "Rp 186.000.000 should read as 186000000");
            var one = SystemsScreens.ParseTickets("{\"state\":\"done\",\"account\":\"ENT-2041\",\"asOf\":\"20 Nov 2026\",\"count\":1,\"rows\":[{\"id\":\"SD-1\",\"opened\":\"3 Oct 2026\",\"category\":\"Complaint\",\"subject\":\"x\",\"status\":\"Resolved\",\"resolved\":\"9 Oct 2026\",\"resolution\":\"Fixed\"}]}");
            testing.VerifyExpression(one.AsOf == "2026-11-20" && one.Tickets.Single().Opened == "2026-10-03" && one.Tickets.Single().Resolved == "2026-10-09",
                "Shown dates should read back as ISO dates");

            var chrome = new[]
            {
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
            }.FirstOrDefault(File.Exists);
            if (chrome == null) { Log("No Chrome or Edge on this machine; screen part skipped.", LogLevel.Warn); return; }

            // WHEN the robot's scripts read every queued account on the real pages
            using var q = JsonDocument.Parse(File.ReadAllText(PipelineSteps.Resolve(Queue)));
            var accounts = q.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("account").GetString()).ToList();
            var pages = MockSystems.Write(DemoBriefs.SystemsData, "output/_test/screens");
            var harness = Path.Combine(Path.GetDirectoryName(pages.Crm), "harness.html");
            File.WriteAllText(harness, Harness
                .Replace("/*CRM*/", new Uri(pages.Crm).AbsoluteUri).Replace("/*SD*/", new Uri(pages.ServiceDesk).AbsoluteUri)
                .Replace("/*ACCOUNTS*/", JsonSerializer.Serialize(accounts))
                .Replace("/*CRMJS*/", JsonSerializer.Serialize(SystemsScreens.CrmJs))
                .Replace("/*TICKETSJS*/", JsonSerializer.Serialize(SystemsScreens.TicketsJs)));
            var r = RunHarness(chrome, harness);
            testing.VerifyExpression(r.HasValue, "The harness should report a result");
            if (!r.HasValue) return;
            var root = r.Value;
            testing.VerifyExpression(!root.TryGetProperty("error", out var err), "The harness should run without a script error: " + (root.TryGetProperty("error", out err) ? err.GetString() : ""));

            var reading = new SystemsReading { ReadAt = "test", Method = "one read per section" };
            foreach (var id in accounts)
            {
                var c = SystemsScreens.ParseCrm(root.GetProperty("crm").GetProperty(id).GetString());
                testing.VerifyExpression(c.Account == id, id + ": the CRM read should be for " + id + ", got " + c.Account);
                reading.AsOf ??= c.AsOf;
                if (c.Record == null) reading.NotInCrm.Add(id); else reading.Crm.Add(c.Record);
                var t = SystemsScreens.ParseTickets(root.GetProperty("tickets").GetProperty(id).GetString());
                testing.VerifyExpression(t.State == "done" && t.Account == id, id + ": the tickets read should be done and for " + id + " (" + t.State + ", " + t.Account + ")");
                reading.Tickets[id] = t.Tickets;
            }
            testing.VerifyExpression(root.GetProperty("retried").EnumerateArray().Any(x => x.GetString() == "ENT-2049"), "ENT-2049's first Arunika Tickets search should answer 503 and be retried");

            // THEN the CRM card and tickets read from the screen equal the systems' own records
            var data = DemoBriefs.SystemsData;
            testing.VerifyExpression(reading.AsOf == MockSystemsData.AsOf(data), "The systems' date should read as " + MockSystemsData.AsOf(data) + ", got " + reading.AsOf);
            foreach (var id in accounts)
            {
                var want = MockSystemsData.Crm(data, id);
                var got = reading.Crm.FirstOrDefault(x => x.AccountId == id);
                if (want == null) { testing.VerifyExpression(got == null && reading.NotInCrm.Contains(id), id + " should read as not in the CRM"); continue; }
                testing.VerifyExpression(got != null && got.Company == want.Company && got.Segment == want.Segment && got.Products == want.Products
                    && got.MonthlyBillingIdr == want.MonthlyBillingIdr && got.ContractStart == want.ContractStart && got.ContractEnd == want.ContractEnd
                    && got.ContractStatus == want.ContractStatus && got.AccountManager == want.AccountManager,
                    id + ": the CRM card read from the screen should equal the CRM record");
                var wantT = MockSystemsData.Tickets(data, id).OrderBy(x => x.Id).Select(T).ToList();
                var gotT = reading.Tickets[id].OrderBy(x => x.Id).Select(T).ToList();
                testing.VerifyExpression(wantT.SequenceEqual(gotT), id + ": the tickets read from the screen should equal Arunika Tickets' (" + gotT.Count + " of " + wantT.Count + ")");
            }

            // AND the review scored on the screen reading equals the review scored on the data file
            var path = "output/_test/systems_read.json";
            reading.Save(path);
            var fromScreens = DemoBriefs.Build(Queue, Responses, systemsPath: path).ToDictionary(i => i.Result.AccountId);
            foreach (var i in DemoBriefs.Build(Queue, Responses))
            {
                var a = i.Result; var b = fromScreens[a.AccountId].Result;
                var same = a.Status == b.Status && a.Tier == b.Tier && a.Points == b.Points
                    && string.Join(",", i.Account.Signals.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + kv.Value))
                       == string.Join(",", fromScreens[a.AccountId].Account.Signals.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + kv.Value));
                testing.VerifyExpression(same, a.AccountId + " scored on the screens should be " + a.Tier + " (" + a.Points + "), got " + b.Tier + " (" + b.Points + ")");
            }

            // AND an account the robot could not read goes to a person, saying why
            reading.Unread["ENT-2045"] = "The robot could not read the account's Arunika tickets (the portal did not answer).";
            reading.Save(path);
            var unread = DemoBriefs.Build(Queue, Responses, systemsPath: path).Single(i => i.Result.AccountId == "ENT-2045").Result;
            testing.VerifyExpression(unread.Status == RiskResult.NeedsHuman && unread.Problems.Any(p => p.Contains("could not read")),
                "ENT-2045 unread should go to a person with the reason; got " + unread.Status + " " + string.Join(" ", unread.Problems));
        }

        static string T(ServiceTicket t) => t.Id + "|" + t.Opened + "|" + t.Category + "|" + t.Subject + "|" + t.Status + "|" + (t.Resolved ?? "") + "|" + (t.Resolution ?? "");

        static JsonElement? RunHarness(string chrome, string harness)
        {
            var profile = Path.Combine(Path.GetTempPath(), "rpc-screens-" + Guid.NewGuid().ToString("N"));
            var psi = new ProcessStartInfo(chrome) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "--headless=new", "--disable-gpu", "--allow-file-access-from-files", "--user-data-dir=" + profile, "--virtual-time-budget=120000", "--dump-dom", new Uri(harness).AbsoluteUri })
                psi.ArgumentList.Add(a);
            string dom;
            using (var p = Process.Start(psi))
            {
                p.ErrorDataReceived += (_, __) => { };
                p.BeginErrorReadLine();
                dom = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(120000)) { try { p.Kill(true); } catch { } }
            }
            try { Directory.Delete(profile, true); } catch { }
            var m = Regex.Match(dom, "<pre id=\"harness-result\">(.*?)</pre>", RegexOptions.Singleline);
            if (!m.Success) return null;
            return JsonDocument.Parse(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value)).RootElement.Clone();
        }

        // Drives the pages in a frame the way the robot does (type the account, search, wait for data-state), then runs
        // the robot's own read script on the section, exactly as UiPath's Inject JS Script calls it: script(element, input).
        const string Harness = """
<!doctype html><html><head><meta charset="utf-8"><title>harness</title></head><body>
<iframe id="f" style="width:1000px;height:900px"></iframe>
<script>
const CRM = "/*CRM*/", SD = "/*SD*/", ACCOUNTS = /*ACCOUNTS*/;
const crmRead = new Function("return " + /*CRMJS*/)(), ticketsRead = new Function("return " + /*TICKETSJS*/)();
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function until(fn, ms) { const t0 = Date.now(); while (Date.now() - t0 < (ms || 8000)) { try { if (fn()) return true; } catch (e) {} await sleep(50); } return false; }
function load(src) { return new Promise(res => { const f = document.getElementById("f"); f.onload = () => res(f.contentWindow); f.src = src; }); }
(async () => {
  const out = { crm: {}, tickets: {}, retried: [] };
  try {
    let d = (await load(CRM)).document;
    for (const id of ACCOUNTS) {
      d.getElementById("result").dataset.state = "stale";
      d.getElementById("account-search").value = id; d.getElementById("search-form").requestSubmit();
      await until(() => ["found", "not-found"].includes(d.getElementById("result").dataset.state));
      out.crm[id] = crmRead(d.getElementById("result"), "");
    }
    d = (await load(SD)).document;
    for (const id of ACCOUNTS) {
      for (let attempt = 1; attempt <= 3; attempt++) {
        d.getElementById("ticket-search").value = id; d.getElementById("search-form").requestSubmit();
        await until(() => ["done", "error"].includes(d.getElementById("ticket-results").dataset.state));
        if (d.getElementById("ticket-results").dataset.state === "done") break;
        out.retried.push(id);
      }
      out.tickets[id] = ticketsRead(d.getElementById("ticket-results"), "");
    }
  } catch (e) { out.error = String(e && e.stack || e); }
  const pre = document.createElement("pre"); pre.id = "harness-result"; pre.textContent = JSON.stringify(out); document.body.appendChild(pre);
})();
</script></body></html>
""";
    }
}
