using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Ground-truths the generic ROUTING/TERMINATE mechanism on a brand funnel (aware -> considered ->
    // tried -> used), proving a drop-off works at every gate, not only at the top of a questionnaire.
    public class TestFunnelDropOffAtEveryGate : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the approved funnel spec (no flags to resolve)
            var spec = PipelineSteps.ParseApproved("samples/funnel/funnel_qre.docx", "samples/funnel/approval.json");

            // WHEN every expected route case is run: drop-off at gate 1, 2 and 3, and completion through gate 4
            var results = SurveyTester.RunAll(spec, PipelineSteps.Resolve("samples/funnel/expected_behaviour.json"));
            foreach (var r in results.Where(r => !r.Passed))
                Log(r.Id + " failed. Expected " + r.Expected + " but got " + r.Actual);

            // THEN all of them pass
            testing.VerifyExpression(results.All(r => r.Passed), "All funnel route cases should pass on the approved spec");
            testing.VerifyExpression(results.Count == 5, "Expected 5 route cases (3 drop-off gates, 2 full-funnel endings), got: " + results.Count);
        }
    }
}
