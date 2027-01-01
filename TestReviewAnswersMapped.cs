using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The account manager's saved answers become the playbook's signal values through the questionnaire's [SIGNAL] tags
    // (option n = the signal's nth allowed value), the free-text answers become the brief's notes word for word, and
    // anything the robot cannot map is named, never guessed. The scorer then runs on real answers, not typed-in values.
    public class TestReviewAnswersMapped : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var spec = QreParser.Parse(PipelineSteps.Resolve(DemoBriefs.Questionnaire));
            var book = AccountRisk.LoadPlaybook(DemoBriefs.Playbook);
            const string dir = "samples/account_risk/responses";

            // GIVEN the demo responses (every account but ENT-2048, which is not in the CRM, so no link could be made), each a path
            // the questionnaire really allows: the engine walks the same answers to the same questions, up to the end or
            // to the technical team's part (which is theirs to answer)
            foreach (var n in Enumerable.Range(2041, 12).Where(n => n != 2048))
            {
                var id = "ENT-" + n;
                var r = ReviewAnswers.Latest(dir, id, DemoBriefs.AccountManagerTeam);
                testing.VerifyExpression(r != null, "There should be a finished account manager response for " + id);
                if (r == null) continue;
                var run = SurveyEngine.Run(spec, r.Answers.ToDictionary(kv => kv.Key, kv => kv.Value));
                var amPath = new List<string>();
                var handedOver = false;
                foreach (var q in run.Path.Select(q => spec.Questions.First(x => x.Id == q)))
                {
                    if (q.RobotFills != null) continue;
                    if (q.Team != DemoBriefs.AccountManagerTeam) { handedOver = true; break; }
                    amPath.Add(q.Id);
                }
                testing.VerifyExpression((run.Outcome == "COMPLETE" || handedOver) && amPath.SequenceEqual(r.Path),
                    id + ": the saved path " + string.Join(",", r.Path) + " should be what the questionnaire routes (" + run.Outcome + (handedOver ? ", then the technical team" : "") + ": " + string.Join(",", amPath) + ")");
            }

            // WHEN ENT-2041's response is mapped
            var m = ReviewAnswers.Map(spec, book, ReviewAnswers.Latest(dir, "ENT-2041", DemoBriefs.AccountManagerTeam), "ENT-2041");
            Log("ENT-2041: " + string.Join(", ", m.Signals.Select(kv => kv.Key + "=" + kv.Value)) + " | notes " + string.Join(",", m.Notes.Select(n => n.Question))
                + " | context " + string.Join("; ", m.Context.Select(c => c.Question + ": " + c.Answer)));

            // THEN options become the playbook's values, numbers stay numbers, and nothing is flagged
            testing.VerifyExpression(m.Problems.Count == 0, "No problems expected: " + string.Join(" ", m.Problems));
            Expect(m, "am_relationship", "manager_level");
            Expect(m, "am_competitor_active", "yes");
            Expect(m, "am_usage_trend", "flat");
            Expect(m, "am_renewal_confidence", "4");
            Expect(m, "am_complaint_experience", "4");
            Expect(m, "contract_days_left", "51");
            // ...the notes come word for word, in questionnaire order (A9 about the complaints, then A7 for the director)
            testing.VerifyExpression(string.Join(",", m.Notes.Select(n => n.Question)) == "A9,A7"
                && m.Notes[0].Text.StartsWith("The refund was quick") && m.Notes[0].Label.StartsWith("What did the client say"),
                "Notes should be A9 then A7, word for word; got " + string.Join(",", m.Notes.Select(n => n.Question)));
            // ...and the context answers read as the options chosen
            testing.VerifyExpression(m.Context.Any(c => c.Question == "A5" && c.Answer == "Yes, terms are being discussed")
                && m.Context.Any(c => c.Question == "S2" && c.Answer == "Yes"), "A5 and S2 should read as their options");

            // AND the other two map the less common options correctly (hand-checked against the playbook's allowed values)
            var m44 = ReviewAnswers.Map(spec, book, ReviewAnswers.Latest(dir, "ENT-2044", DemoBriefs.AccountManagerTeam), "ENT-2044");
            Expect(m44, "am_relationship", "procurement_only");
            Expect(m44, "am_competitor_active", "not_sure");
            Expect(m44, "am_usage_trend", "down");
            testing.VerifyExpression(m44.Notes.Count == 2 && m44.Notes[0].Question == "L3" && m44.Notes[1].Question == "A9", "ENT-2044 left A7 empty, so two notes in questionnaire order (L3, A9); got " + string.Join(",", m44.Notes.Select(x => x.Question)));
            // ...and the lapsed-contract answers: why not renewed, what was done ("Nothing yet" starts the follow-up)
            testing.VerifyExpression(m44.Context.Any(c => c.Question == "L1" && c.Answer == "They are unhappy with our service") && m44.Context.Any(c => c.Question == "L2" && c.Answer == "Nothing yet") && m44.NothingYet,
                "ENT-2044's L1/L2 should be kept as context and flag 'nothing yet'");
            testing.VerifyExpression(m44.Notes[0].Text.Contains("\n"), "L3's two lines should be kept as written (one note per line on the board)");

            // AND end to end: queue -> response -> signals -> score lands where the playbook says
            var briefs = DemoBriefs.Build("samples/account_risk/review_queue_demo.json", dir);
            var got = string.Join("; ", briefs.Select(b => b.Result.AccountId + " " + b.Result.Tier + " " + b.Result.Points));
            Log(got);
            // (worked out by hand from the playbook before running: e.g. ENT-2049 R3 15 + R4 15 + R5 15 + R6 20 = 65; ENT-2051 R1 25 + R4 15 = 40)
            testing.VerifyExpression(got == "ENT-2041 Retention case 75; ENT-2042 No action 0; ENT-2043 Check-in call 35; ENT-2044 Retention case 90; "
                + "ENT-2045 Check-in call 35; ENT-2046 No action 0; ENT-2047 Check-in call 35; ENT-2048 Needs human 0; ENT-2049 Retention case 65; "
                + "ENT-2050 No action 0; ENT-2051 Check-in call 40; ENT-2052 No action 0", "Scores from the saved answers: " + got);
            var e48 = briefs.Single(b => b.Result.AccountId == "ENT-2048").Result;
            testing.VerifyExpression(string.Join(" ", e48.Problems) == DemoBriefs.NotInCrm + " " + DemoBriefs.NoResponse,
                "ENT-2048 should go to a person for two plain reasons (not in the CRM, no response), not one line per missing signal; got " + string.Join(" ", e48.Problems));

            // AND what cannot be mapped is named, never guessed
            var bad = ReviewAnswers.Latest(dir, "ENT-2041", DemoBriefs.AccountManagerTeam);
            bad.Answers["A2"] = Num(4);            // there are only 3 options
            bad.Answers["T1"] = Num(1);            // the technical team's question
            bad.Outcome = "INVALID";
            var p = ReviewAnswers.Map(spec, book, bad, "ENT-2049").Problems;
            foreach (var x in p) Log("Problem: " + x);
            testing.VerifyExpression(p.Count == 4 && p.Any(x => x.StartsWith("A2")) && p.Any(x => x.StartsWith("T1")) && p.Any(x => x.Contains("not finished")) && p.Any(x => x.Contains("not ENT-2049")),
                "Option 4 on A2, a technical answer, an unfinished response and the wrong account should all be named; got " + p.Count);

            // AND if the playbook gains a value the questionnaire doesn't offer, the two are said to disagree
            book.Signals.First(s => s.Name == "am_usage_trend").Allowed.Add("seasonal");
            var d = ReviewAnswers.Map(spec, book, ReviewAnswers.Latest(dir, "ENT-2041", DemoBriefs.AccountManagerTeam)).Problems;
            testing.VerifyExpression(d.Count == 1 && d[0].Contains("disagree"), "A3 vs am_usage_trend should be flagged as a disagreement; got " + string.Join(" ", d));
            book.Signals.First(s => s.Name == "am_usage_trend").Allowed.Remove("seasonal");

            // AND a response with problems is not scored: the account goes to a person; so does an account with no response yet
            var tmp = PipelineSteps.Resolve("output/_test/responses");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            foreach (var f in Directory.GetFiles(PipelineSteps.Resolve(dir))) File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)));
            var newer = Path.Combine(tmp, "survey-response-ENT-2045-account-manager-2026-11-20T08-00-00-000Z.json");
            File.WriteAllText(newer, File.ReadAllText(Directory.GetFiles(tmp, "*ENT-2045*").Single()).Replace("2026-11-19T14:27:15.230Z", "2026-11-20T08:00:00.000Z").Replace("\"A2\": 1", "\"A2\": 7"));
            File.Delete(Directory.GetFiles(tmp, "*ENT-2044*").Single());
            var after = DemoBriefs.Build("samples/account_risk/review_queue_demo.json", tmp);
            var e45 = after.Single(b => b.Result.AccountId == "ENT-2045").Result;
            var e44 = after.Single(b => b.Result.AccountId == "ENT-2044").Result;
            Log("ENT-2045: " + e45.Tier + " (" + string.Join(" ", e45.Problems) + ") | ENT-2044: " + e44.Tier + " (" + string.Join(" ", e44.Problems) + ")");
            testing.VerifyExpression(e45.Status == RiskResult.NeedsHuman && e45.Problems.Any(x => x.StartsWith("A2")),
                "The newest ENT-2045 response (A2 = 7) should be the one used, and send the account to a person");
            testing.VerifyExpression(e44.Status == RiskResult.NeedsHuman && string.Join(" ", e44.Problems) == DemoBriefs.NoResponse,
                "ENT-2044 with no response should go to a person, saying the response is missing");
        }

        void Expect(MappedAnswers m, string signal, string value)
        {
            m.Signals.TryGetValue(signal, out var got);
            testing.VerifyExpression(got == value, signal + " should be " + value + ", got " + (got ?? "nothing"));
        }

        static JsonElement Num(int n) => JsonDocument.Parse(n.ToString()).RootElement.Clone();
    }
}
