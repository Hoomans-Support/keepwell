using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using UiPath.UIAutomationNext.API.Models;
using UiPath.UIAutomationNext.Enums;

namespace researchcopilot
{
    // Shared screen steps for the robots that work on Arunika's mock Accounts and Tickets pages. Same input method as the
    // survey robot (DebuggerApi), which is what works with this machine's Chrome. Targets are the pages' stable ids
    // (listed at the top of MockSystemsTemplate.cs).
    //
    // Speed (14 Nov): UiPath's default 0.2 s before and 0.3 s after every step is switched off, because the robots
    // never rely on it: after every action they wait for the page's own data-state. Each step's time is recorded
    // (Timings) so a run reports where its time went.
    public static class ScreenRobot
    {
        public static string Id(string id, string tag) => "<webctrl id='" + id + "' tag='" + tag + "' />";

        // Input is Simulate (15 Nov): measured as an Orchestrator job, a DebuggerApi click took 5.2 s every time (and a
        // DebuggerApi type 5.5 s, because it clicks into the field first), against 0.08 s and 0.19 s with Simulate.
        // From the CLI both were fast. Simulate also works with Chrome out of focus. (DiagScreenSpeed.cs measures it.)
        public static ClickOptions Click() => new ClickOptions
        {
            ClickType = NClickType.Single, MouseButton = NMouseButton.Left, InteractionMode = NChildInteractionMode.Simulate, Timeout = 10,
            DelayBefore = 0, DelayAfter = 0
        };

        public static TypeIntoOptions Type(string text) => new TypeIntoOptions
        {
            Text = text, EmptyFieldMode = NEmptyFieldMode.SingleLine, ClickBeforeMode = NClickMode.Single,
            InteractionMode = NChildInteractionMode.Simulate, Timeout = 10, DelayBefore = 0, DelayAfter = 0, DelayBetweenKeys = 0
        };

        public static TargetAppOptions Browser() => new TargetAppOptions
        {
            OpenMode = NAppOpenMode.IfNotOpen, CloseMode = NAppCloseMode.Never, InteractionMode = NInteractionMode.DebuggerApi, Timeout = 120
        };

        static GetAttributeOptions AttrOptions(string attribute, double timeout) => new GetAttributeOptions { Attribute = attribute, Timeout = timeout, DelayBefore = 0, DelayAfter = 0 };

        public static void TypeInto(UiTargetApp app, string id, string tag, string text) =>
            Timed("type " + id, () => { app.TypeInto(Target.FromSelector(Id(id, tag)), Type(text)); return 0; });

        public static void ClickOn(UiTargetApp app, string id, string tag) =>
            Timed("click " + id, () => { app.Click(Target.FromSelector(Id(id, tag)), Click()); return 0; });

        // Reads an attribute until it takes one of the wanted values (the pages set data-state when they are done).
        // settleMs: how long the page takes to answer (its simulated system delay), so the first look usually succeeds
        // instead of spending a whole screen read on "loading". Returns the last value read, so the caller can say
        // what the page showed instead.
        public static string WaitFor(UiTargetApp app, string id, string tag, string attribute, string[] wanted, int seconds = 15, int settleMs = 0)
        {
            return Timed("wait " + id, () =>
            {
                if (settleMs > 0) Thread.Sleep(settleMs);
                var until = DateTime.Now.AddSeconds(seconds);
                string value = null;
                while (DateTime.Now < until)
                {
                    try { value = app.GetAttribute(Target.FromSelector(Id(id, tag)), AttrOptions(attribute, 5)); } catch (Exception) { value = null; }
                    if (value != null && wanted.Contains(value)) return value;
                    Thread.Sleep(200);
                }
                // One read blocked by the page redrawing can use up the whole wait; look once more before giving up.
                try { value = app.GetAttribute(Target.FromSelector(Id(id, tag)), AttrOptions(attribute, 5)); } catch (Exception) { }
                return value;
            });
        }

        public static string Attr(UiTargetApp app, string id, string tag, string attribute) =>
            Timed("attr " + id, () => { try { return app.GetAttribute(Target.FromSelector(Id(id, tag)), AttrOptions(attribute, 5)) ?? ""; } catch (Exception) { return ""; } });

        public static string Text(UiTargetApp app, string id, string tag) =>
            Timed("text " + id, () =>
            {
                try { return (app.GetText(Target.FromSelector(Id(id, tag)), new GetTextOptions { Timeout = 5, DelayBefore = 0, DelayAfter = 0 }) ?? "").Trim(); }
                catch (Exception) { return ""; }
            });

        // Runs a script on the element (a "function (e, input) { ... return string; }") and returns what it returns:
        // one screen read for a whole section instead of one per cell. Throws if the browser refuses, so callers can
        // fall back to reading cell by cell.
        public static string Js(UiTargetApp app, string id, string tag, string script, string input = "") =>
            Timed("read " + id, () => app.InjectJsScript(Target.FromSelector(Id(id, tag)),
                new InjectJsScriptOptions { ScriptCodePath = script, InputParameter = input ?? "", Timeout = 10, DelayBefore = 0, DelayAfter = 0 }) ?? "");

        // ---------- Where the time goes ----------

        static readonly List<(string Step, double Ms)> steps = new List<(string, double)>();

        static T Timed<T>(string step, Func<T> run)
        {
            var sw = Stopwatch.StartNew();
            try { return run(); }
            finally { lock (steps) steps.Add((step, sw.Elapsed.TotalMilliseconds)); }
        }

        // The steps since the last call, in order, and forgets them.
        public static List<(string Step, double Ms)> TakeTimings()
        {
            lock (steps) { var copy = steps.ToList(); steps.Clear(); return copy; }
        }

        // "type rv-next-step 1.2 s, click rv-save 0.4 s, ..." for a log line or a report.
        public static object Summary(List<(string Step, double Ms)> timings) => timings
            .GroupBy(t => t.Step)
            .Select(g => new { step = g.Key, times = g.Count(), seconds = Math.Round(g.Sum(t => t.Ms) / 1000, 2) })
            .ToList();
    }
}
