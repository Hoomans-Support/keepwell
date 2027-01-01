using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The robot prepares the review call; people decide in it. Every fired rule gives the account manager a checklist
    // item in the account's own numbers. A 0-point rule is a discussion point: it shows up for the call but never
    // changes the tier. The robot proposes no discount; the brief only quotes the manager's authority for reference.
    public class TestChecklistAndDiscussionPoints : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var book = AccountRisk.LoadPlaybook("samples/account_risk/playbook.xlsx");
            testing.VerifyExpression(book.Flags.Count == 0, "The playbook should have no problems: " + string.Join(" ", book.Flags));
            testing.VerifyExpression(book.Rules.All(r => !string.IsNullOrEmpty(r.ToDo)), "Every rule should have a 'To do'");

            // GIVEN ENT-2045 (from Arunika Tickets: 3 complaints in 3 months, all 3 resolved in 12 days on average,
            // one of them the Bandung Wi-Fi outage) and an account manager who rates the damage 5 out of 5
            var calm = Account("146", "3", "0");
            calm.Signals["complaints_resolved_3m"] = "3";
            calm.Signals["avg_days_to_resolve"] = "12";
            var rated = Account("146", "3", "0");
            foreach (var kv in calm.Signals) rated.Signals[kv.Key] = kv.Value;
            rated.Signals["am_complaint_experience"] = "5";

            // WHEN both are scored
            var without = AccountRisk.Score(book, calm);
            var with = AccountRisk.Score(book, rated);
            foreach (var h in with.Hits) Log(h.Rule + (h.IsDiscussion ? " (discuss)" : " +" + h.Points) + ": " + h.Insight + " | To do: " + h.ToDo);

            // THEN R10 is a discussion point that names the contrast, in the account's numbers...
            var r10 = with.Hits.SingleOrDefault(h => h.Rule == "R10");
            testing.VerifyExpression(r10 != null && r10.IsDiscussion && r10.Points == 0, "R10 should fire as a 0-point discussion point");
            testing.VerifyExpression(r10 != null && r10.Insight.Contains("5 out of 5") && r10.Insight.Contains("3 of 3 resolved in 12 days"),
                "R10 should contrast the rating with the Arunika Tickets record; got: " + r10?.Insight);
            testing.VerifyExpression(r10 != null && r10.ToDo == "Ask the client how the complaints affected their business.", "R10's to-do was: " + r10?.ToDo);
            // ...and it never changes the points or the tier
            testing.VerifyExpression(with.Points == without.Points && with.Tier == without.Tier,
                "A discussion point must not move the score: " + without.Points + "/" + without.Tier + " vs " + with.Points + "/" + with.Tier);

            // AND every fired rule gives a checklist item, with placeholders filled...
            var open = AccountRisk.Score(book, Account("-10", "4", "2"));
            testing.VerifyExpression(open.Hits.Where(h => h.Rule != "R1" && h.Rule != "R2").All(h => !string.IsNullOrEmpty(h.ToDo) && !h.ToDo.Contains("{")),
                "Every fired rule should give a filled-in to-do");
            Expect(open, "R4", "Before the call: get every open complaint (2) closed, or a fix date for each.");
            Expect(open, "R11", "Agree a date to sign a new contract: the old one ran out 10 days ago.");
            // ...except that a lapsed contract gives one contract item, not three: R11 replaces R1's and R2's (their points still count)
            testing.VerifyExpression(open.Hits.Where(h => h.Rule == "R1" || h.Rule == "R2").All(h => h.ToDo == "") && open.Hits.Count(h => h.Rule == "R1" || h.Rule == "R2") == 2,
                "On a lapsed contract R1 and R2 should still fire but leave their to-do to R11");
            testing.VerifyExpression(open.Points >= 35, "R1 and R2 should still add their points on a lapsed contract; got " + open.Points);
            var soon = AccountRisk.Score(book, Account("20", "0", "0"));
            testing.VerifyExpression(soon.Hits.Where(h => h.Rule == "R1" || h.Rule == "R2").All(h => h.ToDo != ""), "A contract ending in 20 days (not lapsed) keeps R1's and R2's to-dos");

            // AND a lapsed contract and an unsure competitor answer are discussion points, not points
            var r11 = open.Hits.SingleOrDefault(h => h.Rule == "R11");
            testing.VerifyExpression(r11 != null && r11.IsDiscussion, "R11 should fire at 0 points for a lapsed contract");
            var unsure = Account("200", "0", "0"); unsure.Signals["am_competitor_active"] = "not_sure";
            var us = AccountRisk.Score(book, unsure);
            testing.VerifyExpression(us.Hits.Any(h => h.Rule == "R12" && h.IsDiscussion) && us.Points == 0 && us.Tier == "No action",
                "'Not sure' about a competitor should be a discussion point that moves nothing; got " + us.Points + " / " + us.Tier);

            // AND when Arunika Tickets had no value for a placeholder, the advice falls back to the rule's Why, never a hole
            var noRecord = Account("146", "3", "0");
            noRecord.Signals["am_complaint_experience"] = "4";
            var nr = AccountRisk.Score(book, noRecord).Hits.Single(h => h.Rule == "R10");
            testing.VerifyExpression(nr.Insight == book.Rules.Single(r => r.Id == "R10").Why, "Should fall back to Why; got: " + nr.Insight);

            // AND no discount is proposed: the brief only quotes the manager's authority, and an unlisted role is still scored
            testing.VerifyExpression(open.DiscountAuthority == 10, "An account manager's authority should be 10%, got " + open.DiscountAuthority);
            var unlisted = Account("146", "3", "0"); unlisted.Role = "Partner manager";
            var u = AccountRisk.Score(book, unlisted);
            testing.VerifyExpression(u.Status == RiskResult.Scored && u.DiscountAuthority == null,
                "A role missing from the Authority sheet should still be scored, just without the reference line; got " + u.Status);
        }

        static Account Account(string days, string complaints, string open)
        {
            var a = new Account { Id = "ENT-2045", Name = "PT Cendana Health Clinics", Manager = "Sari Wulandari", Role = "Account manager" };
            a.Signals["contract_days_left"] = days;
            a.Signals["complaints_3m"] = complaints;
            a.Signals["open_complaints"] = open;
            a.Signals["am_relationship"] = "manager_level";
            a.Signals["am_competitor_active"] = "no";
            a.Signals["am_usage_trend"] = "flat";
            a.Signals["am_renewal_confidence"] = "4";
            return a;
        }

        void Expect(RiskResult r, string rule, string text)
        {
            var hit = r.Hits.FirstOrDefault(h => h.Rule == rule);
            testing.VerifyExpression(hit != null && hit.ToDo.Contains(text), rule + "'s to-do should contain '" + text + "'; got: " + (hit?.ToDo ?? "(did not fire)"));
        }
    }
}
