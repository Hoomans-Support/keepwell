using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using UiPath.UIAutomationNext.API.Contracts;
using UiPath.UIAutomationNext.API.Models;
using UiPath.UIAutomationNext.Enums;

namespace researchcopilot
{
    // The screen part of the annual-report step (15 Nov): for each listed customer in report_signals.xlsx → Sources, the
    // robot opens the company's own investor-relations page in Chrome, finds the annual report for the year among the
    // page's links (one script on the page, like the CRM reads), downloads the PDF, reads the first pages with UiPath's
    // PDF activities and keeps the commercial team's signals as notes. A report already read (same URL) is reused, so a
    // 600-page report is read once, not every quarter. Nothing here scores an account.
    public static class AnnualReportFetch
    {
        public class Source
        {
            public string Account { get; set; }
            public string Ticker { get; set; }
            public string Page { get; set; }
            public string Year { get; set; }
        }

        public static List<Source> LoadSources(string path = AnnualReports.SignalsPath)
        {
            var tables = Xlsx.ReadTables(PipelineSteps.Resolve(path));
            if (!tables.TryGetValue("Sources", out var rows)) return new List<Source>();
            string G(Dictionary<string, string> r, string k) => r.TryGetValue(k, out var v) ? (v ?? "").Trim() : "";
            return rows.Where(r => G(r, "Account") != "" && G(r, "Investor relations page").StartsWith("http", StringComparison.OrdinalIgnoreCase))
                .Select(r => new Source { Account = G(r, "Account"), Ticker = G(r, "Ticker"), Page = G(r, "Investor relations page"), Year = G(r, "Report year") })
                .ToList();
        }

        // Scores every link on the page: the words "annual report" (or "laporan tahunan"), the year right next to them,
        // a PDF or download link; sustainability, quarterly and presentation documents are pushed down. Returns the best
        // link only if it is clearly the year's annual report.
        public const string FindScript = @"function (e, year) {
  var d = e.ownerDocument, best = null, bs = -99;
  var near = new RegExp('report[^a-z0-9]{0,3}' + year + '|' + year + '[^0-9]{0,40}annual[\\s_-]*report|tahunan[^0-9]{0,6}' + year);
  [].slice.call(d.querySelectorAll('a[href]')).forEach(function (a) {
    var h = a.getAttribute('href') || ''; try { h = decodeURIComponent(h); } catch (x) {}
    var t = ((a.textContent || '') + ' ' + h + ' ' + (a.title || '') + ' ' + (a.getAttribute('aria-label') || '')).toLowerCase().replace(/\s+/g, ' ');
    var s = 0;
    if (/annual[\s_-]*report|laporan[\s_-]*tahunan/.test(t)) s += 2;
    if (near.test(t)) s += 4;
    if (/\.pdf|api\/file|download/.test(t)) s += 1;
    if (/sustainab|keberlanjutan|quarter|interim|triwulan|public expose|presentation/.test(t)) s -= 5;
    if (s > bs) { bs = s; best = a; }
  });
  return JSON.stringify({ href: best && bs >= 6 ? best.href : '', score: bs, text: best ? (best.textContent || '').replace(/\s+/g, ' ').trim().slice(0, 90) : '', title: d.title });
}";

        static readonly HttpClient Http = MakeHttp();
        static HttpClient MakeHttp()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140 Safari/537.36");
            return c;
        }

        public static string Run(IUiAutomationAppService ui, Action<string> log, bool fresh = false, int maxPages = 60)
        {
            var sources = LoadSources();
            if (sources.Count == 0) return "Annual reports: no listed customers in report_signals.xlsx → Sources.";
            var signals = AnnualReports.LoadSignals();
            var previous = AnnualReports.LoadNotes();
            var systems = File.Exists(PipelineSteps.Resolve(SystemsReading.Path)) ? SystemsReading.Path : DemoBriefs.SystemsData;
            var all = new List<AnnualReports.AccountNotes>();
            Directory.CreateDirectory(PipelineSteps.Resolve(AnnualReports.DownloadDir));

            foreach (var s in sources)
            {
                var company = MockSystemsData.Crm(systems, s.Account)?.Company ?? s.Account;
                var notes = new AnnualReports.AccountNotes { AccountId = s.Account, Company = company, Listed = AnnualReports.IsListed(company) };
                var clock = Stopwatch.StartNew();
                var file = PipelineSteps.Resolve(Path.Combine(AnnualReports.DownloadDir, s.Ticker + "_annual_report_" + s.Year + ".pdf"));
                if (!fresh && previous.TryGetValue(s.Account, out var cached) && cached.Status == "read" && File.Exists(file))
                {
                    cached.Company = company;
                    all.Add(cached);
                    log(s.Account + ": reusing the saved report and its " + cached.Findings.Count + " note(s), without visiting the investor-relations page.");
                    continue;
                }
                try
                {
                    var href = FindLink(ui, s, log, out var linkText);
                    if (href == "") { notes.Status = "not found: no " + s.Year + " annual report link on " + s.Page; log(s.Account + ": " + notes.Status); all.Add(notes); continue; }
                    notes.Report = href;
                    log(s.Account + " (" + s.Ticker + "): found '" + linkText + "' on the investor-relations page.");
                    var bytes = Http.GetByteArrayAsync(href).GetAwaiter().GetResult();
                    if (bytes.Length < 5 || bytes[0] != '%' || bytes[1] != 'P') throw new InvalidDataException("the link did not return a PDF");
                    File.WriteAllBytes(file, bytes);
                    var pages = PdfText.Pages(file, maxPages);
                    notes.Pages = pages.Count;
                    notes.Findings = AnnualReports.Scan(pages, notes.Listed ? signals.Where(signal => signal.Kind == "Opportunity").ToList() : signals);
                    notes.Status = "read";
                    log(s.Account + ": " + (bytes.Length / 1048576.0).ToString("0.0") + " MB downloaded, " + pages.Count + " page(s) read in " +
                        clock.Elapsed.TotalSeconds.ToString("0") + " s, " + notes.Findings.Count + " note(s).");
                }
                catch (Exception ex)
                {
                    if (previous.TryGetValue(s.Account, out var old) && old.Status == "read" && File.Exists(file))
                    {
                        old.Company = company; all.Add(old);
                        log(s.Account + ": refresh failed; keeping the saved " + old.Findings.Count + " note(s): " + ex.Message);
                        continue;
                    }
                    notes.Status = "unreadable: " + ex.Message; log(s.Account + ": " + notes.Status);
                }
                all.Add(notes);
            }
            PipelineSteps.Write(AnnualReports.NotesPath, all);
            return "Annual reports: " + all.Count(n => n.Status == "read") + " of " + all.Count + " read, " + all.Sum(n => n.Findings.Count) + " note(s). Saved in " + AnnualReports.NotesPath + ".";
        }

        // Opens the investor-relations page and looks for the link, retrying while a JavaScript-built page renders.
        static string FindLink(IUiAutomationAppService ui, Source s, Action<string> log, out string text)
        {
            text = "";
            var host = new Uri(s.Page).GetLeftPart(UriPartial.Authority);
            using var app = ui.Open(new TargetAppModel { Selector = "<html app='chrome.exe' url='" + host + "/*' />", Url = s.Page, BrowserType = NBrowserType.Chrome }, ScreenRobot.Browser());
            app.GoToUrl(s.Page);
            var until = DateTime.Now.AddSeconds(25);
            while (true)
            {
                try
                {
                    var json = app.InjectJsScript(Target.FromSelector("<webctrl tag='BODY' />"),
                        new InjectJsScriptOptions { ScriptCodePath = FindScript, InputParameter = s.Year, Timeout = 10, DelayBefore = 0, DelayAfter = 0 }) ?? "";
                    using var doc = JsonDocument.Parse(json);
                    var href = doc.RootElement.GetProperty("href").GetString() ?? "";
                    text = doc.RootElement.GetProperty("text").GetString() ?? "";
                    if (href != "") return href;
                }
                catch (Exception ex) when (DateTime.Now < until) { log(s.Account + ": page not ready (" + ex.Message + "), retrying."); }
                if (DateTime.Now >= until) return "";
                Thread.Sleep(2500);
            }
        }
    }
}
