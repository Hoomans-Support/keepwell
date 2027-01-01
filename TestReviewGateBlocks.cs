using UiPath.CodedWorkflows;

namespace researchcopilot
{
    public class TestReviewGateBlocks : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN a freshly parsed spec
            var spec = QreParser.Parse(PipelineSteps.Resolve("samples/sample_qre.docx"));

            // WHEN there is no researcher approval on file
            var blocked = PipelineSteps.ApplyApproval(spec, "samples/does_not_exist.json");

            // THEN the gate refuses to pass
            testing.VerifyExpression(!blocked.Passed, "Gate must block when the researcher has not approved");

            // AND with the researcher's approval and resolutions it passes
            var spec2 = QreParser.Parse(PipelineSteps.Resolve("samples/sample_qre.docx"));
            var passed = PipelineSteps.ApplyApproval(spec2, "samples/approval.json");
            testing.VerifyExpression(passed.Passed, "Gate should pass once flags are resolved and approved");
        }
    }
}
