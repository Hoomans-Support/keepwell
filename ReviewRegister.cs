using System;
using System.Collections.Generic;
using System.Linq;

namespace researchcopilot
{
    public class ChecklistItem
    {
        public string Rule { get; set; }
        public string Text { get; set; }
        public bool Done { get; set; }
    }

    // One review of one account, from the moment the robot prepares it to the outcome agreed in the review call.
    // Stored in the register (a Data Fabric entity), and fed to the Excel review workbook, the CRM write-back and the dashboard.
    public class ReviewRecord
    {
        public const string NoActionNeeded = "No action needed", WaitingForCall = "Waiting for the review call", OutcomeRecorded = "Outcome recorded";
        public static readonly string[] Actions = { "Renew as is", "Renegotiate", "Escalate", "No action" };

        public string ReviewId { get; set; }
        public string AccountId { get; set; }
        public string Name { get; set; }
        public string Manager { get; set; }
        public string ReviewedOn { get; set; }
        // "Quarterly review 2026-Q4" or "Complaint SD-58751".
        public string Trigger { get; set; }
        public string Tier { get; set; }
        public int Points { get; set; }
        public string Change { get; set; }
        public List<string> RulesFired { get; set; } = new List<string>();
        public List<ChecklistItem> Checklist { get; set; } = new List<ChecklistItem>();
        public string Status { get; set; }
        // Filled after the call (the Action Center "record the review outcome" task).
        public string AgreedAction { get; set; }
        public string Owner { get; set; }
        public string DueDate { get; set; }
        public string SignedOffBy { get; set; }
        public string Note { get; set; }
    }

    public static class ReviewRegister
    {
        // The record as the robot opens it: the checklist comes from the fired rules' "To do", discussion points included.
        public static ReviewRecord Open(RiskResult result, ReviewChange change, string trigger, string reviewedOn, string tierWithoutCall = "No action")
        {
            var record = new ReviewRecord
            {
                ReviewId = result.AccountId + "-" + reviewedOn + "-" + new string((trigger ?? "").Where(char.IsLetterOrDigit).ToArray()),
                AccountId = result.AccountId, Name = result.Name, Manager = result.Manager, ReviewedOn = reviewedOn, Trigger = trigger,
                Tier = result.Tier, Points = result.Points, Change = change?.Summary ?? "",
                RulesFired = result.Hits.Select(h => h.Rule).ToList(),
                Checklist = result.Hits.Where(h => !string.IsNullOrEmpty(h.ToDo)).Select(h => new ChecklistItem { Rule = h.Rule, Text = h.ToDo }).ToList()
            };
            // A tier that needs no call is closed at once; everything else (including "Needs human") waits for people.
            record.Status = result.Tier.Equals(tierWithoutCall, StringComparison.OrdinalIgnoreCase) ? ReviewRecord.NoActionNeeded : ReviewRecord.WaitingForCall;
            return record;
        }

        // What the Action Center form submits after the call. Returns the problems; the record is only updated when there are none.
        // Only the tier with a director's call (signOffTier, the top tier) needs the business unit director's sign-off;
        // a check-in call is between the account manager and the client, so the account manager records it.
        public static List<string> RecordOutcome(ReviewRecord record, string agreedAction, string owner, string dueDate, IEnumerable<string> rulesDone,
            string signedOffBy, string note = null, string signOffTier = "Retention case")
        {
            var problems = new List<string>();
            if (record.Status != ReviewRecord.WaitingForCall) problems.Add("This review is not waiting for a call (status: " + record.Status + ").");
            if (!ReviewRecord.Actions.Contains(agreedAction ?? "")) problems.Add("Choose what you agreed on the call: " + string.Join(", ", ReviewRecord.Actions) + ".");
            var followUp = agreedAction != null && agreedAction != "No action";
            if (followUp && string.IsNullOrWhiteSpace(owner)) problems.Add("Say who owns the next step for '" + agreedAction + "'.");
            if (followUp && !DateTime.TryParse(dueDate ?? "", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _))
                problems.Add("Give a due date for '" + agreedAction + "', as year-month-day (for example 2026-12-15).");
            if (string.IsNullOrWhiteSpace(signedOffBy) && string.Equals(record.Tier, signOffTier, StringComparison.OrdinalIgnoreCase))
                problems.Add("Add your name under Signed off by: a " + signOffTier.ToLowerInvariant() + " needs the business unit director's sign-off.");
            var done = new HashSet<string>(rulesDone ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (var unknown in done.Where(r => record.Checklist.All(c => !c.Rule.Equals(r, StringComparison.OrdinalIgnoreCase))))
                problems.Add("Checklist has no item for " + unknown + ".");
            if (problems.Count > 0) return problems;

            foreach (var item in record.Checklist) item.Done = done.Contains(item.Rule);
            record.AgreedAction = agreedAction; record.Owner = owner; record.DueDate = dueDate; record.SignedOffBy = signedOffBy; record.Note = note;
            record.Status = ReviewRecord.OutcomeRecorded;
            return problems;
        }
    }
}
