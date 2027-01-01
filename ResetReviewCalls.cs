using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Rehearsal reset, calendar part (MANUAL section 7): deletes the events the review robot created in its own calendar,
    // and only those: "Retention review: <company> (ENT-xxxx)" calls and "Renewal call: <company> (ENT-xxxx)" holds. The
    // robot organised them, so deleting them from its calendar removes them from the director's calendar too. Anything
    // else in the calendar is left alone. Run with delete:=false first to see the list.
    public class ResetReviewCalls : CodedWorkflow
    {
        static readonly Regex RobotTitle = new Regex(@"^(Retention review|Renewal call|Client touchpoint \(hold\)): .+\(ENT-\d+\)\s*$");

        [Workflow]
        public string Execute(bool delete = false)
        {
            var (calendar, _) = ReviewCalendar.Services(serviceContainer);
            var own = calendar.GetDefaultCalendar();
            var from = DateTimeOffset.Now.AddDays(-30);
            var found = calendar.GetEvents(from, from.AddDays(90), own, 250, ReviewCalendar.Timezone, null)
                .Where(e => e.Item != null && RobotTitle.IsMatch(e.Item.Summary ?? "")).ToList();
            var lines = new List<string>();
            foreach (var e in found)
            {
                var what = e.Item.Summary + " at " + e.Item.StartDateTime.ToString("ddd d MMM HH:mm");
                if (delete) { calendar.DeleteEvent(e); lines.Add("Deleted " + what); }
                else lines.Add("Would delete " + what);
            }
            var result = found.Count == 0 ? "No robot review events in the calendar." : string.Join("\n", lines);
            Log(result);
            return result;
        }
    }
}
