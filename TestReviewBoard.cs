using System.Collections.Generic;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The shared review board: the robot places one note per warning sign (facts only, from the systems and the
    // playbook) and the playbook's to-dos as dashed suggestions; the account manager's answers become one note per
    // line, word for word; notes people add land in their column, on their account only; nothing typed runs as markup.
    public class TestReviewBoard : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var inputs = DemoBriefs.Build("samples/account_risk/review_queue_demo.json", "samples/account_risk/responses");
            var b = inputs.Single(i => i.Result.AccountId == "ENT-2041");

            // GIVEN the robot's and the account manager's notes, and a director's note on ENT-2041 and one on another account
            var robot = ReviewBoard.RobotNotes(b, "2026-Q4");
            b.Notes[0].Text = "They found out from customers.\nRefund was quick.";
            var am = ReviewBoard.AccountManagerNotes(b, "2026-Q4");
            var people = new List<BoardNote>
            {
                new BoardNote { Account = "ENT-2041", Column = BoardNote.Director, Author = "BU Director", Text = "Offer a service credit <b>only</b> if they ask.", Source = "Action Center" },
                new BoardNote { Account = "ENT-2045", Column = BoardNote.Director, Author = "BU Director", Text = "Not this account's note", Source = "Action Center" }
            };

            // WHEN the board is drawn
            var html = ReviewBoard.Html(b, robot.Concat(am).Concat(people));
            var notes = html.Split("<article class=\"note").Length - 1;

            // THEN the robot placed one note per warning sign plus the billing fact, in the systems column...
            var hits = b.Result.Hits.Count(h => !string.IsNullOrEmpty(h.Insight) && h.ToDo != "");
            testing.VerifyExpression(robot.Count(n => n.Column == BoardNote.Systems) == hits + 1, "One systems note per warning sign plus billing; got " + robot.Count(n => n.Column == BoardNote.Systems));
            testing.VerifyExpression(html.Contains("Renewal is due: the contract ends in 51 days."), "The contract note should be the first sentence of the playbook's words");
            // ...and every playbook to-do as a dashed suggestion in next steps
            testing.VerifyExpression(robot.Count(n => n.Column == BoardNote.NextSteps && n.Suggested) == b.Result.Hits.Count(h => h.ToDo != ""), "Each to-do should be a suggested next step");
            testing.VerifyExpression(html.Contains("class=\"note suggested\""), "Suggestions should be drawn dashed");
            // AND the account manager's answer became one note per line, word for word
            testing.VerifyExpression(am.Any(n => n.Text == "They found out from customers.") && am.Any(n => n.Text == "Refund was quick."), "Each line of an answer should be its own note");
            // AND a person's note lands in its column on its account only, shown as text
            testing.VerifyExpression(html.Contains("Offer a service credit &lt;b&gt;only&lt;/b&gt; if they ask.") && !html.Contains("<b>only</b>"), "A typed note must be shown as text, never markup");
            testing.VerifyExpression(!html.Contains("Not this account's note"), "Another account's note must not appear");
            testing.VerifyExpression(notes == robot.Count + am.Count + 1, "Every note for ENT-2041 should be drawn once; got " + notes + " of " + (robot.Count + am.Count + 1));
            // AND an empty column says so
            var bare = ReviewBoard.Html(b, robot);
            testing.VerifyExpression(bare.Contains("No notes yet."), "An empty column should say 'No notes yet.'");
        }
    }
}
