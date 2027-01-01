using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace researchcopilot
{
    // Reads the response files saved by the survey's "Download responses" button and turns them into
    // one row per answer, shaped like the SurveyResponse entity in Data Fabric.
    public static class ResponseFiles
    {
        public const string Prefix = "survey-response-";
        public const string Pattern = Prefix + "*.json";
        const int MaxLength = 200;   // the entity's Text fields hold 200 characters

        // Empty means the user's Downloads folder, where the browser puts the file.
        public static string Dir(string inboxDir)
        {
            return string.IsNullOrWhiteSpace(inboxDir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
                : inboxDir;
        }

        // Columns match the entity fields. "file" is only used to archive the file after saving.
        public static DataTable Read(string inboxDir)
        {
            var table = new DataTable("SurveyAnswers");
            foreach (var name in new[] { "responseId", "surveyId", "questionId", "answer", "outcome", "file" })
                table.Columns.Add(name, typeof(string));

            var dir = Dir(inboxDir);
            if (!Directory.Exists(dir)) return table;

            foreach (var file in Directory.GetFiles(dir, Pattern).OrderBy(f => f, StringComparer.Ordinal))
            {
                JsonElement root;
                try { root = JsonDocument.Parse(File.ReadAllText(file)).RootElement; }
                catch (JsonException) { continue; }   // not one of ours: leave it alone

                if (!root.TryGetProperty("answers", out var answers) || answers.ValueKind != JsonValueKind.Object) continue;

                var stem = Path.GetFileNameWithoutExtension(file);
                var responseId = stem.Substring(Prefix.Length);
                var surveyId = Clip(Text(root, "survey"));
                var outcome = Clip(Text(root, "outcome"));

                foreach (var a in answers.EnumerateObject())
                    table.Rows.Add(responseId, surveyId, a.Name, Clip(AsText(a.Value)), outcome, Path.GetFileName(file));
            }
            return table;
        }

        // Moves the files that were saved out of the inbox so a rerun does not save them twice.
        public static int Archive(DataTable rows, string inboxDir)
        {
            var dir = Dir(inboxDir);
            var saved = Path.Combine(dir, "survey-responses-saved");
            Directory.CreateDirectory(saved);

            var moved = 0;
            foreach (var name in rows.Rows.Cast<DataRow>().Select(r => (string)r["file"]).Distinct())
            {
                var from = Path.Combine(dir, name);
                if (!File.Exists(from)) continue;
                File.Move(from, Path.Combine(saved, name), true);
                moved++;
            }
            return moved;
        }

        // Numbers stay numbers, a multi-choice list becomes "1,3", text stays text.
        static string AsText(JsonElement v)
        {
            switch (v.ValueKind)
            {
                case JsonValueKind.Array: return string.Join(",", v.EnumerateArray().Select(AsText));
                case JsonValueKind.String: return v.GetString();
                case JsonValueKind.Null: return "";
                default: return v.GetRawText();
            }
        }

        static string Text(JsonElement root, string name)
        {
            return root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
        }

        static string Clip(string s)
        {
            s = s ?? "";
            return s.Length > MaxLength ? s.Substring(0, MaxLength) : s;
        }
    }
}
