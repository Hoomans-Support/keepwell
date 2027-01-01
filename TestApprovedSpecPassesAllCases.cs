using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    public class TestApprovedSpecPassesAllCases : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the approved spec
            var spec = PipelineSteps.ParseApproved("samples/sample_qre.docx", "samples/approval.json");

            // WHEN every expected route and validation case is run
            var results = SurveyTester.RunAll(spec, PipelineSteps.Resolve("samples/expected_behaviour.json"));
            foreach (var r in results.Where(r => !r.Passed))
                Log(r.Id + " failed. Expected " + r.Expected + " but got " + r.Actual);

            // THEN all of them pass
            testing.VerifyExpression(results.All(r => r.Passed), "All route and validation cases should pass on the approved spec");
        }
    }
}
