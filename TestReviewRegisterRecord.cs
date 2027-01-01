using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The register keeps one record per review: opened by the robot with the checklist, closed by people after the
    // review call with the agreed action, an owner, a due date and the director's sign-off. An incomplete outcome is refused.
    public class TestReviewRegisterRecord : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var book = AccountRisk.LoadPlaybook("samples/account_risk/playbook.xlsx");
            var q3 = ReviewHistory.Previous(ReviewHistory.Load("samples/account_risk/review_history.xlsx"), "2026-Q4");

            // GIVEN ENT-2041 scored as a retention case after a complaint (51 days left, 4 complaints, 1 open, competitor in play)
            var a = new Account { Id = "ENT-2041", Name = "PT Pelita Niaga Digital", Manager = "Dewi Lestari", Role = "Account manager" };
            foreach (var kv in new[] { ("contract_days_left", "51"), ("complaints_3m", "4"), ("open_complaints", "1"), ("am_relationship", "manager_level"),
                                       ("am_competitor_active", "yes"), ("am_usage_trend", "flat"), ("am_renewal_confidence", "4") })
                a.Signals[kv.Item1] = kv.Item2;
            var result = AccountRisk.Score(book, a);

            // WHEN the robot opens the register record
            var rec = ReviewRegister.Open(result, ReviewHistory.Compare(book, result, q3["ENT-2041"]), "Complaint SD-58733", "2026-11-20");
            Log(rec.ReviewId + ": " + rec.Tier + ", " + rec.Status + ", " + rec.Change + " Checklist: " + string.Join(" | ", rec.Checklist.Select(c => c.Rule + " " + c.Text)));

            // THEN it waits for the call, with one checklist item per fired rule and the movement since last quarter
            testing.VerifyExpression(rec.Status == ReviewRecord.WaitingForCall && rec.Tier == "Retention case", "Should wait for the call as a retention case; got " + rec.Status + " / " + rec.Tier);
            testing.VerifyExpression(string.Join(",", rec.Checklist.Select(c => c.Rule)) == "R1,R3,R4,R6" && rec.Checklist.All(c => !c.Done),
                "Checklist should be R1,R3,R4,R6, all open; got " + string.Join(",", rec.Checklist.Select(c => c.Rule)));
            testing.VerifyExpression(rec.ReviewId == "ENT-2041-2026-11-20-ComplaintSD58733" && rec.Change.StartsWith("Up from No action (15)"), "Id/change: " + rec.ReviewId + " / " + rec.Change);

            // AND an incomplete outcome is refused and changes nothing
            var refused = ReviewRegister.RecordOutcome(rec, "Renegotiate", "", "soon", new[] { "R1", "R9" }, "");
            foreach (var p in refused) Log("Refused: " + p);
            testing.VerifyExpression(refused.Count == 4 && rec.Status == ReviewRecord.WaitingForCall,
                "Missing owner, bad date, no sign-off and an unknown checklist item should all be named (4), got " + refused.Count);

            // AND a complete outcome closes it, ticking what was done
            var ok = ReviewRegister.RecordOutcome(rec, "Renegotiate", "Dewi Lestari", "2026-12-05", new[] { "R1", "R4" }, "BU Director", "Client wants SLA credits before talking price.");
            testing.VerifyExpression(ok.Count == 0 && rec.Status == ReviewRecord.OutcomeRecorded && rec.AgreedAction == "Renegotiate",
                "The outcome should be recorded; problems: " + string.Join(" ", ok));
            testing.VerifyExpression(string.Join(",", rec.Checklist.Where(c => c.Done).Select(c => c.Rule)) == "R1,R4", "R1 and R4 should be ticked");

            // AND a check-in call is recorded by the account manager, with no director's sign-off needed
            var checkIn = new Account { Id = "ENT-2051", Name = "PT Sejahtera Agro Lestari", Manager = "Dewi Lestari", Role = "Account manager" };
            foreach (var kv in new[] { ("contract_days_left", "72"), ("complaints_3m", "2"), ("open_complaints", "1"), ("am_relationship", "manager_level"),
                                       ("am_competitor_active", "no"), ("am_usage_trend", "flat"), ("am_renewal_confidence", "4") })
                checkIn.Signals[kv.Item1] = kv.Item2;
            var ci = ReviewRegister.Open(AccountRisk.Score(book, checkIn), null, "Quarterly review 2026-Q4", "2026-11-20");
            var ciOk = ReviewRegister.RecordOutcome(ci, "Renew as is", "Dewi Lestari", "2026-12-15", new[] { "R1" }, null);
            testing.VerifyExpression(ci.Tier == "Check-in call" && ciOk.Count == 0 && ci.Status == ReviewRecord.OutcomeRecorded,
                "A check-in outcome should be recorded without a sign-off; got " + ci.Tier + " / " + string.Join(" ", ciOk));

            // AND a quiet account needs no call: closed straight away
            var quiet = new Account { Id = "ENT-2052", Name = "PT Nusa Media Kreatif", Manager = "Rizky Pratama", Role = "Senior account manager" };
            foreach (var kv in new[] { ("contract_days_left", "268"), ("complaints_3m", "0"), ("open_complaints", "0"), ("am_relationship", "senior_sponsor"),
                                       ("am_competitor_active", "no"), ("am_usage_trend", "up"), ("am_renewal_confidence", "5") })
                quiet.Signals[kv.Item1] = kv.Item2;
            var qr = ReviewRegister.Open(AccountRisk.Score(book, quiet), null, "Quarterly review 2026-Q4", "2026-11-20");
            testing.VerifyExpression(qr.Status == ReviewRecord.NoActionNeeded && qr.Checklist.Count == 0, "A no-action account should be closed with no checklist; got " + qr.Status);
        }
    }
}
