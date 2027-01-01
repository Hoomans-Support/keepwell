using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Draws the review board for every account that needs a call: the robot's notes (from the systems and the
    // playbook), the account manager's notes (from the questionnaire, one per line), and every note people added
    // (notesPath: the shared note list; a file until the Data Fabric entity exists). Writes
    // output/account_risk/boards/ENT-xxxx_board.html.
    public class RunReviewBoard : CodedWorkflow
    {
        public const string NotesPath = "output/account_risk/board_notes.json";

        [Workflow]
        public string Execute(
            string queuePath = "samples/account_risk/review_queue_demo.json",
            string responsesDir = "samples/account_risk/responses",
            string notesPath = "output/account_risk/board_notes.json",
            string outputDir = "output/account_risk/boards")
        {
            queuePath = string.IsNullOrEmpty(queuePath) ? "samples/account_risk/review_queue_demo.json" : queuePath;
            responsesDir = string.IsNullOrEmpty(responsesDir) ? "samples/account_risk/responses" : responsesDir;
            notesPath = string.IsNullOrEmpty(notesPath) ? NotesPath : notesPath;
            outputDir = string.IsNullOrEmpty(outputDir) ? "output/account_risk/boards" : outputDir;

            return ReviewBoardRun.Write(queuePath, responsesDir, notesPath, outputDir,
                (path, args) => RunWorkflow(path, args), s => Log(s));
        }

        // The shared note list people add to (director notes, agreed next steps). Missing file = no notes yet.
        public static List<BoardNote> LoadNotes(string path)
        {
            var full = PipelineSteps.Resolve(path);
            if (!File.Exists(full)) return new List<BoardNote>();
            return JsonSerializer.Deserialize<List<BoardNote>>(File.ReadAllText(full), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<BoardNote>();
        }
    }

    // Shared renderer so another coded workflow can refresh boards without depending on a generated workflow wrapper.
    public static class ReviewBoardRun
    {
        public static string Write(string queuePath, string responsesDir, string notesPath, string outputDir,
            BoardStore.WorkflowRunner run, Action<string> log)
        {
            var systems = File.Exists(PipelineSteps.Resolve(SystemsReading.Path)) ? SystemsReading.Path : DemoBriefs.SystemsData;
            var quarter = JsonDocument.Parse(File.ReadAllText(PipelineSteps.Resolve(queuePath))).RootElement.GetProperty("quarter").GetString();
            var (people, from) = notesPath == RunReviewBoard.NotesPath ? BoardStore.Load(run) : (RunReviewBoard.LoadNotes(notesPath), notesPath);
            log("People's notes from " + from + ": " + people.Count + ".");
            var dir = PipelineSteps.Resolve(outputDir);
            Directory.CreateDirectory(dir);
            var lines = new List<string>();
            foreach (var b in DemoBriefs.Build(queuePath, responsesDir, systemsPath: systems))
            {
                var r = b.Result;
                if (r.Status != RiskResult.Scored || r.Tier == b.Book.Tiers.Last().Name) continue;
                var notes = ReviewBoard.RobotNotes(b, quarter).Concat(ReviewBoard.AccountManagerNotes(b, quarter)).Concat(people).ToList();
                var path = Path.Combine(dir, r.AccountId + "_board.html");
                File.WriteAllText(path, ReviewBoard.Html(b, notes));
                lines.Add(r.AccountId + ": board with " + notes.Count(n => n.Account == r.AccountId) + " notes -> " + path);
            }
            foreach (var line in lines) log(line);
            return lines.Count + " boards written to " + outputDir + ".";
        }
    }
}
