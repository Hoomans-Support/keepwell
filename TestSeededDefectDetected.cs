using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    public class TestSeededDefectDetected : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the approved spec with a known routing error seeded into Q4
            var expectedPath = PipelineSteps.Resolve("samples/expected_behaviour.json");
            var spec = PipelineSteps.ParseApproved("samples/sample_qre.docx", "samples/approval.json");
            var broken = SurveyTester.ApplySeededDefect(spec, expectedPath);

            // WHEN the same cases are run
            var results = SurveyTester.RunAll(broken, expectedPath);
            Log("Failed cases: " + string.Join(", ", results.Where(r => !r.Passed).Select(r => r.Id)));

            // THEN exactly the cases that depend on that route fail, and the others still pass
            testing.VerifyExpression(SurveyTester.DefectDetected(results, expectedPath), "The seeded defect should be caught by exactly the cases that depend on it");
        }
    }
}
