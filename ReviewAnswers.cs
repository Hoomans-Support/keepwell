using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace researchcopilot
{
    // A response file as the questionnaire page saves it ("Download responses").
    public class SavedResponse
    {
        public string File { get; set; }
        public string Survey { get; set; }
        public string SubmittedAt { get; set; }
        public string Outcome { get; set; }
        public string Account { get; set; }
        public string Team { get; set; }
        public string Respondent { get; set; }
        public List<string> Path { get; set; } = new List<string>();
        public Dictionary<string, JsonElement> Answers { get; set; } = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
    }

    // A context answer that feeds no rule (A5 "has the renewal conversation started?"), as the option the person chose.
    public class ContextAnswer
    {
        public string Question { get; set; }
        public string Text { get; set; }
        public string Answer { get; set; }
    }

    // What one response gives the scorer: playbook signal values, the free-text notes word for word, the context answers,
    // and anything that stops the answers from being used.
    public class MappedAnswers
    {
        public string Account { get; set; }
        public string Respondent { get; set; }
        public Dictionary<string, string> Signals { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<AmNote> Notes { get; set; } = new List<AmNote>();
        public List<ContextAnswer> Context { get; set; } = new List<ContextAnswer>();
        public List<string> Problems { get; set; } = new List<string>();
        // L2 on a lapsed contract: the account manager has done nothing about the renewal yet (starts the follow-up).
        public bool NothingYet { get; set; }
    }

    // Turns the account manager's saved answers into the playbook's signal values, through the questionnaire's [SIGNAL]
    // tags: for a choice signal, option n is the signal's nth allowed value; a number is taken as it is. The robot
    // never guesses: an answer it cannot map is named as a problem, and a response with problems is not scored.
    public static class ReviewAnswers
    {
        // The questionnaire's L2 ("What have you done about the renewal so far?"), code 5 "Nothing yet": its note says
        // this code starts the robot's follow-up (a call hold, a reminder after 3 days, the director after a week).
        public const string ActionsQuestion = "L2";
        public const int NothingYetCode = 5;

        public static SavedResponse Load(string path)
        {
            var full = PipelineSteps.Resolve(path);
            using var doc = JsonDocument.Parse(File.ReadAllText(full));
            var root = doc.RootElement;
            var r = new SavedResponse
            {
                File = full, Survey = Str(root, "survey"), SubmittedAt = Str(root, "submittedAt"), Outcome = Str(root, "outcome"),
                Account = Str(root, "account"), Team = Str(root, "team"), Respondent = Str(root, "respondent")
            };
            if (root.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.Array)
                r.Path = p.EnumerateArray().Select(x => x.GetString()).ToList();
            if (root.TryGetProperty("answers", out var a) && a.ValueKind == JsonValueKind.Object)
                foreach (var kv in a.EnumerateObject()) r.Answers[kv.Name] = kv.Value.Clone();
            return r;
        }

        // The latest finished response from this team for this account in a folder, or null.
        public static SavedResponse Latest(string folder, string accountId, string team)
        {
            var dir = PipelineSteps.Resolve(folder);
            if (!Directory.Exists(dir)) return null;
            return Directory.GetFiles(dir, ResponseFiles.Pattern)
                .Select(f => { try { return Load(f); } catch (JsonException) { return null; } })
                .Where(r => r != null && string.Equals(r.Account, accountId, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(r.Team, team, StringComparison.OrdinalIgnoreCase) && r.Outcome == "COMPLETE")
                .OrderByDescending(r => r.SubmittedAt, StringComparer.Ordinal).FirstOrDefault();
        }

        public static MappedAnswers Map(SurveySpec spec, Playbook book, SavedResponse response, string expectedAccount = null)
        {
            var m = new MappedAnswers { Account = response.Account, Respondent = response.Respondent };
            if (response.Outcome != "COMPLETE")
                m.Problems.Add("The response was not finished (outcome: " + (response.Outcome ?? "none") + ").");
            if (expectedAccount != null && !string.Equals(response.Account, expectedAccount, StringComparison.OrdinalIgnoreCase))
                m.Problems.Add("The response is for " + (response.Account ?? "no account") + ", not " + expectedAccount + ".");

            foreach (var kv in response.Answers)
            {
                var q = spec.Questions.FirstOrDefault(x => x.Id.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
                if (q == null) { m.Problems.Add(kv.Key + " is not a question in the questionnaire."); continue; }
                var value = kv.Value;
                if (value.ValueKind == JsonValueKind.Null || (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()))) continue;

                // Another team's question in this team's response: the page never allows it, so the file was changed.
                if (q.RobotFills == null && q.Team != null && response.Team != null && !q.Team.Equals(response.Team, StringComparison.OrdinalIgnoreCase))
                {
                    m.Problems.Add(q.Id + " belongs to the " + q.Team.ToLowerInvariant() + " team, not " + response.Team.ToLowerInvariant() + ".");
                    continue;
                }

                if (q.Signal != null)
                {
                    var signal = book.Signals.FirstOrDefault(s => s.Name.Equals(q.Signal, StringComparison.OrdinalIgnoreCase));
                    if (signal == null) { m.Problems.Add(q.Id + " feeds " + q.Signal + ", which is not on the playbook's Signals sheet."); continue; }
                    if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var n) || double.IsNaN(n) || double.IsInfinity(n))
                    { m.Problems.Add(q.Id + " (" + signal.Name + ") is '" + value.ToString() + "', not a number. A person must check this account."); continue; }
                    if (signal.Type == "choice")
                    {
                        if (q.Options.Count != signal.Allowed.Count)
                            m.Problems.Add(q.Id + " has " + q.Options.Count + " options but " + signal.Name + " allows " + signal.Allowed.Count
                                + " values (" + string.Join(", ", signal.Allowed) + "). The questionnaire and the playbook disagree.");
                        else if (n != Math.Floor(n) || n < 1 || n > signal.Allowed.Count)
                            m.Problems.Add(q.Id + " (" + signal.Name + ") is option " + n.ToString(CultureInfo.InvariantCulture) + ", but there are only " + q.Options.Count + ".");
                        else m.Signals[signal.Name] = signal.Allowed[(int)n - 1];
                    }
                    else m.Signals[signal.Name] = n.ToString(CultureInfo.InvariantCulture);
                    continue;
                }

                if (q.RobotFills != null) continue; // robot-filled, feeds no signal (segment, technical visit): routing only
                if (q.Type == "OPEN" && value.ValueKind == JsonValueKind.String)
                    m.Notes.Add(new AmNote { Question = q.Id, Label = q.Text, Text = value.GetString() });
                else if (q.Type == "SINGLE" && value.TryGetDouble(out var opt) && opt >= 1 && opt <= q.Options.Count && opt == Math.Floor(opt))
                    m.Context.Add(new ContextAnswer { Question = q.Id, Text = q.Text, Answer = q.Options[(int)opt - 1] });
                else if (q.Type == "MULTI" && value.ValueKind == JsonValueKind.Array)
                {
                    var picks = value.EnumerateArray().Where(x => x.TryGetDouble(out var c) && c >= 1 && c <= q.Options.Count && c == Math.Floor(c)).Select(x => (int)x.GetDouble()).ToList();
                    if (picks.Count > 0) m.Context.Add(new ContextAnswer { Question = q.Id, Text = q.Text, Answer = string.Join("; ", picks.Select(c => q.Options[c - 1])) });
                    if (q.Id.Equals(ActionsQuestion, StringComparison.OrdinalIgnoreCase) && picks.Contains(NothingYetCode)) m.NothingYet = true;
                }
            }

            // The note asked about the complaints first, then the note for the director, in questionnaire order.
            var order = spec.Questions.Select(q => q.Id).ToList();
            m.Notes = m.Notes.OrderBy(n => order.IndexOf(n.Question)).ToList();
            m.Context = m.Context.OrderBy(c => order.IndexOf(c.Question)).ToList();
            return m;
        }

        static string Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }
}
