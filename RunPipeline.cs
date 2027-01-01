using System;
using System.Collections.Generic;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    public class RunPipeline : CodedWorkflow
    {
        [Workflow]
        public string Execute(
            string qrePath = "samples/sample_qre.docx",
            string expectedPath = "samples/expected_behaviour.json",
            string approvalPath = "samples/approval.json",
            string outputDir = "output",
            string fieldworkPlanPath = "")
        {
            // Entry-point defaults are not applied when the workflow is started from the CLI or Orchestrator.
            qrePath = string.IsNullOrEmpty(qrePath) ? "samples/sample_qre.docx" : qrePath;
            expectedPath = string.IsNullOrEmpty(expectedPath) ? "samples/expected_behaviour.json" : expectedPath;
            approvalPath = string.IsNullOrEmpty(approvalPath) ? "samples/approval.json" : approvalPath;
            outputDir = string.IsNullOrEmpty(outputDir) ? "output" : outputDir;

            var events = new List<StageEvent>();
            var expected = PipelineSteps.Resolve(expectedPath);

            // 1. Parse the QRE into the neutral spec.
            var spec = QreParser.Parse(PipelineSteps.Resolve(qrePath));
            Log("Parsed " + spec.Questions.Count + " questions, " + spec.Flags.Count + " need researcher review");
            foreach (var f in spec.Flags) Log(f.Question + " " + f.Kind + ": " + f.Text, LogLevel.Warn);
            events.Add(PipelineSteps.Event("Parse QRE", "Done", spec.Questions.Count + " questions, " + spec.Flags.Count + " flags"));
            PipelineSteps.Write(outputDir + "/spec_draft.json", spec);

            // 2. Review gate: stops here until the researcher has approved and resolved every flag.
            var gate = PipelineSteps.ApplyApproval(spec, approvalPath);
            if (!gate.Passed)
            {
                events.Add(PipelineSteps.Event("Review gate", "Blocked", string.Join("; ", gate.Blockers)));
                var blockedReport = new { status = "BLOCKED_AT_REVIEW", flags = spec.Flags, questions = spec.Questions, events, blockers = gate.Blockers };
                PipelineSteps.Write(outputDir + "/report.json", blockedReport);
                PipelineSteps.WriteDashboard(outputDir + "/dashboard.html", blockedReport);
                Log("Review gate blocked: " + string.Join("; ", gate.Blockers), LogLevel.Warn);
                return "BLOCKED_AT_REVIEW";
            }
            events.Add(PipelineSteps.Event("Review gate", "Approved", "All flags resolved by the researcher"));
            PipelineSteps.Write(outputDir + "/spec_approved.json", spec);

            // 3. Deterministic tests on the approved spec.
            var clean = SurveyTester.RunAll(spec, expected);
            events.Add(PipelineSteps.Event("Test approved spec", clean.All(r => r.Passed) ? "Passed" : "Failed",
                clean.Count(r => r.Passed) + " of " + clean.Count + " cases passed"));

            // 4. Seeded defect: the same tests must catch a known routing error.
            var broken = SurveyTester.ApplySeededDefect(spec, expected);
            var defectRun = SurveyTester.RunAll(broken, expected);
            var detected = SurveyTester.DefectDetected(defectRun, expected);
            events.Add(PipelineSteps.Event("Seeded defect", detected ? "Detected" : "Missed",
                string.Join(", ", defectRun.Where(r => !r.Passed).Select(r => r.Id)) + " failed"));

            // 5. Fix (restore the approved routing) and rerun.
            var rerun = SurveyTester.RunAll(spec, expected);
            events.Add(PipelineSteps.Event("Rerun after fix", rerun.All(r => r.Passed) ? "Passed" : "Failed",
                rerun.Count(r => r.Passed) + " of " + rerun.Count + " cases passed"));

            var allGood = clean.All(r => r.Passed) && detected && rerun.All(r => r.Passed);

            // 6. Generate the respondent survey, only from a spec that has passed its tests.
            if (allGood)
            {
                PipelineSteps.WriteSurvey(outputDir + "/survey.html", spec);
                events.Add(PipelineSteps.Event("Generate survey", "Done", spec.Questions.Count(q => !q.Excluded) + " questions written to survey.html"));
            }

            // 6b. Fieldwork plan (optional): the plan must fit this survey before launch can be approved.
            var planIssues = new List<string>();
            if (!string.IsNullOrEmpty(fieldworkPlanPath))
            {
                var plan = Fieldwork.LoadPlan(fieldworkPlanPath);
                planIssues = Fieldwork.ValidatePlan(plan, spec);
                events.Add(PipelineSteps.Event("Fieldwork plan", planIssues.Count == 0 ? "Accepted" : "Rejected",
                    planIssues.Count == 0
                        ? "Target " + plan.TargetN + ", margin of error about plus or minus " + Fieldwork.MarginOfError(plan.TargetN).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " points, report opens at " + plan.GatePercent + "%"
                        : string.Join("; ", planIssues)));
            }

            // 7. Launch gate: ready only after the researcher authorises launch. Nothing is launched here.
            var approval = PipelineSteps.LoadApproval(approvalPath);
            var status = !allGood ? "TESTS_FAILED"
                : planIssues.Count > 0 ? "PLAN_INVALID"
                : approval != null && approval.LaunchApproved ? "LAUNCH_APPROVED" : "AWAITING_LAUNCH_APPROVAL";
            events.Add(PipelineSteps.Event("Launch gate", status, allGood ? "Tests satisfied; waiting on researcher" : "Not eligible for launch"));

            // The UI robot runs separately; keep its last result on the dashboard so a pipeline rerun does not hide it.
            var ui = PipelineSteps.LoadUiResults(outputDir);
            if (ui != null) events.Add(PipelineSteps.UiEvent(ui));

            var report = new
            {
                status,
                spec = new { spec.Title, spec.Source, questions = spec.Questions.Count },
                flags = spec.Flags,
                questions = spec.Questions,
                approvedSpecTests = clean,
                seededDefectRun = defectRun,
                seededDefectDetected = detected,
                rerunAfterFix = rerun,
                uiTests = ui,
                events
            };
            PipelineSteps.Write(outputDir + "/report.json", report);
            PipelineSteps.WriteDashboard(outputDir + "/dashboard.html", report);
            Log("Pipeline status: " + status);
            return status;
        }
    }
}
