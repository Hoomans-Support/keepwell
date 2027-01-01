using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace researchcopilot
{
    // Makes demo respondents by walking the approved survey with the same routing and validation rules as the real one.
    // The answers are random but valid, steered towards the quota cells in the fieldwork plan. Every file is marked synthetic.
    public static class SyntheticRespondents
    {
        // Share of screener questions where a respondent answers in a way that screens them out.
        const double ScreenOutChance = 0.012;

        static readonly string[] OpenPool =
        {
            "The signal is weak at home", "Price is fair for what I get", "Customer service was helpful",
            "Data runs out too quickly", "Network is slow in the evening", "No complaints", "Good coverage where I live",
            "Promotions are hard to understand", "The app works well", "I would like more quota for the price"
        };

        public class Result
        {
            public int Completes { get; set; }
            public int ScreenOuts { get; set; }
            public int Files { get; set; }
        }

        public static Result Generate(SurveySpec spec, FieldworkPlan plan, string outDir, int count, int seed, int startIndex)
        {
            var rng = new Random(seed);
            var active = spec.Questions.Where(q => !q.Excluded).ToList();
            var dir = PipelineSteps.Resolve(outDir);
            Directory.CreateDirectory(dir);
            var result = new Result();
            var baseTime = new DateTime(2026, 11, 9, 8, 0, 0, DateTimeKind.Utc);

            for (var n = 0; n < count; n++)
            {
                var index = startIndex + n;
                var forced = new Dictionary<string, int>();
                foreach (var quota in plan.Quotas)
                {
                    var cell = PickCell(quota, rng);
                    if (cell != null && cell.Codes.Count > 0) forced[quota.Variable] = cell.Codes[rng.Next(cell.Codes.Count)];
                }

                var answers = new Dictionary<string, JsonElement>();
                var path = new List<string>();
                var current = active[0];
                string outcome = null;

                for (var guard = 0; guard < active.Count * 2 + 2 && outcome == null; guard++)
                {
                    path.Add(current.Id);
                    var screener = current.Id.StartsWith("S", StringComparison.OrdinalIgnoreCase);
                    var avoidScreenOut = screener && rng.NextDouble() > ScreenOutChance;
                    var el = Answer(current, answers, forced, rng, avoidScreenOut);
                    if (el != null) answers[current.Id] = el.Value;

                    var rule = SurveyEngine.PickRule(current, answers);
                    if (rule == null)
                    {
                        var i = active.IndexOf(current);
                        if (i + 1 >= active.Count) outcome = "COMPLETE"; else current = active[i + 1];
                    }
                    else if (rule.Action == "TERMINATE") outcome = "TERMINATE";
                    else if (rule.Action == "END") outcome = "COMPLETE";
                    else
                    {
                        var next = active.FirstOrDefault(q => q.Id == rule.Target);
                        if (next == null) outcome = "BROKEN_ROUTE"; else current = next;
                    }
                }
                outcome = outcome ?? "LOOP";

                var response = new
                {
                    survey = spec.Title,
                    submittedAt = baseTime.AddMinutes(index * 9).ToString("o"),
                    outcome,
                    path,
                    answers,
                    synthetic = true
                };
                var file = Path.Combine(dir, ResponseFiles.Prefix + "synthetic-" + index.ToString("0000") + ".json");
                File.WriteAllText(file, JsonSerializer.Serialize(response, PipelineSteps.Json));
                result.Files++;
                if (outcome == "COMPLETE") result.Completes++; else if (outcome == "TERMINATE") result.ScreenOuts++;
            }
            return result;
        }

        static QuotaCell PickCell(QuotaDef quota, Random rng)
        {
            var total = quota.Cells.Sum(c => Math.Max(c.Target, 1));
            var pick = rng.Next(total);
            foreach (var c in quota.Cells)
            {
                pick -= Math.Max(c.Target, 1);
                if (pick < 0) return c;
            }
            return quota.Cells.FirstOrDefault();
        }

        static JsonElement? Answer(SurveyQuestion q, Dictionary<string, JsonElement> answers, Dictionary<string, int> forced, Random rng, bool avoidScreenOut)
        {
            if (!q.Required && rng.NextDouble() < 0.1) return null;
            if (forced.TryGetValue(q.Id, out var code) && q.Type == "SINGLE")
                return JsonSerializer.SerializeToElement(code);

            JsonElement? last = null;
            for (var attempt = 0; attempt < 40; attempt++)
            {
                var candidate = Draw(q, rng, answers);
                if (candidate == null) return null;
                if (!SurveyEngine.Validate(q, candidate, answers).Ok) continue;
                last = candidate;
                if (!avoidScreenOut) return candidate;

                var trial = new Dictionary<string, JsonElement>(answers) { [q.Id] = candidate.Value };
                var rule = SurveyEngine.PickRule(q, trial);
                if (rule == null || rule.Action != "TERMINATE") return candidate;
            }
            return last;
        }

        static JsonElement? Draw(SurveyQuestion q, Random rng, Dictionary<string, JsonElement> answers)
        {
            switch (q.Type)
            {
                case "GRID":
                {
                    // Rows lean positive; a scale code marked "[outside scale]" (not applicable) is picked now and then.
                    var inside = q.Scale.Count(l => !l.Contains("[outside scale]"));
                    var rowsAnswered = new Dictionary<string, int>();
                    for (var i = 1; i <= q.Rows.Count; i++)
                    {
                        if (!SurveyEngine.RowVisible(q, i, answers)) continue;
                        var u = (rng.NextDouble() + rng.NextDouble()) / 2;
                        var code = inside < q.Scale.Count && rng.NextDouble() < 0.04 ? q.Scale.Count : Math.Min(inside, 1 + (int)(inside * Math.Pow(u, 0.5)));
                        if (q.Rows[i - 1].AttentionCheck) code = Math.Min(4, inside);
                        rowsAnswered[i.ToString()] = code;
                    }
                    return JsonSerializer.SerializeToElement(rowsAnswered);
                }
                case "NUMERIC":
                {
                    var min = q.Validation?.Min ?? 0;
                    var max = q.Validation?.Max ?? 100;
                    var span = max - min;
                    var u = (rng.NextDouble() + rng.NextDouble()) / 2;
                    var v = span <= 20 ? min + Math.Round(span * Math.Pow(u, 0.45)) : min + Math.Round(span * rng.NextDouble() * rng.NextDouble());
                    return JsonSerializer.SerializeToElement(v);
                }
                case "SINGLE":
                {
                    var n = q.Options.Count;
                    if (n == 0) return null;
                    var u = (rng.NextDouble() + rng.NextDouble()) / 2;
                    // Satisfaction scales lean positive and "how likely to switch" leans low, so the demo numbers look plausible.
                    var lean = q.Options[0].StartsWith("Very dissatisfied", StringComparison.OrdinalIgnoreCase) ? 0.5
                        : q.Options[0].StartsWith("Very unlikely", StringComparison.OrdinalIgnoreCase) ? 1.5 : 0.7;
                    var pick = Math.Min(n, 1 + (int)(n * Math.Pow(u, lean)));
                    return JsonSerializer.SerializeToElement(pick);
                }
                case "MULTI":
                {
                    var n = q.Options.Count;
                    if (n == 0) return null;
                    if (q.Exclusive.Count > 0 && rng.NextDouble() < 0.1)
                        return JsonSerializer.SerializeToElement(new[] { q.Exclusive[rng.Next(q.Exclusive.Count)] });
                    var pool = Enumerable.Range(1, n).Where(c => !q.Exclusive.Contains(c)).OrderBy(_ => rng.Next()).ToList();
                    var max = (int)(q.Validation != null && q.Validation.Kind == "minSelections" && q.Validation.Max != null ? q.Validation.Max.Value : 3);
                    var k = 1 + rng.Next(Math.Min(max, Math.Min(3, pool.Count)));
                    return JsonSerializer.SerializeToElement(pool.Take(k).OrderBy(c => c).ToArray());
                }
                case "OPEN":
                    return JsonSerializer.SerializeToElement(OpenPool[rng.Next(OpenPool.Length)]);
                default:
                    return null;
            }
        }
    }
}
