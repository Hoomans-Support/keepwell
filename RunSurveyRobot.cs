using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;
using UiPath.UIAutomationNext.API.Models;
using UiPath.UIAutomationNext.Enums;

namespace researchcopilot
{
    // Answers the generated survey in a real browser, one route case at a time, and checks that the page
    // ends where the expected behaviour says it should. Questions and options are filled into the selectors
    // at run time, so a changed questionnaire needs no new target capture.
    public class RunSurveyRobot : CodedWorkflow
    {
        // Captured with uia-configure-target on the survey page (Object Repository app "Research Copilot Survey").
        // {0} is the question id, {1} the option number.
        const string WindowSelector = "<html app='chrome.exe' title='*Mobile Data Experience Survey - QRE*' url='file:///D:*' />";
        const string NumberInput = "<webctrl id='in-{0}' tag='INPUT' />";
        const string TextArea = "<webctrl id='in-{0}' tag='TEXTAREA' type='' class='' aaname='' matching:id='fuzzy' fuzzylevel:id='0.0' matching:class='fuzzy' fuzzylevel:class='0.0' matching:aaname='fuzzy' fuzzylevel:aaname='0.0' />";
        const string ChoiceOption = "<webctrl name='{0}' tag='INPUT' value='{1}' />";
        const string NextButton = "<webctrl id='next' tag='BUTTON' />";
        const string Outcome = "<webctrl id='outcome' tag='DIV' />";
        const string CurrentQuestion = "<webctrl parentid='app' tag='SECTION' />";

        [Workflow]
        public string Execute(
            string qrePath = "samples/sample_qre.docx",
            string approvalPath = "samples/approval.json",
            string expectedPath = "samples/expected_behaviour.json",
            string surveyPath = "output/survey.html",
            string outputDir = "output")
        {
            // Entry-point defaults are not applied when the workflow is started from the CLI or Orchestrator.
            qrePath = string.IsNullOrEmpty(qrePath) ? "samples/sample_qre.docx" : qrePath;
            approvalPath = string.IsNullOrEmpty(approvalPath) ? "samples/approval.json" : approvalPath;
            expectedPath = string.IsNullOrEmpty(expectedPath) ? "samples/expected_behaviour.json" : expectedPath;
            surveyPath = string.IsNullOrEmpty(surveyPath) ? "output/survey.html" : surveyPath;
            outputDir = string.IsNullOrEmpty(outputDir) ? "output" : outputDir;

            // Only an approved spec gets a survey.
            SurveySpec spec;
            try { spec = PipelineSteps.ParseApproved(qrePath, approvalPath); }
            catch (InvalidOperationException ex)
            {
                Log(ex.Message, LogLevel.Warn);
                return "BLOCKED_AT_REVIEW";
            }
            PipelineSteps.WriteSurvey(surveyPath, spec);
            var url = new Uri(PipelineSteps.Resolve(surveyPath)).AbsoluteUri;

            var expectedDoc = JsonDocument.Parse(File.ReadAllText(PipelineSteps.Resolve(expectedPath))).RootElement;
            var cases = expectedDoc.GetProperty("routeCases");
            var results = new List<CaseResult>();

            // Reverted the Automatic user-data-folder attempt: it likely isolated away from the one Chrome profile
            // that already had the UiPath extension's "Allow access to file URLs" permission set, trading one
            // failure mode for an equivalent one. Back to the default profile, with a generous open-browser
            // timeout instead, per UiPath's documented MV3 extension issue where the native host can lose the
            // race against page load on a slow/high-load machine (the default internal timeout is 60s).
            using var app = uiAutomation.Open(
                new TargetAppModel { Selector = WindowSelector.Replace("*Mobile Data Experience Survey - QRE*", "*" + spec.Title + "*"), Url = url, BrowserType = NBrowserType.Chrome },
                new TargetAppOptions { OpenMode = NAppOpenMode.IfNotOpen, CloseMode = NAppCloseMode.Never, InteractionMode = NInteractionMode.DebuggerApi, Timeout = 120 });

            foreach (var c in cases.EnumerateArray())
            {
                var id = c.GetProperty("id").GetString();
                var expectedQuestions = c.GetProperty("expectedPath").EnumerateArray().Select(x => x.GetString()).ToList();
                var expectedOutcome = c.GetProperty("expectedOutcome").GetString();
                var expected = expectedOutcome + " " + string.Join(",", expectedQuestions);
                string actual;
                try
                {
                    app.GoToUrl(url);
                    foreach (var qid in expectedQuestions)
                    {
                        AnswerFrom(app, spec.Questions.First(q => q.Id == qid), c.GetProperty("answers"));
                        app.Click(Target.FromSelector(NextButton), ClickOptions());
                    }
                    var outcome = app.GetAttribute(Target.FromSelector(Outcome), "data-outcome");
                    var path = app.GetAttribute(Target.FromSelector(Outcome), "data-path");
                    actual = outcome + " " + path;
                }
                catch (Exception ex)
                {
                    actual = "ERROR: " + ex.Message;
                }

                var passed = actual == expected;
                results.Add(new CaseResult
                {
                    Id = id,
                    Name = c.GetProperty("name").GetString(),
                    Kind = "ui-route",
                    Passed = passed,
                    Expected = expected,
                    Actual = actual
                });
                Log(id + (passed ? " passed" : " FAILED. Expected " + expected + " but the page gave " + actual), passed ? LogLevel.Info : LogLevel.Warn);
            }

            // Validation cases: a bad answer must keep the respondent on the question, a good one must let them move on.
            // A route case that reaches the question supplies the answers needed to get there.
            var routes = cases.EnumerateArray().Select(c => new
            {
                Answers = c.GetProperty("answers"),
                Path = c.GetProperty("expectedPath").EnumerateArray().Select(x => x.GetString()).ToList()
            }).ToList();

            foreach (var v in expectedDoc.GetProperty("validationCases").EnumerateArray())
            {
                var qid = v.GetProperty("question").GetString();
                var expected = v.GetProperty("valid").GetBoolean() ? "ACCEPTED" : "REJECTED";
                var name = qid + (v.TryGetProperty("reason", out var why) ? ": " + why.GetString() : "");
                string actual;
                var note = "";
                try
                {
                    var route = routes.Where(r => r.Path.Contains(qid)).OrderBy(r => r.Path.Count).FirstOrDefault();
                    if (route == null) throw new InvalidOperationException("No route case reaches " + qid);

                    app.GoToUrl(url);
                    foreach (var before in route.Path.TakeWhile(x => x != qid))
                    {
                        AnswerFrom(app, spec.Questions.First(q => q.Id == before), route.Answers);
                        app.Click(Target.FromSelector(NextButton), ClickOptions());
                    }
                    if (ShownQuestion(app) != qid) throw new InvalidOperationException("The page is not showing " + qid);

                    // An out-of-range choice (a 6 on a 5-point scale, a row the grid does not have) cannot be entered
                    // in a browser at all: the page simply has no such control. That is the page rejecting it.
                    var question = spec.Questions.First(q => q.Id == qid);
                    var value = TestValue(v);
                    var missing = ChoiceSelectors(question, value).FirstOrDefault(s =>
                        !app.WaitState(Target.FromSelector(s), new CheckStateOptions { Mode = NCheckStateMode.WaitAppear, Timeout = 3 }));
                    if (missing != null)
                    {
                        actual = "REJECTED";
                        note = " (the page offers no such option: " + missing + ")";
                    }
                    else
                    {
                        Answer(app, question, value);
                        app.Click(Target.FromSelector(NextButton), ClickOptions());
                        actual = ShownQuestion(app) == qid ? "REJECTED" : "ACCEPTED";
                    }
                }
                catch (Exception ex)
                {
                    actual = "ERROR: " + ex.Message;
                }

                var passed = actual == expected;
                results.Add(new CaseResult
                {
                    Id = v.GetProperty("id").GetString(),
                    Name = name,
                    Kind = "ui-validation",
                    Passed = passed,
                    Expected = expected,
                    Actual = actual + note
                });
                Log(v.GetProperty("id").GetString() + (passed ? " passed" + note : " FAILED. Expected " + expected + " but the page gave " + actual), passed ? LogLevel.Info : LogLevel.Warn);
            }

            var summary = (results.All(r => r.Passed) ? "PASSED " : "FAILED ") + results.Count(r => r.Passed) + " of " + results.Count;
            var run = new UiRunResult { RanAt = DateTime.Now.ToString("s"), Summary = summary, Cases = results };
            PipelineSteps.Write(outputDir + "/ui_test_results.json", run);
            PipelineSteps.WriteDashboardWithUi(outputDir, run);
            Log("Survey robot: " + summary);
            return summary;
        }

        void AnswerFrom(UiTargetApp app, SurveyQuestion q, JsonElement answers)
        {
            if (answers.TryGetProperty(q.Id, out var a)) Answer(app, q, a);
        }

        // The value a validation case enters: a long text of the given length, the stated value, or nothing at all.
        static JsonElement TestValue(JsonElement validationCase)
        {
            if (validationCase.TryGetProperty("valueLength", out var length))
                return JsonSerializer.SerializeToElement(new string('x', length.GetInt32()));
            return validationCase.TryGetProperty("value", out var value) ? value : default;
        }

        // The radio buttons or checkboxes an answer would click, one selector per click.
        static IEnumerable<string> ChoiceSelectors(SurveyQuestion q, JsonElement a)
        {
            if (q.Type == "SINGLE" && a.ValueKind == JsonValueKind.Number)
                yield return string.Format(ChoiceOption, q.Id, a.GetInt32());
            else if (q.Type == "MULTI" && a.ValueKind == JsonValueKind.Array)
                foreach (var option in a.EnumerateArray()) yield return string.Format(ChoiceOption, q.Id, option.GetInt32());
            else if (q.Type == "GRID" && a.ValueKind == JsonValueKind.Object)
                foreach (var row in a.EnumerateObject()) yield return string.Format(ChoiceOption, q.Id + "-r" + row.Name, row.Value.GetInt32());
        }

        // The question the page is showing now. After the last question the page shows the outcome instead.
        string ShownQuestion(UiTargetApp app)
        {
            try { return app.GetAttribute(Target.FromSelector(CurrentQuestion), "data-qid"); }
            catch (Exception) { return "OUTCOME"; }
        }

        // Answers one question the way a respondent would. A missing, null or empty answer leaves the question blank.
        void Answer(UiTargetApp app, SurveyQuestion q, JsonElement a)
        {
            if (a.ValueKind == JsonValueKind.Null || a.ValueKind == JsonValueKind.Undefined) return;
            switch (q.Type)
            {
                case "NUMERIC":
                    app.TypeInto(Target.FromSelector(string.Format(NumberInput, q.Id)), TypeIntoOptions(a.GetRawText()));
                    break;
                case "OPEN":
                    app.TypeInto(Target.FromFuzzySelector(string.Format(TextArea, q.Id)), TypeIntoOptions(a.GetString()));
                    break;
                case "SINGLE":
                    app.Click(Target.FromSelector(string.Format(ChoiceOption, q.Id, a.GetInt32())), ClickOptions());
                    break;
                case "MULTI":
                    foreach (var option in a.EnumerateArray())
                        app.Click(Target.FromSelector(string.Format(ChoiceOption, q.Id, option.GetInt32())), ClickOptions());
                    break;
                case "GRID":
                    // One radio group per row, named <question>-r<row>; the value is the scale code.
                    foreach (var rowAnswer in a.EnumerateObject())
                        app.Click(Target.FromSelector(string.Format(ChoiceOption, q.Id + "-r" + rowAnswer.Name, rowAnswer.Value.GetInt32())), ClickOptions());
                    break;
                default:
                    throw new InvalidOperationException("Robot cannot answer question type " + q.Type);
            }
        }

        // DebuggerApi was the input method the survey page accepted when the targets were captured.
        static ClickOptions ClickOptions()
        {
            return new ClickOptions
            {
                ClickType = NClickType.Single,
                MouseButton = NMouseButton.Left,
                InteractionMode = NChildInteractionMode.DebuggerApi,
                Timeout = 10
            };
        }

        static TypeIntoOptions TypeIntoOptions(string text)
        {
            return new TypeIntoOptions
            {
                Text = text,
                EmptyFieldMode = NEmptyFieldMode.SingleLine,
                ClickBeforeMode = NClickMode.Single,
                InteractionMode = NChildInteractionMode.DebuggerApi,
                Timeout = 10
            };
        }
    }
}
