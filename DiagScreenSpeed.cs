using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UiPath.CodedWorkflows;
using UiPath.UIAutomationNext.API.Models;
using UiPath.UIAutomationNext.Enums;

namespace researchcopilot
{
    // Diagnostic (15 Nov): times one Arunika Accounts search (type, click, wait, read) with each input method, so a run from
    // the CLI and a run as an Orchestrator job can be compared step by step. Writes output/account_risk/diag_speed_<where>.json.
    public class DiagScreenSpeed : CodedWorkflow
    {
        const string CrmWindow = "<html app='chrome.exe' title='Arunika Accounts (demo)' />";

        [Workflow]
        public string Execute(string where = "cli", int rounds = 3)
        {
            ReviewJobs.UseHome(n => system.GetAsset(n, ReviewJobs.Folder));
            if (rounds <= 0) rounds = 3;
            var pages = MockSystems.Write(DemoBriefs.SystemsData, "output/account_risk/systems");
            var url = new Uri(pages.Crm).AbsoluteUri;
            var results = new List<object>();
            var clock = Stopwatch.StartNew();
            using var app = uiAutomation.Open(new TargetAppModel { Selector = CrmWindow, Url = url, BrowserType = NBrowserType.Chrome }, ScreenRobot.Browser());
            var openSeconds = clock.Elapsed.TotalSeconds;
            app.GoToUrl(url);

            foreach (var mode in new[] { NChildInteractionMode.DebuggerApi, NChildInteractionMode.Simulate, NChildInteractionMode.SameAsCard, NChildInteractionMode.HardwareEvents })
            {
                for (var i = 0; i < rounds; i++)
                {
                    var account = new[] { "ENT-2041", "ENT-2045", "ENT-2049" }[i % 3];
                    double T(Action a) { var s = Stopwatch.StartNew(); try { a(); } catch (Exception ex) { Log(mode + ": " + ex.Message, LogLevel.Warn); return -1; } return Math.Round(s.Elapsed.TotalSeconds, 2); }
                    var type = T(() => app.TypeInto(Target.FromSelector(ScreenRobot.Id("account-search", "INPUT")), new TypeIntoOptions
                    {
                        Text = account, EmptyFieldMode = NEmptyFieldMode.SingleLine, ClickBeforeMode = NClickMode.None, InteractionMode = mode,
                        Timeout = 10, DelayBefore = 0, DelayAfter = 0, DelayBetweenKeys = 0
                    }));
                    var click = T(() => app.Click(Target.FromSelector(ScreenRobot.Id("search-btn", "BUTTON")), new ClickOptions
                    {
                        ClickType = NClickType.Single, MouseButton = NMouseButton.Left, InteractionMode = mode, Timeout = 10, DelayBefore = 0, DelayAfter = 0
                    }));
                    string state = null;
                    var wait = T(() => state = ScreenRobot.WaitFor(app, "result", "SECTION", "data-state", new[] { "found", "not-found" }, settleMs: 750));
                    var read = T(() => ScreenRobot.Attr(app, "account-card", "DIV", "data-account"));
                    results.Add(new { mode = mode.ToString(), account, type, click, wait, read, state });
                    Log(mode + " " + account + ": type " + type + " s, click " + click + " s, wait " + wait + " s, read " + read + " s (" + state + ")");
                }
            }
            var summary = string.Join("; ", results.GroupBy(r => (string)r.GetType().GetProperty("mode").GetValue(r)).Select(g =>
                g.Key + " type " + g.Average(r => (double)r.GetType().GetProperty("type").GetValue(r)).ToString("0.00") + " s, click " +
                g.Average(r => (double)r.GetType().GetProperty("click").GetValue(r)).ToString("0.00") + " s"));
            PipelineSteps.Write("output/account_risk/diag_speed_" + where + ".json", new { where, openSeconds = Math.Round(openSeconds, 2), at = DateTime.Now.ToString("s"), summary, results });
            Log(where + ": " + summary);
            return summary;
        }
    }
}
