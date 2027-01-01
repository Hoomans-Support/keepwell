using System.Linq;
using System.Net;
using System.Text.Json;

namespace researchcopilot
{
    // Generates the respondent-facing survey from the approved spec: one self-contained HTML file,
    // no server; the only external request is the Keepwell web fonts (system fonts are used offline). The page follows the same routing and validation rules as SurveyEngine.
    public static class SurveyGenerator
    {
        static readonly JsonSerializerOptions Camel = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        // Only the questions a respondent can see go into the page; excluded ones never reach it.
        public static string SpecJson(SurveySpec spec)
        {
            var visible = new
            {
                title = spec.Title,
                questions = spec.Questions.Where(q => !q.Excluded).Select(q => new
                {
                    id = q.Id,
                    text = q.Text,
                    type = q.Type,
                    required = q.Required,
                    options = q.Options,
                    exclusive = q.Exclusive,
                    pipeAs = q.PipeAs,
                    team = q.Team,
                    robotFills = q.RobotFills != null,
                    rows = q.Rows.Select(r => new { text = r.Text, hideIf = r.HideIf, showIf = r.ShowIf }),
                    scale = q.Scale,
                    validation = q.Validation == null ? null : new { kind = q.Validation.Kind, min = q.Validation.Min, max = q.Validation.Max },
                    routing = q.Routing.Select(r => new { condition = r.Condition, action = r.Action, target = r.Target })
                })
            };
            return JsonSerializer.Serialize(visible, Camel).Replace("</", "<\\/");
        }

        // sitting = null: the whole survey for one respondent, as before. Otherwise one team's part for one account.
        public static string Html(SurveySpec spec, Sitting sitting = null)
        {
            if (sitting != null)
            {
                var problems = PrefillProblems(spec, sitting);
                if (problems.Count > 0)
                    throw new System.InvalidOperationException("Not sending " + sitting.AccountId + ": " + string.Join("; ", problems));
            }
            return SurveyTemplate.Html
                .Replace("/*TITLE*/", WebUtility.HtmlEncode(spec.Title ?? "Survey"))
                .Replace("/*BRAND*/", Brand.Head())
                .Replace("/*LOCKUP*/", Brand.Lockup(24))
                .Replace("/*SPEC*/null", SpecJson(spec))
                .Replace("/*SITTING*/null", sitting == null ? "null" : JsonSerializer.Serialize(sitting, Camel).Replace("</", "<\\/"));
        }

        // Before a link goes out: every robot-filled value is present and valid, and nothing else is prefilled.
        // A problem here means the robot could not read a system; the account goes to a person instead.
        public static System.Collections.Generic.List<string> PrefillProblems(SurveySpec spec, Sitting sitting)
        {
            var problems = new System.Collections.Generic.List<string>();
            var active = spec.Questions.Where(q => !q.Excluded).ToList();
            if (sitting.Team != null && !active.Any(q => q.Team == sitting.Team))
                problems.Add("no questions for team " + sitting.Team);
            var answers = sitting.Prefill.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value));
            foreach (var q in active.Where(q => q.RobotFills != null))
            {
                JsonElement? value = answers.TryGetValue(q.Id, out var v) ? v : (JsonElement?)null;
                var check = SurveyEngine.Validate(q, value, answers);
                if (!check.Ok) problems.Add(q.Id + " (" + q.RobotFills + "): " + check.Reason);
            }
            foreach (var key in sitting.Prefill.Keys.Where(k => !active.Any(q => q.Id == k && q.RobotFills != null)))
                problems.Add(key + " is not a robot-filled question");
            return problems;
        }
    }
}
