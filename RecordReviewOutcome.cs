using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Build item 10, the second half of one review job: after the review call the director completes the Action Center
    // task "record the review outcome"; the job resumes and this records it. The form's answers are checked by the
    // register's rules (agreed action, owner and due date for a follow-up, the director's sign-off on a retention case,
    // the checklist). If something is missing, problems is not empty and the job asks again with the problems shown.
    // Otherwise the register record is closed, the director's notes and the agreed next steps go on the review board
    // (Data Fabric ReviewNote), the board is redrawn, and the record's fields come back for the Data Fabric register.
    public class RecordReviewOutcome : CodedWorkflow
    {
        // ResetReviewCalls deletes these holds too.
        public const string TouchpointTitle = "Client touchpoint (hold): ";
        [Workflow]
        public (string problems, Dictionary<string, string> registerFields) Execute(Dictionary<string, string> taskFields, string formDataJson, string taskId = "")
        {
            ReviewJobs.UseHome(n => system.GetAsset(n, ReviewJobs.Folder));
            var form = Parse(formDataJson);
            string F(string key) => form.TryGetValue(key, out var v) ? v : "";
            string T(string key) => taskFields != null && taskFields.TryGetValue(key, out var v) ? v ?? "" : "";

            var reviewId = T("reviewId");
            if (!RegisterFile.Load().TryGetValue(reviewId, out var record))
                throw new InvalidOperationException("Review " + reviewId + " is not in the register (" + RegisterFile.Path + "); it was opened by PrepareAccountReview.");

            var rulesDone = Enumerable.Range(1, 6).Where(i => IsTrue(F("done" + i)) && T("todoRule" + i) != "").Select(i => T("todoRule" + i)).ToList();
            var problems = ReviewRegister.RecordOutcome(record, F("agreedAction"), F("owner").Trim(), F("dueDate").Trim(), rulesDone, F("signedOffBy").Trim(), F("directorNotes").Trim());
            if (problems.Count > 0)
            {
                var text = string.Join(" ", problems);
                Log(record.AccountId + ": the outcome is not complete yet: " + text, LogLevel.Warn);
                return (text, new Dictionary<string, string>());
            }
            RegisterFile.Save(record);

            // The review board: the director's words as they wrote them, and the agreed next steps (solid, not suggestions).
            var today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var quarter = T("quarter");
            var who = string.IsNullOrWhiteSpace(record.SignedOffBy) ? "Business unit director" : record.SignedOffBy;
            var notes = new List<BoardNote>();
            BoardNote Note(string column, string author, string text) => new BoardNote { Account = record.AccountId, Quarter = quarter, Column = column, Author = author, Text = text, Source = "Action Center", Created = today };
            foreach (var line in Lines(record.Note)) notes.Add(Note(BoardNote.Director, who, line));
            // The client follow-up plan (form v2, 17 Nov): the next touchpoint, the promises, the internal fixes and the
            // success check, each its own note under Next steps.
            var touch = F("touchType").Trim();
            notes.Add(Note(BoardNote.NextSteps, who, "Agreed: " + record.AgreedAction + (record.AgreedAction == "No action" ? "."
                : ". Next: " + (touch == "" ? "back to the client" : touch.ToLowerInvariant() + " with the client") + ", " + record.Owner + " by " + record.DueDate + ".")));
            foreach (var line in Lines(F("promises"))) notes.Add(Note(BoardNote.NextSteps, who, "Promise to the client: " + line));
            foreach (var line in Lines(F("fixes"))) notes.Add(Note(BoardNote.NextSteps, who, "Fix: " + line));
            foreach (var line in Lines(F("successCheck"))) notes.Add(Note(BoardNote.NextSteps, who, "It worked when: " + line));
            foreach (var line in Lines(F("nextSteps"))) notes.Add(Note(BoardNote.NextSteps, who, line)); // tasks created before form v2

            // The follow-up email, exactly as the director left it, when they ticked "send it".
            var followUp = F("followUpEmail").Trim();
            if (followUp != "" && IsTrue(F("sendFollowUp")))
            {
                var (_, gmail) = ReviewCalendar.Services(serviceContainer);
                var title = T("accountTitle");
                ReviewCalendar.SendHtml(gmail, ReviewCalendar.AccountManagerEmail, "After the review call: " + title, ReviewEmails.FollowUp(followUp));
                notes.Add(Note(BoardNote.NextSteps, who, "Follow-up email sent to the account manager."));
                Log(record.AccountId + ": follow-up email sent to the account manager.");
            }
            // The account manager's next client touchpoint as a 30-minute hold at 09:00 on the agreed date, in their calendar
            // (the robot's Google account is the account manager's in the demo). Not for email or "No action". A calendar
            // problem never stops the outcome: it is logged and the board says the hold is missing.
            if (record.AgreedAction != "No action" && touch != "" && !touch.Equals("Email", StringComparison.OrdinalIgnoreCase) &&
                DateTime.TryParseExact(record.DueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var due) && due.Date >= DateTime.Today)
            {
                try
                {
                    var (calendar, _) = ReviewCalendar.Services(serviceContainer);
                    var start = new DateTimeOffset(due.Year, due.Month, due.Day, 9, 0, 0, CallSlots.Jakarta);
                    var promised = Lines(F("promises")).ToList();
                    var item = new UiPath.GSuite.Activities.Api.CreateCalendarItem()
                        .WithTitle(TouchpointTitle + T("accountTitle"))
                        .WithStartDate(start).WithEndDate(start.AddMinutes(30)).WithTimezone(ReviewCalendar.Timezone)
                        .NewDescription(touch + " with the client, agreed in the review call. Owner: " + record.Owner + "."
                            + (promised.Count > 0 ? "\n\nWhat we promised:\n" + string.Join("\n", promised.Select(p => "- " + p)) : "")
                            + "\n\nA hold placed by the review robot; move it to a time that suits the client. Demo, synthetic data.");
                    calendar.CreateEvent(calendar.GetDefaultCalendar(), item);
                    notes.Add(Note(BoardNote.NextSteps, who, "Hold in the account manager's calendar: " + touch.ToLowerInvariant() + " with the client, " + start.ToString("ddd d MMM", CultureInfo.InvariantCulture) + "."));
                }
                catch (Exception ex) { Log(record.AccountId + ": touchpoint hold not created: " + ex.Message, LogLevel.Warn); }
            }
            var where = BoardStore.Add(notes, (path, args) => RunWorkflow(path, args));
            string board;
            try { board = ReviewBoardRun.Write("samples/account_risk/review_queue_demo.json", ReviewJobs.ResponsesDir, RunReviewBoard.NotesPath,
                "output/account_risk/boards", (path, args) => RunWorkflow(path, args), s => Log(s)); }
            catch (Exception ex) { board = "board not redrawn: " + ex.Message; }
            try { board += " " + DashboardRun.Write(s => Log(s)); }
            catch (Exception ex) { board += " Dashboard not refreshed: " + ex.Message; }

            var done = record.Checklist.Count(i => i.Done);
            Log(record.AccountId + ": outcome recorded: " + record.AgreedAction + "; checklist " + done + " of " + record.Checklist.Count + " done; " + notes.Count + " board note(s) to " + where + ". " + board);
            return ("", RegisterFile.Fields(record, T("reviewCall"), taskId));
        }

        // The task's data as Action Center returns it: a flat JSON object; booleans and numbers become "true" / "12".
        public static Dictionary<string, string> Parse(string json)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(json)) return result;
            using var doc = JsonDocument.Parse(json);
            foreach (var p in doc.RootElement.EnumerateObject())
                result[p.Name] = p.Value.ValueKind switch
                {
                    JsonValueKind.String => p.Value.GetString(),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    JsonValueKind.Null or JsonValueKind.Undefined => "",
                    _ => p.Value.GetRawText()
                };
            return result;
        }

        static bool IsTrue(string v) => v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1";

        static IEnumerable<string> Lines(string text) =>
            (text ?? "").Split('\n').Select(l => l.Trim().TrimStart('-', '*', '•').Trim()).Where(l => l.Length > 0);
    }
}
