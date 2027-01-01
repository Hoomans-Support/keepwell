using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    public class TestParserFlagsAmbiguities : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the sample QRE with one ambiguous instruction and one unsupported question type
            var spec = QreParser.Parse(PipelineSteps.Resolve("samples/sample_qre.docx"));

            // WHEN parsed
            var actual = spec.Flags.Select(f => f.Question + ":" + f.Kind).OrderBy(x => x).ToList();
            var expected = SurveyTester.ExpectedFlags(PipelineSteps.Resolve("samples/expected_behaviour.json"));

            // THEN exactly those two are surfaced for the researcher, and nothing is guessed
            testing.VerifyAreEqual(string.Join(",", expected), string.Join(",", actual), "Parser should flag exactly the ambiguous and unsupported items");
        }
    }
}
