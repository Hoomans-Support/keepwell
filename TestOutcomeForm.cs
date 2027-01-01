using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The Action Center outcome form (form v2, 17 Nov) is a client follow-up plan: the decision, the next touchpoint with
    // the client, promises, internal fixes, the success check and a follow-up email, with the brief's checklist last. It
    // keeps the keys and checks the register relies on (decision required, a year-month-day date), so a form sent back
    // for a missing owner still works. The follow-up email is the director's text, escaped, line breaks kept.
    public class TestOutcomeForm : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var xaml = File.ReadAllText(PipelineSteps.Resolve("ProcessAccountReview.xaml"));
            var m = Regex.Match(xaml, "FormLayout=\"%(\\[.*?\\])\"", RegexOptions.Singleline);
            testing.VerifyExpression(m.Success, "The review workflow should hold the form layout");
            using var doc = JsonDocument.Parse(WebUtility.HtmlDecode(m.Groups[1].Value));
            var comps = doc.RootElement.EnumerateArray().ToList();
            var keys = comps.Select(c => c.GetProperty("key").GetString()).ToList();

            // THEN the plan's fields are there, in the order the director fills them, and the old free "next steps" is gone
            var order = new[] { "problems", "fromNotes", "agreedAction", "directorNotes", "touchType", "owner", "dueDate", "promises", "fixes", "successCheck", "signedOffBy", "followUpEmail", "sendFollowUp", "todo1", "done1", "todo6", "done6" };
            testing.VerifyExpression(order.All(keys.Contains), "Missing form fields: " + string.Join(", ", order.Where(k => !keys.Contains(k))));
            testing.VerifyExpression(order.Select(k => keys.IndexOf(k)).Zip(order.Skip(1).Select(k => keys.IndexOf(k)), (a, b) => a < b).All(x => x), "The form fields should come in the plan's order");
            testing.VerifyExpression(!keys.Contains("nextSteps"), "The free 'next steps' box should be replaced by promises and fixes");

            // AND the checks the register relies on are kept
            JsonElement C(string key) => comps.First(c => c.GetProperty("key").GetString() == key);
            testing.VerifyExpression(C("agreedAction").GetProperty("validate").GetProperty("required").GetBoolean(), "The decision should stay required");
            testing.VerifyExpression(C("dueDate").GetProperty("validate").GetProperty("pattern").GetString().Contains("\\d{4}"), "The date should stay year-month-day");
            testing.VerifyExpression(C("fromNotes").GetProperty("disabled").GetBoolean() && C("sendFollowUp").GetProperty("defaultValue").GetBoolean(),
                "The notes draft is read-only and the follow-up is sent unless unticked");

            // AND the follow-up email is the director's text, escaped, with their line breaks
            var mail = ReviewEmails.FollowUp("Thanks for the call.\nAs agreed: credit <b>first</b> & then terms.\n\nRina expects us on 25 Nov.");
            testing.VerifyExpression(mail.Contains("Thanks for the call.<br>As agreed: credit &lt;b&gt;first&lt;/b&gt; &amp; then terms.</p><p>Rina expects us on 25 Nov."),
                "The follow-up should keep the director's words and lines, escaped; got " + mail);
        }
    }
}
