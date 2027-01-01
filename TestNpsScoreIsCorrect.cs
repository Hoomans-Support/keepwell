using System.IO;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Ground-truths the "nps" stat kind (Fieldwork.cs) against a hand-calculated score, using the
    // real B3 question wired up in samples/csat_full/fieldwork_plan.json.
    public class TestNpsScoreIsCorrect : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN 10 completed responses with known B3 (0-10 recommend) answers:
            // promoters 10,9,9 (3); passives 8,8,7 (3); detractors 6,5,2,0 (4)
            var scores = new[] { 10, 9, 9, 8, 8, 7, 6, 5, 2, 0 };
            var dir = "output/_test/nps_responses";
            var full = PipelineSteps.Resolve(dir);
            if (Directory.Exists(full)) Directory.Delete(full, true);
            Directory.CreateDirectory(full);
            try
            {
                for (var i = 0; i < scores.Length; i++)
                    File.WriteAllText(Path.Combine(full, "survey-response-nps-" + i + ".json"),
                        "{\"outcome\":\"COMPLETE\",\"path\":[\"B3\"],\"answers\":{\"B3\":" + scores[i] + "},\"synthetic\":true}");

                var plan = Fieldwork.LoadPlan("samples/csat_full/fieldwork_plan.json");
                var responses = Fieldwork.LoadResponses(dir);

                // WHEN the plan's "nps" stat (Question B3) is computed from these responses
                var status = Fieldwork.Compute(plan, responses);
                var menu = Fieldwork.Menu(plan, status, responses);
                var nps = menu.First(m => m.Id == "nps");
                Log("NPS value: " + nps.Value);

                // THEN it matches the hand-calculated score: (3 promoters - 4 detractors) / 10 * 100 = -10
                testing.VerifyExpression(nps.Value == "-10 (promoters 30.0%, detractors 40.0%)",
                    "NPS should be -10 with 30.0% promoters and 40.0% detractors, got: " + nps.Value);
                testing.VerifyExpression(nps.Base == 10, "NPS base should be all 10 completed responses, got: " + nps.Base);
            }
            finally
            {
                Directory.Delete(full, true);
            }
        }
    }
}
