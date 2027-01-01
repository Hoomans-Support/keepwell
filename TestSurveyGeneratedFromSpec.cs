using System.IO;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    public class TestSurveyGeneratedFromSpec : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the approved spec
            var spec = PipelineSteps.ParseApproved("samples/sample_qre.docx", "samples/approval.json");

            // WHEN the robot generates the respondent survey
            PipelineSteps.WriteSurvey("output/survey.html", spec);
            var html = File.ReadAllText(PipelineSteps.Resolve("output/survey.html"));

            // THEN the page carries exactly the questions a respondent should see, in order
            var embedded = JsonDocument.Parse(SurveyGenerator.SpecJson(spec)).RootElement.GetProperty("questions");
            var ids = embedded.EnumerateArray().Select(q => q.GetProperty("id").GetString()).ToList();
            var expectedIds = spec.Questions.Where(q => !q.Excluded).Select(q => q.Id).ToList();
            testing.VerifyExpression(ids.SequenceEqual(expectedIds), "Survey should hold the approved, non-excluded questions in order");
            testing.VerifyExpression(!ids.Contains("Q10"), "Excluded question must not appear in the survey");
            testing.VerifyExpression(html.Contains(SurveyGenerator.SpecJson(spec)), "The spec must be embedded in the page");
            testing.VerifyExpression(!html.Contains("/*SPEC*/") && !html.Contains("/*TITLE*/"), "No template placeholder may be left in the page");
        }
    }
}
