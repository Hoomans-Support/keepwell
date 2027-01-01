using System.Collections.Generic;
using System.IO;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // After launch: counts the saved responses against the fieldwork plan. Below the gate it says "not yet";
    // at or above it, it writes the markdown record, and once the researcher has picked the numbers, the one-page PDF.
    public class RunFieldworkReport : CodedWorkflow
    {
        const int MaxPicks = 5;

        [Workflow]
        public string Execute(
            string approvedSpecPath = "output/spec_approved.json",
            string planPath = "samples/csat_full/fieldwork_plan.json",
            string responsesDir = "output/fieldwork/responses",
            string selectionPath = "samples/csat_full/selected_stats.json",
            string outputDir = "output/fieldwork")
        {
            approvedSpecPath = string.IsNullOrEmpty(approvedSpecPath) ? "output/spec_approved.json" : approvedSpecPath;
            planPath = string.IsNullOrEmpty(planPath) ? "samples/csat_full/fieldwork_plan.json" : planPath;
            responsesDir = string.IsNullOrEmpty(responsesDir) ? "output/fieldwork/responses" : responsesDir;
            selectionPath = string.IsNullOrEmpty(selectionPath) ? "samples/csat_full/selected_stats.json" : selectionPath;
            outputDir = string.IsNullOrEmpty(outputDir) ? "output/fieldwork" : outputDir;

            var spec = Fieldwork.LoadSpec(approvedSpecPath);
            var plan = Fieldwork.LoadPlan(planPath);

            var issues = Fieldwork.ValidatePlan(plan, spec);
            if (issues.Count > 0)
            {
                Log("Fieldwork plan rejected: " + string.Join("; ", issues), LogLevel.Warn);
                return "PLAN_INVALID: " + string.Join("; ", issues);
            }

            var responses = Fieldwork.LoadResponses(responsesDir);
            var status = Fieldwork.Compute(plan, responses);
            PipelineSteps.Write(outputDir + "/fieldwork_status.json", status);

            if (!status.GateOpen)
            {
                var notYet = "NOT_YET: " + status.Completes + " of " + status.TargetN + " completes (" + status.PercentOfTarget + "% of target); the report opens at "
                             + status.GatePercent + "% (" + status.CompletesNeeded + " completes)";
                Log(notYet);
                return notYet;
            }

            var menu = Fieldwork.Menu(plan, status, responses);
            Fieldwork.WriteMarkdown(outputDir + "/fieldwork_readout.md", spec, plan, status, menu, responses);
            Fieldwork.WriteMenu(outputDir + "/stat_menu.md", menu, MaxPicks);

            var selection = Fieldwork.LoadSelection(selectionPath);
            var picked = selection == null ? new List<MenuItem>() : selection.Stats.Select(id => menu.FirstOrDefault(m => m.Id == id)).ToList();
            if (selection == null || selection.Stats.Count == 0 || picked.Any(p => p == null) || picked.Count > MaxPicks)
            {
                var needs = "NEEDS_STAT_SELECTION: the readout is written; the researcher picks up to " + MaxPicks + " numbers from stat_menu.md before the PDF is made";
                Log(needs);
                return needs;
            }

            var html = Fieldwork.OnePageHtml(plan, status, picked, selection.ChosenBy);
            var htmlPath = outputDir + "/fieldwork_onepage.html";
            File.WriteAllText(PipelineSteps.Resolve(htmlPath), html);
            var pdfOk = Fieldwork.TryPrintPdf(htmlPath, outputDir + "/fieldwork_onepage.pdf");
            var done = pdfOk
                ? "REPORT_READY: " + status.Completes + " completes (" + status.PercentOfTarget + "% of target), readout and one-page PDF written"
                : "REPORT_READY_NO_PDF: readout and HTML written, Chrome could not print the PDF";
            Log(done);
            return done;
        }
    }
}
