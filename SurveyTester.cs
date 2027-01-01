using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace researchcopilot
{
    // Runs the hand-authored expected behaviour against a spec. Deterministic, code-based verification.
    public static class SurveyTester
    {
        public static List<CaseResult> RunAll(SurveySpec spec, string expectedPath)
        {
            var results = new List<CaseResult>();
            using var doc = JsonDocument.Parse(File.ReadAllText(expectedPath));
            var root = doc.RootElement;

            foreach (var c in root.GetProperty("routeCases").EnumerateArray())
            {
                var answers = new Dictionary<string, JsonElement>();
                foreach (var p in c.GetProperty("answers").EnumerateObject()) answers[p.Name] = p.Value;

                var expPath = c.GetProperty("expectedPath").EnumerateArray().Select(e => e.GetString()).ToList();
                var expOutcome = c.GetProperty("expectedOutcome").GetString();
                var run = SurveyEngine.Run(spec, answers);
                var ok = run.Outcome == expOutcome && run.Path.SequenceEqual(expPath);

                results.Add(new CaseResult
                {
                    Id = c.GetProperty("id").GetString(),
                    Name = c.GetProperty("name").GetString(),
                    Kind = "route",
                    Passed = ok,
                    Expected = expOutcome + ": " + string.Join(">", expPath),
                    Actual = run.Outcome + ": " + string.Join(">", run.Path) + (run.Detail != null ? " (" + run.Detail + ")" : "")
                });
            }

            foreach (var c in root.GetProperty("validationCases").EnumerateArray())
            {
                var qid = c.GetProperty("question").GetString();
                var question = spec.Questions.FirstOrDefault(q => q.Id == qid);
                JsonElement? value = null;
                if (c.TryGetProperty("valueLength", out var vl))
                    value = JsonSerializer.SerializeToElement(new string('x', vl.GetInt32()));
                else if (c.TryGetProperty("value", out var v) && v.ValueKind != JsonValueKind.Null)
                    value = v;

                var expectedValid = c.GetProperty("valid").GetBoolean();
                var actual = question == null ? new ValidationResult { Ok = false, Reason = "question missing" } : SurveyEngine.Validate(question, value);

                results.Add(new CaseResult
                {
                    Id = c.GetProperty("id").GetString(),
                    Name = qid + " validation",
                    Kind = "validation",
                    Passed = actual.Ok == expectedValid,
                    Expected = expectedValid ? "valid" : "invalid",
                    Actual = actual.Ok ? "valid" : "invalid (" + actual.Reason + ")"
                });
            }
            return results;
        }

        // Deep copy of the spec with the seeded routing defect applied.
        public static SurveySpec ApplySeededDefect(SurveySpec spec, string expectedPath)
        {
            var copy = JsonSerializer.Deserialize<SurveySpec>(JsonSerializer.Serialize(spec));
            using var doc = JsonDocument.Parse(File.ReadAllText(expectedPath));
            var m = doc.RootElement.GetProperty("seededDefect").GetProperty("mutation");
            var q = copy.Questions.First(x => x.Id == m.GetProperty("question").GetString());
            var rule = q.Routing.First(r => r.Condition == null && r.Action == "GOTO");
            rule.Target = m.GetProperty("wrongTarget").GetString();
            return copy;
        }

        // True when exactly the cases listed as expectedToFail fail, and the cases listed as expectedToStillPass pass.
        public static bool DefectDetected(List<CaseResult> results, string expectedPath)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(expectedPath));
            var d = doc.RootElement.GetProperty("seededDefect");
            var shouldFail = d.GetProperty("expectedToFail").EnumerateArray().Select(e => e.GetString()).OrderBy(x => x).ToList();
            var shouldPass = d.GetProperty("expectedToStillPass").EnumerateArray().Select(e => e.GetString()).ToList();
            var failed = results.Where(r => !r.Passed).Select(r => r.Id).OrderBy(x => x).ToList();
            var passedIds = results.Where(r => r.Passed).Select(r => r.Id).ToList();
            return failed.SequenceEqual(shouldFail) && shouldPass.All(passedIds.Contains);
        }

        public static List<string> ExpectedFlags(string expectedPath)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(expectedPath));
            return doc.RootElement.GetProperty("expectedParserFlags").EnumerateArray()
                .Select(f => f.GetProperty("question").GetString() + ":" + f.GetProperty("kind").GetString())
                .OrderBy(x => x).ToList();
        }
    }
}
