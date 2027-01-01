using System.Collections.Generic;
using System.IO;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // A complaint logged in Arunika Tickets is judged against the last review: the account goes into the review queue
    // only if the playbook says it changes something (a new scored rule, or a higher tier). Otherwise it is recorded and
    // the account manager is not asked. The queue never gets the same complaint twice, and the review run can take it.
    public class TestComplaintWatch : CodedWorkflow
    {
        const string Data = "samples/account_risk/mock_systems.json";

        [TestCase]
        public void Execute()
        {
            var last = DemoBriefs.Build("samples/account_risk/review_queue_demo.json", "samples/account_risk/responses").ToDictionary(i => i.Result.AccountId);
            var asOf = MockSystemsData.AsOf(Data);

            // GIVEN a new complaint SD-58752 logged today for ENT-2051 (2 complaints in 3 months before, 1 open; Check-in call, 40)
            var d51 = ComplaintWatch.Decide(last["ENT-2051"], WithNew("ENT-2051", asOf), asOf, "SD-58752");
            Log(d51.Reason);
            // THEN its 3rd complaint fires R3: still a check-in call, but 40 -> 55 points, so a review is queued
            testing.VerifyExpression(d51.NeedsReview && string.Join(",", d51.NewRules) == "R3" && d51.After.Points == 55 && d51.After.Tier == "Check-in call",
                "ENT-2051 should be queued for R3 (40 -> 55, check-in); got " + d51.Reason);

            // AND a 5th complaint for ENT-2041 (R3 and R4 already fired) changes nothing: recorded, nobody asked
            var d41 = ComplaintWatch.Decide(last["ENT-2041"], WithNew("ENT-2041", asOf), asOf, "SD-58752");
            Log(d41.Reason);
            testing.VerifyExpression(!d41.NeedsReview && d41.Reason.StartsWith("SD-58752: recorded."), "ENT-2041 should only be recorded; got " + d41.Reason);

            // AND the first complaint for a quiet account (ENT-2042) fires R4: queued even though it stays No action
            var d42 = ComplaintWatch.Decide(last["ENT-2042"], WithNew("ENT-2042", asOf), asOf, "SD-58753");
            Log(d42.Reason);
            testing.VerifyExpression(d42.NeedsReview && d42.NewRules.Contains("R4") && d42.After.Tier == "No action", "ENT-2042 should be queued for R4; got " + d42.Reason);

            // AND an account already with a person (ENT-2048) is not re-scored
            var d48 = ComplaintWatch.Decide(last["ENT-2048"], WithNew("ENT-2048", asOf), asOf, "SD-58754");
            testing.VerifyExpression(!d48.NeedsReview && d48.Reason.Contains("already with a person"), "ENT-2048: " + d48.Reason);

            // AND the queue takes a complaint once, and the review run reads it like the quarterly queue
            var queue = "output/_test/review_queue.json";
            if (File.Exists(PipelineSteps.Resolve(queue))) File.Delete(PipelineSteps.Resolve(queue));
            var first = ComplaintWatch.Enqueue(queue, "2026-Q4", "ENT-2051", "Complaint SD-58752", d51.Reason, "2026-11-20 10:00");
            var again = ComplaintWatch.Enqueue(queue, "2026-Q4", "ENT-2051", "Complaint SD-58752", d51.Reason, "2026-11-20 10:05");
            testing.VerifyExpression(first && !again, "The same complaint should be queued once");
            var run = DemoBriefs.Build(queue, "samples/account_risk/responses");
            testing.VerifyExpression(run.Count == 1 && run[0].Result.AccountId == "ENT-2051" && run[0].Trigger == "Complaint SD-58752",
                "The review run should take the queued complaint: " + string.Join("; ", run.Select(r => r.Result.AccountId + " " + r.Trigger)));

            // AND handled complaints are remembered, and Arunika Tickets dates are read back as dates
            var seen = "output/_test/complaints_seen.json";
            if (File.Exists(PipelineSteps.Resolve(seen))) File.Delete(PipelineSteps.Resolve(seen));
            ComplaintWatch.MarkSeen(seen, new[] { "SD-58752" });
            ComplaintWatch.MarkSeen(seen, new[] { "SD-58753" });
            var s = ComplaintWatch.Seen(seen);
            testing.VerifyExpression(s.Contains("SD-58752") && s.Contains("SD-58753") && s.Count == 2, "Both tickets should be remembered");
            testing.VerifyExpression(ComplaintWatch.IsoDate("3 Sep 2026") == "2026-09-03" && ComplaintWatch.IsoDate("20 Nov 2026") == "2026-11-20" && ComplaintWatch.IsoDate("") == "",
                "Dates as Arunika Tickets shows them should read back");
        }

        // The account's tickets as Arunika Tickets would show them after a new open complaint today.
        static List<ServiceTicket> WithNew(string account, string asOf)
        {
            var t = MockSystemsData.Tickets(Data, account);
            t.Add(new ServiceTicket { Id = "SD-58752", Opened = asOf, Category = "Complaint", Subject = "Logged in the demo", Status = "Open" });
            return t;
        }
    }
}
