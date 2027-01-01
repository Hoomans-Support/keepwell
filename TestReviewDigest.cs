using System;
using System.IO;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The director gets one email per review run: the digest is complete only when every queued account has an outcome,
    // it is offered for sending until it is marked sent (so a failed send is retried), never twice after that, and an
    // account outside the run (a complaint) is not collected. The email lists the calls with their links and the rest.
    public class TestReviewDigest : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            const string trigger = "Quarterly review TEST-Q9", quarter = "TEST-Q9";
            var file = PipelineSteps.Resolve(ReviewDigest.Dir + "/test-q9_quarterly-review-test-q9.json");
            if (File.Exists(file)) File.Delete(file);

            // GIVEN a run of three accounts
            ReviewDigest.Start(trigger, quarter, new[] { "ENT-1", "ENT-2", "ENT-3" });
            testing.VerifyExpression(ReviewDigest.Collects(trigger, quarter, "ENT-1") && !ReviewDigest.Collects(trigger, quarter, "ENT-9")
                && !ReviewDigest.Collects("Complaint SD-1", quarter, "ENT-1"), "Only the run's own accounts should be collected");

            // WHEN two outcomes come in, THEN nothing is sent yet
            var a = ReviewDigest.Add(trigger, quarter, new ReviewDigest.Entry { Account = "ENT-1", Company = "PT One", Kind = "call", Tier = "Retention case", Manager = "Dewi Lestari",
                Call = "Thu 19 Nov, 09:00", CallLink = "https://www.google.com/calendar/event?eid=abc", Brief = "x.pdf" });
            var b = ReviewDigest.Add(trigger, quarter, new ReviewDigest.Entry { Account = "ENT-2", Company = "PT Two", Kind = "noaction", Tier = "No action" });
            testing.VerifyExpression(a == null && b == null, "The digest should wait for every account");

            // WHEN the last one comes in, THEN the digest is offered, and again until it is marked sent, then never
            var c = ReviewDigest.Add(trigger, quarter, new ReviewDigest.Entry { Account = "ENT-3", Company = "PT Three", Kind = "person", Note = "Not in Arunika Accounts" });
            testing.VerifyExpression(c != null && c.Value.Entries.Count == 3 && c.Value.Entries[0].Kind == "call", "The complete digest should come back, calls first");
            var retry = ReviewDigest.Add(trigger, quarter, new ReviewDigest.Entry { Account = "ENT-3", Company = "PT Three", Kind = "person", Note = "Not in Arunika Accounts" });
            testing.VerifyExpression(retry != null, "Until it is marked sent, a retried job should get the digest again");
            ReviewDigest.MarkSent(trigger, quarter);
            testing.VerifyExpression(ReviewDigest.Add(trigger, quarter, new ReviewDigest.Entry { Account = "ENT-3", Kind = "person" }) == null && !ReviewDigest.Collects(trigger, quarter, "ENT-1"),
                "After it is sent, nothing more is collected (a later answer sends its own brief)");

            // AND the email lists the call with its link, and the others in a line each
            var html = ReviewEmails.Digest(trigger, c.Value.Entries);
            testing.VerifyExpression(html.Contains("PT One") && html.Contains("https://www.google.com/calendar/event?eid=abc") && html.Contains("Thu 19 Nov, 09:00"), "The call should be listed with its link");
            testing.VerifyExpression(html.Contains("A person takes 1:</b> PT Three: not in Arunika Accounts") && html.Contains("Nothing to do:</b> PT Two"), "The others should be summarised");
            testing.VerifyExpression(html.Contains("1 account needs a review call"), "The count should read naturally");
            File.Delete(file);
        }
    }
}
