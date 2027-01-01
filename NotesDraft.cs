using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace researchcopilot
{
    // Idea 1 (18 Nov): GenAI drafts the outcome form from the director's call notes. The model only drafts; code checks
    // every field before it reaches the form, and the director edits and submits (submit = approval). Rules the code
    // enforces, whatever the model says:
    //  - the decision and the touchpoint must be one of the form's own options, else left empty;
    //  - "who goes back to the client" must be a name that appears in the notes or the account manager, else empty;
    //  - the date must be a real future date (yyyy-MM-dd), else empty;
    //  - "signed off by" is never drafted (signing is the director's act);
    //  - a brief item is ticked only by its number, and only if it exists;
    //  - no discount or price cut is drafted unless the notes mention one (the robot proposes no discounts);
    //  - the notes themselves are shown word for word in "Drafted from the call notes", never rewritten.
    // Nothing here touches the score.
    public static class NotesDraft
    {
        // The GenAI connection (UiPath GenAI Activities, 3e436c1f-…) is set on the activity in DraftWithGenAI.xaml.
        public static readonly string[] Decisions = { "Renew as is", "Renegotiate", "Escalate", "No action" };
        public static readonly string[] Touchpoints = { "Call", "Meeting", "Site visit", "Email" };

        public const string Instruction =
            "You turn a business unit director's free notes from a client review call into a draft follow-up plan. " +
            "Use only what the notes say. Do not invent people, dates, promises, prices or discounts. Leave a field as an empty string when the notes don't say. " +
            "Reply with one JSON object and nothing else.";

        public static string Prompt(string company, string manager, IList<string> checklist, string notes, DateTime today) =>
            "Client: " + company + "\nAccount manager: " + manager + "\nToday: " + today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) +
            "\nItems from the call brief (numbered):\n" + string.Join("\n", checklist.Select((c, i) => (i + 1) + ". " + c)) +
            "\n\nCall notes:\n\"\"\"\n" + notes + "\n\"\"\"\n\n" +
            "Return this JSON:\n{\n" +
            "  \"agreedAction\": one of " + string.Join(", ", Decisions.Select(d => "\"" + d + "\"")) + " or \"\",\n" +
            "  \"directorNotes\": a record of what was decided and why, one or two plain sentences (\"We agreed to ... because ...\"), not instructions to anyone,\n" +
            "  \"touchType\": one of " + string.Join(", ", Touchpoints.Select(d => "\"" + d + "\"")) + " or \"\",\n" +
            "  \"owner\": the full name of the person who goes back to the client, as written in the notes,\n" +
            "  \"dueDate\": by when, as yyyy-MM-dd (work out weekdays from today),\n" +
            "  \"promises\": what we promised the client, one per line,\n" +
            "  \"fixes\": internal fixes, one per line as \"what; who; by when\",\n" +
            "  \"successCheck\": how we'll know it worked, one line,\n" +
            "  \"covered\": numbers of the brief items the notes show were covered, e.g. [1,3],\n" +
            "  \"followUpEmail\": a short plain email from the director to " + manager + " confirming the plan, no subject line, signed \"Director\"\n}";

        // Checks the model's reply against the rules above. Returns the form's pre-fill (JSON, form keys) or null when the
        // reply is unusable. dropped lists what was removed and why (logged, and shown to the director in fromNotes).
        public static string Check(string reply, string notes, string manager, int checklistCount, DateTime today, out List<string> dropped)
        {
            dropped = new List<string>();
            var json = ExtractJson(reply);
            if (json == null) { dropped.Add("the draft was not readable"); return null; }
            string S(string key) => (json[key]?.Type == JTokenType.Array ? string.Join("\n", json[key].Select(t => t.ToString())) : (string)json[key] ?? "").Trim();
            var notesLower = (notes ?? "").ToLowerInvariant();
            var outp = new JObject();

            var action = Decisions.FirstOrDefault(d => string.Equals(d, S("agreedAction"), StringComparison.OrdinalIgnoreCase)) ?? "";
            if (action == "" && S("agreedAction") != "") dropped.Add("decision \"" + S("agreedAction") + "\" is not one of the form's options");
            outp["agreedAction"] = action;

            var touch = Touchpoints.FirstOrDefault(d => string.Equals(d, S("touchType"), StringComparison.OrdinalIgnoreCase)) ?? "";
            outp["touchType"] = touch;

            var owner = S("owner");
            if (owner != "" && !string.Equals(owner, manager, StringComparison.OrdinalIgnoreCase) && !notesLower.Contains(owner.ToLowerInvariant()))
            { dropped.Add("owner \"" + owner + "\" is not named in the notes"); owner = ""; }
            outp["owner"] = owner;

            var due = S("dueDate");
            if (due != "" && !(DateTime.TryParseExact(due, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Date >= today.Date && d.Date <= today.Date.AddYears(1)))
            { dropped.Add("date \"" + due + "\" is not a real date in the coming year"); due = ""; }
            outp["dueDate"] = due;

            foreach (var key in new[] { "directorNotes", "promises", "fixes", "successCheck", "followUpEmail" })
            {
                var v = Cut(S(key), key == "followUpEmail" ? 2000 : 1000);
                if (Regex.IsMatch(v, @"\b(discount|price cut|potongan|diskon)\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(notesLower, @"\b(discount|price cut|potongan|diskon)\b"))
                { dropped.Add(key + " mentioned a discount the notes don't"); v = ""; }
                outp[key] = v;
            }
            outp["signedOffBy"] = ""; // never drafted

            var covered = (json["covered"] as JArray)?.Select(t => (int?)t.ToObject<int?>()).Where(n => n != null).Select(n => n.Value).Distinct().ToList() ?? new List<int>();
            for (var i = 1; i <= 6; i++) outp["done" + i] = covered.Contains(i) && i <= checklistCount;
            outp["sendFollowUp"] = outp["followUpEmail"].ToString() != "";
            return JsonConvert.SerializeObject(outp);
        }

        // The read-only "Drafted from the call notes" box: the notes word for word, then what the check left out.
        public static string FromNotesBox(string notes, IList<string> dropped) =>
            "Your notes, word for word:\n" + notes.Trim() +
            (dropped != null && dropped.Count > 0 ? "\n\nLeft out of the draft: " + string.Join("; ", dropped) + "." : "");

        static JObject ExtractJson(string reply)
        {
            if (string.IsNullOrWhiteSpace(reply)) return null;
            var start = reply.IndexOf('{'); var end = reply.LastIndexOf('}');
            if (start < 0 || end <= start) return null;
            try { return JObject.Parse(reply.Substring(start, end - start + 1)); } catch (JsonException) { return null; }
        }

        static string Cut(string s, int max) => s.Length <= max ? s : s.Substring(0, max - 1) + "…";

        // One chat completion through the UiPath GenAI Activities connection (AI Trust Layer; uses AI units), via
        // DraftWithGenAI.xaml (Content Generation). The coded connector call (ConnectorConnection.ExecuteAsync) cannot send
        // this multipart endpoint's request ("body is empty", six shapes tried 18 Nov), so the activity does it.
        // run: (path, args) => RunWorkflow(path, args) from the calling workflow.
        public static string Ask(Func<string, Dictionary<string, object>, IDictionary<string, object>> run, string instruction, string prompt)
        {
            var result = run("DraftWithGenAI.xaml", new Dictionary<string, object> { ["in_Prompt"] = prompt, ["in_Instruction"] = instruction });
            return result != null && result.TryGetValue("out_Text", out var text) ? text?.ToString() ?? "" : "";
        }
    }
}
