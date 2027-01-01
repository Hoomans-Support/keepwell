using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace researchcopilot
{
    // The review board's shared note list: the Data Fabric entity ReviewNote (created 14 Nov), so the robot, the account
    // manager's tools and the director's Action Center form all add to one place. It is read and written by the Data Service
    // activities in ReviewNotes.xaml (Query / Create Multiple Entity Records), which the calling workflow runs for us.
    // A local copy (output/account_risk/board_notes.json) is always written too, and is read when Data Fabric cannot be
    // reached, so the board still draws offline.
    public static class BoardStore
    {
        public const string EntityId = "3d78dc56-31e0-f111-91f2-000d3ab0541e"; // Data Fabric entity "ReviewNote"
        public const string LocalPath = "output/account_risk/board_notes.json";
        public const string Workflow = "ReviewNotes.xaml";

        // How a coded workflow runs ReviewNotes.xaml: pass (path, args) => RunWorkflow(path, args).
        public delegate IDictionary<string, object> WorkflowRunner(string path, IDictionary<string, object> args);

        // Every note people and the follow-up added: from Data Fabric if it answers, else the local copy. Says which.
        public static (List<BoardNote> Notes, string From) Load(WorkflowRunner run)
        {
            try
            {
                var json = (string)run(Workflow, new Dictionary<string, object> { ["in_NotesJson"] = "" })["out_NotesJson"];
                var notes = JsonDocument.Parse(json).RootElement.EnumerateArray().Select(FromRecord).Where(n => n.Account != null).ToList();
                return (notes, "Data Fabric (ReviewNote)");
            }
            catch (Exception) { return (RunReviewBoard.LoadNotes(LocalPath), LocalPath + " (Data Fabric not reachable)"); }
        }

        // Adds notes to Data Fabric and the local copy. Returns where they went.
        public static string Add(List<BoardNote> notes, WorkflowRunner run)
        {
            if (notes.Count == 0) return "nothing to add";
            var local = RunReviewBoard.LoadNotes(LocalPath);
            local.AddRange(notes);
            PipelineSteps.Write(LocalPath, local);
            try
            {
                var added = (string)run(Workflow, new Dictionary<string, object> { ["in_NotesJson"] = JsonSerializer.Serialize(notes.Select(ToRecord)) })["out_NotesJson"];
                return added == notes.Count.ToString() ? "Data Fabric and " + LocalPath : LocalPath + " only (Data Fabric added " + added + " of " + notes.Count + ")";
            }
            catch (Exception ex) { return LocalPath + " only (Data Fabric not reachable: " + ex.Message + ")"; }
        }

        public static Dictionary<string, object> ToRecord(BoardNote n) => new Dictionary<string, object>
        {
            ["account"] = n.Account, ["quarter"] = n.Quarter ?? "", ["boardColumn"] = n.Column, ["author"] = n.Author ?? "",
            ["text"] = n.Text, ["source"] = n.Source ?? "", ["created"] = n.Created ?? "", ["suggested"] = n.Suggested
        };

        public static BoardNote FromRecord(JsonElement r)
        {
            // Data Fabric writes the field names capitalised ("Account", "BoardColumn") when it reads them back.
            JsonElement? P(string k) { foreach (var p in r.EnumerateObject()) if (p.Name.Equals(k, StringComparison.OrdinalIgnoreCase)) return p.Value; return null; }
            string S(string k) => P(k) is JsonElement v && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            return new BoardNote
            {
                Account = S("account"), Quarter = S("quarter"), Column = S("boardColumn"), Author = S("author"), Text = S("text"),
                Source = S("source"), Created = S("created"),
                Suggested = P("suggested") is JsonElement b && b.ValueKind == JsonValueKind.True
            };
        }
    }
}
