using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace researchcopilot
{
    // Deterministic survey runtime: given a spec and answers, returns the path taken and the outcome.
    public static class SurveyEngine
    {
        public static RunResult Run(SurveySpec spec, Dictionary<string, JsonElement> answers)
        {
            var result = new RunResult();
            var active = spec.Questions.Where(q => !q.Excluded).ToList();
            if (active.Count == 0)
            {
                result.Outcome = "EMPTY";
                return result;
            }
            var byId = active.ToDictionary(q => q.Id);
            var current = active[0];
            var guard = 0;

            while (true)
            {
                if (++guard > active.Count * 2 + 2)
                {
                    result.Outcome = "LOOP";
                    result.Detail = "route loop detected";
                    return result;
                }

                result.Path.Add(current.Id);
                JsonElement? answer = answers.TryGetValue(current.Id, out var a) ? a : (JsonElement?)null;
                var check = Validate(current, answer, answers);
                if (!check.Ok)
                {
                    result.Outcome = "INVALID";
                    result.Detail = current.Id + ": " + check.Reason;
                    return result;
                }

                var rule = PickRule(current, answers);
                if (rule == null)
                {
                    var i = active.IndexOf(current);
                    if (i + 1 >= active.Count)
                    {
                        result.Outcome = "COMPLETE";
                        return result;
                    }
                    current = active[i + 1];
                }
                else if (rule.Action == "TERMINATE")
                {
                    result.Outcome = "TERMINATE";
                    return result;
                }
                else if (rule.Action == "END")
                {
                    result.Outcome = "COMPLETE";
                    return result;
                }
                else if (byId.TryGetValue(rule.Target ?? "", out var next))
                {
                    current = next;
                }
                else
                {
                    result.Outcome = "BROKEN_ROUTE";
                    result.Detail = current.Id + " routes to missing or excluded " + rule.Target;
                    return result;
                }
            }
        }

        public static RouteRule PickRule(SurveyQuestion q, Dictionary<string, JsonElement> answers)
        {
            foreach (var r in q.Routing.Where(r => r.Condition != null))
                if (Matches(r.Condition, answers)) return r;
            return q.Routing.FirstOrDefault(r => r.Condition == null);
        }

        static bool Matches(string condition, Dictionary<string, JsonElement> answers)
        {
            if (!Conditions.TryParse(condition, out var any, out var clauses)) return false;
            bool Eval(Clause c)
            {
                if (!answers.TryGetValue(c.QuestionId, out var el)) return false;
                if (c.Op == "INCLUDES")
                {
                    if (el.ValueKind == JsonValueKind.Array)
                        return el.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Number && e.GetDouble() == c.Value);
                    return el.ValueKind == JsonValueKind.Number && el.GetDouble() == c.Value;
                }
                if (el.ValueKind != JsonValueKind.Number) return false;
                var v = el.GetDouble();
                switch (c.Op)
                {
                    case "=": return v == c.Value;
                    case "!=": return v != c.Value;
                    case "<": return v < c.Value;
                    case ">": return v > c.Value;
                    case "<=": return v <= c.Value;
                    case ">=": return v >= c.Value;
                    default: return false;
                }
            }
            return any ? clauses.Any(Eval) : clauses.All(Eval);
        }

        // A grid row is shown unless its HideIf matches, or its ShowIf is set and does not match.
        public static bool RowVisible(SurveyQuestion q, int row, Dictionary<string, JsonElement> answers)
        {
            var r = q.Rows[row - 1];
            var all = answers ?? new Dictionary<string, JsonElement>();
            if (r.HideIf != null && Matches(r.HideIf, all)) return false;
            if (r.ShowIf != null && !Matches(r.ShowIf, all)) return false;
            return true;
        }

        // answers is needed only to know which grid rows are hidden; without it every row counts as shown.
        public static ValidationResult Validate(SurveyQuestion q, JsonElement? value, Dictionary<string, JsonElement> answers = null)
        {
            var missing = value == null || value.Value.ValueKind == JsonValueKind.Null || value.Value.ValueKind == JsonValueKind.Undefined;
            if (missing)
                return q.Required ? Fail("required") : Pass();

            var v = value.Value;
            switch (q.Type)
            {
                case "NUMERIC":
                    if (v.ValueKind != JsonValueKind.Number) return Fail("not a number");
                    var d = v.GetDouble();
                    if (q.Validation != null && q.Validation.Kind == "range")
                    {
                        if (d != Math.Floor(d)) return Fail("not a whole number");
                        if (d < q.Validation.Min || d > q.Validation.Max)
                            return Fail("outside " + q.Validation.Min + " to " + q.Validation.Max);
                    }
                    return Pass();

                case "SINGLE":
                    if (v.ValueKind != JsonValueKind.Number) return Fail("not an option index");
                    var idx = v.GetDouble();
                    if (idx != Math.Floor(idx) || idx < 1 || idx > q.Options.Count) return Fail("option out of range");
                    return Pass();

                case "MULTI":
                    if (v.ValueKind != JsonValueKind.Array) return Fail("not a list of options");
                    var picks = v.EnumerateArray().ToList();
                    foreach (var p in picks)
                    {
                        if (p.ValueKind != JsonValueKind.Number) return Fail("not an option index");
                        var pi = p.GetDouble();
                        if (pi != Math.Floor(pi) || pi < 1 || pi > q.Options.Count) return Fail("option out of range");
                    }
                    var min = q.Validation != null && q.Validation.Kind == "minSelections" ? q.Validation.Min ?? 1 : (q.Required ? 1 : 0);
                    if (picks.Count < min) return Fail("fewer than " + min + " selection(s)");
                    if (q.Validation != null && q.Validation.Kind == "minSelections" && q.Validation.Max != null && picks.Count > q.Validation.Max)
                        return Fail("more than " + q.Validation.Max + " selection(s)");
                    if (picks.Count > 1 && picks.Any(p => q.Exclusive.Contains((int)p.GetDouble()))) return Fail("exclusive option combined with others");
                    return Pass();

                case "GRID":
                    if (v.ValueKind != JsonValueKind.Object) return Fail("not a set of row answers");
                    var rowAnswers = new HashSet<int>();
                    foreach (var p in v.EnumerateObject())
                    {
                        if (!int.TryParse(p.Name, out var rowNo) || rowNo < 1 || rowNo > q.Rows.Count) return Fail("row " + p.Name + " does not exist");
                        if (p.Value.ValueKind != JsonValueKind.Number) return Fail("row " + rowNo + " is not a scale code");
                        var code = p.Value.GetDouble();
                        if (code != Math.Floor(code) || code < 1 || code > q.Scale.Count) return Fail("row " + rowNo + " is outside the scale");
                        rowAnswers.Add(rowNo);
                    }
                    if (q.Required)
                        for (var rowNo = 1; rowNo <= q.Rows.Count; rowNo++)
                            if (RowVisible(q, rowNo, answers) && !rowAnswers.Contains(rowNo)) return Fail("row " + rowNo + " not answered");
                    return Pass();

                case "OPEN":
                    if (v.ValueKind != JsonValueKind.String) return Fail("not text");
                    if (q.Validation != null && q.Validation.Kind == "maxLength" && v.GetString().Length > q.Validation.Max)
                        return Fail("longer than " + q.Validation.Max + " characters");
                    return Pass();

                default:
                    return Fail("unsupported type " + q.Type);
            }
        }

        static ValidationResult Pass() { return new ValidationResult { Ok = true }; }
        static ValidationResult Fail(string reason) { return new ValidationResult { Ok = false, Reason = reason }; }
    }
}
