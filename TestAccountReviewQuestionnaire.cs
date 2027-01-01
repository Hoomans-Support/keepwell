using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The real account manager questionnaire: reads cleanly, routes as hand-worked, and asks for exactly what the playbook scores.
    public class TestAccountReviewQuestionnaire : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var expectedPath = PipelineSteps.Resolve("samples/account_risk/account_review_expected.json");

            // GIVEN the account manager questionnaire in Word
            var spec = QreParser.Parse(PipelineSteps.Resolve("samples/account_risk/account_review_qre.docx"));

            // THEN it reads with no flags
            foreach (var f in spec.Flags) Log("Flag " + f.Question + " " + f.Kind + ": " + f.Text);
            testing.VerifyExpression(spec.Flags.Count == 0, "account_review_qre.docx should have no flags, got " + spec.Flags.Count);

            // WHEN the hand-worked route and validation cases run
            var results = SurveyTester.RunAll(spec, expectedPath);
            foreach (var r in results.Where(r => !r.Passed))
                Log("FAILED " + r.Id + " " + r.Name + ": expected " + r.Expected + ", got " + r.Actual);

            // THEN every case passes
            testing.VerifyExpression(results.Count == 23 && results.All(r => r.Passed),
                results.Count(r => r.Passed) + " of " + results.Count + " cases passed (expected 23 of 23)");

            // AND every signal a playbook rule tests (except the optional client survey) has exactly one question:
            // system signals filled by the robot, account manager signals answered by the account manager,
            // and a choice question's options line up with the signal's allowed values. Information-only signals
            // (used in the advice text, tested by no rule) come from the robot's reading of the screens instead.
            var book = AccountRisk.LoadPlaybook(PipelineSteps.Resolve("samples/account_risk/playbook.xlsx"));
            var problems = new List<string>();
            var tested = book.Rules.Select(r => r.Signal).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var s in book.Signals.Where(s => tested.Contains(s.Name) && !s.Source.Equals("Client survey", StringComparison.OrdinalIgnoreCase)))
            {
                var qs = spec.Questions.Where(q => q.Signal == s.Name.ToLowerInvariant()).ToList();
                if (qs.Count != 1) { problems.Add(s.Name + ": " + qs.Count + " questions"); continue; }
                var q = qs[0];
                var fromPerson = s.Source.Equals("Account manager", StringComparison.OrdinalIgnoreCase);
                if (fromPerson && (q.RobotFills != null || q.Team != "ACCOUNT MANAGER"))
                    problems.Add(s.Name + ": " + q.Id + " should be answered by the account manager");
                if (!fromPerson && q.RobotFills == null)
                    problems.Add(s.Name + ": " + q.Id + " should be filled by the robot from " + s.Source);
                if (s.Type == "choice" && (q.Type != "SINGLE" || q.Options.Count != s.Allowed.Count))
                    problems.Add(s.Name + ": " + q.Id + " has " + q.Options.Count + " options for " + s.Allowed.Count + " allowed values");
                if (s.Type == "number" && q.Type != "NUMERIC")
                    problems.Add(s.Name + ": " + q.Id + " should be numeric");
                Log(s.Name + " <- " + q.Id + (q.RobotFills != null ? " (robot: " + q.RobotFills + ")" : " (" + q.Team + ")"));
            }
            testing.VerifyExpression(problems.Count == 0, "Questionnaire and playbook disagree: " + string.Join("; ", problems));

            // AND the questions for required signals are on every completed path, so no account is scored on a skipped
            // answer. Optional ones (the complaint rating) may be routed past, e.g. when there were no complaints.
            var required = book.Signals.Where(s => s.Required).Select(s => s.Name.ToLowerInvariant()).ToHashSet();
            var scored = spec.Questions.Where(q => q.Signal != null && q.RobotFills == null && required.Contains(q.Signal)).Select(q => q.Id).ToList();
            using var doc = JsonDocument.Parse(File.ReadAllText(expectedPath));
            foreach (var c in doc.RootElement.GetProperty("routeCases").EnumerateArray())
            {
                var answers = c.GetProperty("answers").EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
                var run = SurveyEngine.Run(spec, answers);
                if (run.Outcome == "COMPLETE")
                    foreach (var id in scored.Where(id => !run.Path.Contains(id)))
                        problems.Add(c.GetProperty("id").GetString() + " skips scored question " + id);
            }
            testing.VerifyExpression(problems.Count == 0, "Scored questions skipped: " + string.Join("; ", problems));
        }
    }
}
