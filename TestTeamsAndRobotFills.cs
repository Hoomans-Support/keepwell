using System.IO;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Robot-filled values and teams: the robot fills account data (segment, days left, complaints) before sending,
    // routing branches on it like any answer, and each team's questions never branch on another team's answers.
    public class TestTeamsAndRobotFills : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var expectedPath = PipelineSteps.Resolve("samples/teams/expected_behaviour.json");

            // GIVEN the engine-check questionnaire: three robot-filled values, an account manager section, a technical section
            var spec = QreParser.Parse(PipelineSteps.Resolve("samples/teams/teams_qre.docx"));

            // THEN it reads cleanly, with every question assigned to the robot or a team
            var flags = spec.Flags.Select(f => f.Question + ":" + f.Kind + " " + f.Text).ToList();
            testing.VerifyExpression(flags.Count == 0, "teams_qre.docx should have no flags, got: " + string.Join("; ", flags));
            var owners = string.Join(",", spec.Questions.Select(q => q.Id + "=" + (q.RobotFills != null ? "ROBOT" : q.Team)));
            Log("Owners: " + owners);
            testing.VerifyAreEqual("H1=ROBOT,H2=ROBOT,H3=ROBOT,A1=ACCOUNT MANAGER,A2=ACCOUNT MANAGER,A3=ACCOUNT MANAGER,T1=TECHNICAL,T2=TECHNICAL",
                owners, "Each question should belong to the robot or its section's team");

            // WHEN the hand-written route and validation cases run, robot-filled values supplied like answers
            var results = SurveyTester.RunAll(spec, expectedPath);
            foreach (var r in results.Where(r => !r.Passed))
                Log("FAILED " + r.Id + " " + r.Name + ": expected " + r.Expected + ", got " + r.Actual);

            // THEN every case passes, including the one where the robot could not read the contract date
            testing.VerifyExpression(results.Count == 9 && results.All(r => r.Passed),
                results.Count(r => r.Passed) + " of " + results.Count + " cases passed (expected 9 of 9)");

            // GIVEN the same questionnaire with three planted mistakes
            var planted = QreParser.Parse(PipelineSteps.Resolve("samples/teams/teams_qre_planted_errors.docx"));

            // THEN exactly those three are flagged: free text the robot cannot fill, a technical question
            // branching on the account manager's answer, and a question no team is sent
            var actual = planted.Flags.Select(f => f.Question + ":" + f.Kind).OrderBy(x => x).ToList();
            using var doc = JsonDocument.Parse(File.ReadAllText(expectedPath));
            var expected = doc.RootElement.GetProperty("plantedErrors").GetProperty("expectedParserFlags").EnumerateArray()
                .Select(f => f.GetProperty("question").GetString() + ":" + f.GetProperty("kind").GetString()).OrderBy(x => x).ToList();
            foreach (var f in planted.Flags) Log("Flag " + f.Question + " " + f.Kind + ": " + f.Text);
            testing.VerifyAreEqual(string.Join(",", expected), string.Join(",", actual), "The three planted mistakes should be flagged, and nothing else");
        }
    }
}
