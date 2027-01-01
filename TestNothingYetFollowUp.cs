using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // "Nothing yet" on a lapsed contract (L2, code 5): the brief puts "phone the client" first and shows the account
    // manager's answers; the board gets "why not renewed", "done so far" and one note per line of "why nothing yet";
    // the follow-up books a call hold right away, reminds on day 3 and tells the director on day 7, each step once.
    public class TestNothingYetFollowUp : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var inputs = DemoBriefs.Build("samples/account_risk/review_queue_demo.json", "samples/account_risk/responses");
            var e44 = inputs.Single(i => i.Result.AccountId == "ENT-2044");
            var e41 = inputs.Single(i => i.Result.AccountId == "ENT-2041");

            // GIVEN ENT-2044's account manager answered "Nothing yet" (and ENT-2041's contract has not lapsed)
            testing.VerifyExpression(e44.NothingYet && !e41.NothingYet, "ENT-2044 should be 'nothing yet', ENT-2041 not");

            // THEN the brief's first thing to prepare is the phone call, and the answers show under "Your notes"
            var html = AccountBrief.Html(e44);
            var first = html.IndexOf("<span class=\"num\">1</span>");
            testing.VerifyExpression(first > 0 && html.IndexOf("Phone the client about the renewal.") > first && html.IndexOf("Phone the client about the renewal.") < html.IndexOf("<span class=\"num\">2</span>"),
                "The phone call should be item 1 in ENT-2044's brief");
            testing.VerifyExpression(html.Contains("They are unhappy with our service") && html.Contains("Nothing yet"), "The brief should show why not renewed and what was done");
            testing.VerifyExpression(!AccountBrief.Html(e41).Contains("Phone the client about the renewal"), "ENT-2041 gets no phone-call item");

            // AND the board shows the picks and one note per line of the reason
            var am = ReviewBoard.AccountManagerNotes(e44, "2026-Q4");
            testing.VerifyExpression(am.Any(n => n.Text == "Why not renewed: They are unhappy with our service") && am.Any(n => n.Text == "Done so far: Nothing yet"), "The board should show the L1 and L2 picks");
            testing.VerifyExpression(am.Any(n => n.Text == "Waiting for billing to fix the old-rate invoices before I call them.") && am.Any(n => n.Text == "Not sure who signs on their side since their restructure."),
                "Each line of 'why nothing yet' should be its own note");

            // AND the follow-up steps come in order, each once
            var s = new FollowUp();
            testing.VerifyExpression(string.Join(",", FollowUps.Due(s, 0)) == "hold", "Day 0: the call hold only");
            s.Hold = "2026-11-18";
            testing.VerifyExpression(FollowUps.Due(s, 2).Count == 0, "Day 2: nothing new");
            testing.VerifyExpression(string.Join(",", FollowUps.Due(s, 3)) == "remind", "Day 3: the reminder");
            s.Reminded = "2026-11-21";
            testing.VerifyExpression(string.Join(",", FollowUps.Due(s, 7)) == "escalate", "Day 7: the director");
            s.Escalated = "2026-11-25";
            testing.VerifyExpression(FollowUps.Due(s, 12).Count == 0, "After that: nothing repeats");
            testing.VerifyExpression(string.Join(",", FollowUps.Due(new FollowUp(), 8)) == "hold,remind,escalate", "A late first run catches up in order");
        }
    }
}
