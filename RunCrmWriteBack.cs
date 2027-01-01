using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;
using UiPath.UIAutomationNext.API.Models;
using UiPath.UIAutomationNext.Enums;

namespace researchcopilot
{
    // Build item 7, run on a desktop: the robot opens Arunika Accounts, finds each reviewed account, types the review outcome
    // into its "Account review" panel, saves it, and reads back what the CRM saved. Accounts not in the CRM are skipped
    // (a person deals with them). Writes output/account_risk/crm_writeback.json with what it typed and read back.
    public class RunCrmWriteBack : CodedWorkflow
    {
        const string Window = "<html app='chrome.exe' title='Arunika Accounts (demo)' />";

        [Workflow]
        public string Execute(
            string queuePath = "samples/account_risk/review_queue_demo.json",
            string responsesDir = "samples/account_risk/responses",
            string onlyAccount = "",
            string outputDir = "output/account_risk",
            string systemsPath = "")
        {
            queuePath = string.IsNullOrEmpty(queuePath) ? "samples/account_risk/review_queue_demo.json" : queuePath;
            responsesDir = string.IsNullOrEmpty(responsesDir) ? "samples/account_risk/responses" : responsesDir;
            outputDir = string.IsNullOrEmpty(outputDir) ? "output/account_risk" : outputDir;
            onlyAccount = onlyAccount ?? "";
            // The values the review was scored on: what the robot last read from the screens (item 6), else the data file.
            if (string.IsNullOrEmpty(systemsPath))
                systemsPath = System.IO.File.Exists(PipelineSteps.Resolve(SystemsReading.Path)) ? SystemsReading.Path : DemoBriefs.SystemsData;
            Log("Scored on " + systemsPath + ".");

            var quarter = JsonDocument.Parse(System.IO.File.ReadAllText(PipelineSteps.Resolve(queuePath))).RootElement.GetProperty("quarter").GetString();
            var entries = DemoBriefs.Build(queuePath, responsesDir, systemsPath: systemsPath).Select(i => CrmWriteBack.Entry(i, quarter))
                .Where(e => onlyAccount == "" || e.AccountId.Equals(onlyAccount, StringComparison.OrdinalIgnoreCase)).ToList();
            var pages = MockSystems.Write(DemoBriefs.SystemsData, outputDir + "/systems");
            var url = new Uri(pages.Crm).AbsoluteUri;

            using var app = uiAutomation.Open(new TargetAppModel { Selector = Window, Url = url, BrowserType = NBrowserType.Chrome }, ScreenRobot.Browser());
            app.GoToUrl(url);

            var results = new List<object>();
            var ok = 0;
            var started = System.Diagnostics.Stopwatch.StartNew();
            ScreenRobot.TakeTimings();
            foreach (var e in entries)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                if (!e.InCrm) { Log(e.AccountId + ": not in Arunika Accounts, skipped (a person deals with it).", LogLevel.Warn); results.Add(new { e.AccountId, skipped = "not in Arunika Accounts" }); continue; }
                string problem = null, readStatus = "", readQuarter = "", readCallBy = "";
                try
                {
                    ScreenRobot.TypeInto(app, "account-search", "INPUT", e.AccountId);
                    ScreenRobot.ClickOn(app, "search-btn", "BUTTON");
                    var found = ScreenRobot.WaitFor(app, "result", "SECTION", "data-state", new[] { "found", "not-found" }, settleMs: 750);
                    if (found != "found") throw new InvalidOperationException("the CRM showed '" + found + "' for " + e.AccountId);

                    // The panel shows the saved review read-only; "Edit review" opens the form (it never closes it).
                    ScreenRobot.ClickOn(app, "rv-edit", "BUTTON");
                    ScreenRobot.TypeInto(app, "rv-quarter", "INPUT", e.Quarter);
                    ScreenRobot.ClickOn(app, e.RadioId, "INPUT");
                    ScreenRobot.TypeInto(app, "rv-next-step", "TEXTAREA", e.NextStep);
                    if (e.CallBy != "") ScreenRobot.TypeInto(app, "rv-call-by", "INPUT", e.CallBy);
                    ScreenRobot.TypeInto(app, "rv-brief", "INPUT", e.Brief);
                    ScreenRobot.ClickOn(app, "rv-save", "BUTTON");

                    var saved = ScreenRobot.WaitFor(app, "rv-result", "P", "data-state", new[] { "saved", "error" }, settleMs: 550);
                    if (saved != "saved") throw new InvalidOperationException("the CRM did not save (" + saved + "): " + ScreenRobot.Text(app, "rv-result", "P"));

                    // Read back what the CRM now holds, not what the robot meant to type.
                    (readQuarter, readStatus, readCallBy) = ReadBack(app);
                    if (readStatus != e.Status || readQuarter != e.Quarter || readCallBy != e.CallBy)
                        problem = "read back " + readQuarter + " / " + readStatus + " / '" + readCallBy + "', expected " + e.Quarter + " / " + e.Status + " / '" + e.CallBy + "'";
                }
                catch (Exception ex) { problem = ex.Message; }

                if (problem == null) ok++;
                var seconds = Math.Round(clock.Elapsed.TotalSeconds, 1);
                var steps = ScreenRobot.Summary(ScreenRobot.TakeTimings());
                Log(e.AccountId + ": " + (problem == null ? e.Status + " written and read back" + (e.CallBy != "" ? ", call by " + e.CallBy : "") : "FAILED, " + problem) + " (" + seconds + " s)", problem == null ? LogLevel.Info : LogLevel.Warn);
                results.Add(new { e.AccountId, e.Quarter, e.Status, e.CallBy, e.Brief, e.NextStep, readQuarter, readStatus, readCallBy, ok = problem == null, problem, seconds, steps });
            }

            PipelineSteps.Write(outputDir + "/crm_writeback.json", results);
            var inCrm = entries.Count(e => e.InCrm);
            return ok + " of " + inCrm + " accounts written to Arunika Accounts and read back" + (entries.Count > inCrm ? "; " + (entries.Count - inCrm) + " not in the CRM, skipped" : "")
                + " in " + Math.Round(started.Elapsed.TotalSeconds) + " s (" + (inCrm == 0 ? 0 : Math.Round(started.Elapsed.TotalSeconds / inCrm, 1)) + " s an account; steps in crm_writeback.json).";
        }

        // What the CRM's "Last review" line now holds, in one screen read (three attribute reads if scripts are refused).
        const string ReadBackJs = "function (e, input) { return JSON.stringify({ quarter: e.getAttribute('data-quarter') || '', status: e.getAttribute('data-status') || '', callBy: e.getAttribute('data-call-by') || '' }); }";

        static (string Quarter, string Status, string CallBy) ReadBack(UiTargetApp app)
        {
            try
            {
                var r = JsonDocument.Parse(ScreenRobot.Js(app, "rv-last", "P", ReadBackJs)).RootElement;
                return (r.GetProperty("quarter").GetString(), r.GetProperty("status").GetString(), r.GetProperty("callBy").GetString());
            }
            catch (Exception)
            {
                return (ScreenRobot.Attr(app, "rv-last", "P", "data-quarter"), ScreenRobot.Attr(app, "rv-last", "P", "data-status"), ScreenRobot.Attr(app, "rv-last", "P", "data-call-by"));
            }
        }
    }
}
