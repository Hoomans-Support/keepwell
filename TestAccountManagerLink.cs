using System;
using System.Collections.Generic;
using System.IO;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The link an account manager gets: their part only, for one account, with the robot's values built in.
    // A link never goes out with a missing or wrong robot value, and the robot never answers for the account manager.
    public class TestAccountManagerLink : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var spec = QreParser.Parse(PipelineSteps.Resolve("samples/account_risk/account_review_qre.docx"));

            // GIVEN what the robot read for PT Delta Fintech Indonesia: Financial services, 60 days left, 4 complaints (1 open), technical visit
            var sitting = new Sitting
            {
                Team = "ACCOUNT MANAGER",
                AccountId = "ENT-2049",
                AccountName = "PT Delta Fintech Indonesia",
                Respondent = "Bima Saputra",
                Prefill = new Dictionary<string, double> { ["H1"] = 9, ["H2"] = 60, ["H3"] = 4, ["H4"] = 1, ["H5"] = 1 }
            };

            // WHEN the link page is generated
            var problems = SurveyGenerator.PrefillProblems(spec, sitting);
            testing.VerifyExpression(problems.Count == 0, "Complete robot values should be accepted, got: " + string.Join("; ", problems));
            var html = SurveyGenerator.Html(spec, sitting);
            var file = PipelineSteps.Resolve("output/_test/account_review_ENT-2049_account-manager.html");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, html);
            Log("Wrote " + file);

            // THEN the page carries the sitting and no template placeholder is left
            testing.VerifyExpression(html.Contains("\"accountId\":\"ENT-2049\"") && html.Contains("\"team\":\"ACCOUNT MANAGER\""), "The page should carry the account and team");
            testing.VerifyExpression(!html.Contains("/*SITTING*/") && !html.Contains("/*SPEC*/") && !html.Contains("/*TITLE*/") && !html.Contains("/*BRAND*/") && !html.Contains("/*LOCKUP*/"), "No template placeholder may be left");

            // GIVEN Arunika Tickets could not be read (no complaint counts)
            sitting.Prefill.Remove("H3");
            sitting.Prefill.Remove("H4");
            problems = SurveyGenerator.PrefillProblems(spec, sitting);
            Log("Missing values: " + string.Join("; ", problems));
            // THEN both gaps are named and no page is made
            testing.VerifyExpression(problems.Count == 2 && problems[0].StartsWith("H3") && problems[1].StartsWith("H4"), "H3 and H4 should be named, got: " + string.Join("; ", problems));
            var refused = false;
            try { SurveyGenerator.Html(spec, sitting); } catch (InvalidOperationException e) { refused = true; Log("Refused: " + e.Message); }
            testing.VerifyExpression(refused, "A link must not be generated with missing robot values");

            // GIVEN the robot tries to fill in an account manager answer (A1) and a contract value out of range
            sitting.Prefill["H3"] = 4;
            sitting.Prefill["H4"] = 1;
            sitting.Prefill["A1"] = 1;
            sitting.Prefill["H2"] = 99999;
            problems = SurveyGenerator.PrefillProblems(spec, sitting);
            Log("Wrong values: " + string.Join("; ", problems));
            // THEN both are refused
            testing.VerifyExpression(problems.Count == 2 && problems.Exists(p => p.StartsWith("H2")) && problems.Exists(p => p.StartsWith("A1 is not a robot-filled question")),
                "H2 out of range and A1 prefilled should both be refused, got: " + string.Join("; ", problems));
        }
    }
}
