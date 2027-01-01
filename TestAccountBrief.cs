using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The director's brief for the review call: the tier and why now, the facts in one line, the complaint history,
    // what the account manager prepares, a checklist for the call, and the account manager's answers word for word.
    // No points, no score, no discount line; one landscape page.
    public class TestAccountBrief : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            const string data = "samples/account_risk/mock_systems.json";
            var asOf = MockSystemsData.AsOf(data);

            // GIVEN the system signals worked out from Arunika Accounts and Tickets records agree with the hand-worked key
            using (var key = JsonDocument.Parse(File.ReadAllText(PipelineSteps.Resolve("samples/account_risk/expected_signals.json"))))
            {
                var wrong = 0;
                foreach (var exp in key.RootElement.GetProperty("accounts").EnumerateArray())
                {
                    var id = exp.GetProperty("account").GetString();
                    var got = MockSystemsData.Signals(MockSystemsData.Crm(data, id), MockSystemsData.Tickets(data, id), asOf);
                    foreach (var name in new[] { "contract_days_left", "complaints_3m", "open_complaints", "complaints_resolved_3m", "avg_days_to_resolve" })
                    {
                        var e = exp.GetProperty(name);
                        var expected = e.ValueKind == JsonValueKind.Null ? null : e.GetDouble().ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
                        got.TryGetValue(name, out var actual);
                        if (expected != actual) { wrong++; Log(id + " " + name + ": expected " + (expected ?? "none") + ", got " + (actual ?? "none"), LogLevel.Warn); }
                    }
                }
                testing.VerifyExpression(wrong == 0, "Every system signal should match expected_signals.json; " + wrong + " differ");
            }

            var inputs = DemoBriefs.Build("samples/account_risk/review_queue_demo.json", "samples/account_risk/responses");
            var b = inputs.Single(i => i.Result.AccountId == "ENT-2041");

            // WHEN the brief for ENT-2041 (triggered by complaint SD-58733) is written
            var html = AccountBrief.Html(b);
            Log("ENT-2041: " + b.Result.Tier + ", " + b.Result.Points + " points, rules " + string.Join(",", b.Result.Hits.Select(h => h.Rule)));

            // THEN it is for the director, and says what the call is and why now
            Has(html, "Review call brief", "what the page is");
            Has(html, "About the account", "the account summary");
            Has(html, "An e-commerce client (director: Rina Kartikasari) buying", "who the client is, in a sentence");
            Has(html, "IDR 2.23 B a year", "the billing in the facts line");
            Has(html, "Retention case", "the tier");
            Has(html, "This review: triggered by complaint SD-58733: SD-WAN link down at Medan office for 6 hours", "the trigger with the complaint's subject");
            Has(html, "up from No action in 2026-Q3 to Retention case.", "last quarter, in tiers only");
            // ...what to prepare (the "Before the call:" to-dos, R4 and R6) and a checklist for the call (R1, R3), items only
            Has(html, "Before the call", "the prep column");
            Has(html, "In the call", "the checklist column");
            Has(html, "Get every open complaint (1) closed, or a fix date for each.", "R4's to-do, without the 'Before the call:' prefix");
            Has(html, "Prepare the value case against the competitor", "R6's to-do");
            Has(html, "Ask whether they plan to renew, and get the date", "R1's to-do in the checklist");
            Has(html, "Go through the 3 complaints with the client", "R3's to-do in the checklist");
            var prep = html.Split("<span class=\"num\">").Length - 1;
            var boxes = html.Split("<span class=\"box\"").Length - 1;
            var raise = html.Split("<span class=\"num q\">").Length - 1;
            testing.VerifyExpression(prep == 2 && boxes == 2 && raise == 1, "Should list 2 to prepare (R4, R6), 2 to settle (R1, R3) and 1 to ask (R10); got " + prep + ", " + boxes + " and " + raise);
            testing.VerifyExpression(!html.Contains("class=\"chip\"") && !html.Contains("class=\"new\""), "Items carry no source or 'new' tags");
            // ...the discussion point (R10) as a question, and the account manager's notes word for word
            Has(html, "Ask the client how the complaints affected their business.", "R10 as a question");
            Has(html, "From Dewi Lestari", "the account manager's answers column");
            Has(html, "The refund was quick, but nobody told them the Medan link was down. Their own staff found out from customers.", "the A9 note word for word");
            Has(html, "Their new CFO is reviewing every telecom contract in December.", "the A7 note");
            // ...every complaint of the past 3 months with how it was resolved, the open one flagged, the request left out
            // ENT-2041's three complaints since 15 Nov (SD-58560 was removed from the demo data)
            foreach (var t in new[] { "SD-58103", "SD-58412", "SD-58733" }) Has(html, "<b>" + t + "</b>", "complaint " + t);
            testing.VerifyExpression(!html.Contains("SD-58560"), "The removed complaint SD-58560 should not appear in the brief");
            testing.VerifyExpression(!html.Contains("SD-58190"), "A request (SD-58190) is not a complaint and should not be listed");
            Has(html, "Duplicate charge refunded on the November invoice.", "a resolution note");
            Has(html, "resolved 13 Oct 2026 (2 days)", "days to resolve");
            Has(html, "<b class=\"still\">still open</b>, 8 days", "the open complaint and its age");
            // ...no discount line (the robot proposes none; pricing is the call's), no score or points, no footer, no "prepared"
            testing.VerifyExpression(!html.Contains("discount"), "The brief should not mention a discount");
            testing.VerifyExpression(!html.Contains("score") && !html.Contains(" points") && !html.Contains("+25") && !html.Contains("(15)"), "No score or points in the brief");
            testing.VerifyExpression(!html.Contains("Prepared by") && !html.Contains("prepared ") && !html.Contains("synthetic sample"), "No footer and no 'prepared'");

            // AND a brief written after booking shows the call, linked to its Google Calendar event (where Meet's Join is)
            // (format checked against Google's own WebLink of real events on 17 Nov: base64 of "<event id> <calendar>",
            // no padding, "@gmail.com" shortened to "@m")
            var link = ReviewCalls.EventLinkFromIds("27nir45b06rt1l8rf49ojd9qbg", "reviews@gmail.com");
            var eid = Uri.UnescapeDataString(link.Substring(link.IndexOf("eid=") + 4));
            var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(eid + new string('=', (4 - eid.Length % 4) % 4)));
            testing.VerifyExpression(link.StartsWith("https://www.google.com/calendar/event?eid=") && decoded == "27nir45b06rt1l8rf49ojd9qbg reviews@m",
                "The built event link should be Google's eid form; got " + link + " (" + decoded + ")");
            b.CallStart = new DateTimeOffset(2026, 11, 23, 10, 0, 0, CallSlots.Jakarta); b.CallLink = link;
            var booked = AccountBrief.Html(b);
            Has(booked, "Call Mon 23 Nov, 10:00</a>", "the call time");
            Has(booked, "href=\"" + System.Net.WebUtility.HtmlEncode(link) + "\"", "the call's calendar link");
            b.CallStart = null; b.CallLink = null;

            // AND the account manager's email lists exactly the brief's "Before the call" items
            var prepMail = ReviewEmails.PrepareForCall(b.Result.Manager, "PT Pelita Niaga Digital", "ENT-2041", "Mon 23 Nov 10:00", AccountBrief.Plan(b).Before);
            testing.VerifyExpression(prepMail.Contains("Get every open complaint (1) closed, or a fix date for each.") && prepMail.Contains("Prepare the value case against the competitor"),
                "The account manager's email should list the two things to prepare");

            // AND a check-in account gets the same brief with the check-in action; a lapsed one says the contract ended
            var e45 = inputs.Single(i => i.Result.AccountId == "ENT-2045");
            testing.VerifyExpression(e45.Result.Tier == "Check-in call", "ENT-2045 should be a check-in call; got " + e45.Result.Tier);
            Has(AccountBrief.Html(e45), "<b class=\"tier checkin\">Check-in call</b>", "the check-in tier");
            var e44 = AccountBrief.Html(inputs.Single(i => i.Result.AccountId == "ENT-2044"));
            Has(e44, "the old one ran out 19 days ago", "a lapsed contract (R11's to-do)");
            Has(e44, "; the client is now on month-to-month terms.", "the terms after expiry, in a sentence");
            testing.VerifyExpression(!e44.Contains("expired - "), "The raw CRM status should not leak into the sentence");
            testing.VerifyExpression(e44.Split("Agree a date to sign a new contract").Length - 1 == 1, "A lapsed contract should give one contract item (R11 in place of R1 and R2)");
            testing.VerifyExpression(!e44.Contains("Put renewal terms on the table") && !e44.Contains("Ask whether they plan to renew"), "R1 and R2's items should be replaced by R11's on a lapsed contract");
            Has(e44, "<b>SD-58361</b>", "an open complaint older than this month");

            // AND whatever the account manager types is shown as text, never run as markup
            b.Notes[0].Text = "<script>alert(1)</script> & co";
            Has(AccountBrief.Html(b), "&lt;script&gt;alert(1)&lt;/script&gt; &amp; co", "the note, escaped");
            testing.VerifyExpression(!AccountBrief.Html(b).Contains("<script>"), "No markup from a note may reach the page");

            // AND an account the robot could not score gets no brief
            var broken = new Account { Id = "ENT-2041", Name = "PT Pelita Niaga Digital", Manager = "Dewi Lestari", Role = "Account manager" };
            foreach (var kv in b.Account.Signals.Where(kv => kv.Key != "complaints_3m")) broken.Signals[kv.Key] = kv.Value;
            var refused = false;
            try { AccountBrief.Html(new BriefInput { Book = b.Book, Account = broken, Result = AccountRisk.Score(b.Book, broken), PreparedOn = asOf }); }
            catch (InvalidOperationException) { refused = true; }
            testing.VerifyExpression(refused, "A brief for an unscored account (complaints_3m missing) should be refused");

            // AND each brief prints on one A4 page, even with two 500-character notes (the questionnaire's limit)
            var stress = inputs.Single(i => i.Result.AccountId == "ENT-2044");
            stress.Result.AccountId = "STRESS";
            stress.Notes.Add(new AmNote { Question = "A7", Label = "Your note for the director", Text = string.Concat(Enumerable.Repeat("Long note to fill the box. ", 19)).Substring(0, 500) });
            stress.Notes[0].Text = string.Concat(Enumerable.Repeat("The client is unhappy. ", 22)).Substring(0, 500);
            b.Notes[0].Text = "The refund was quick, but nobody told them the Medan link was down. Their own staff found out from customers.";
            foreach (var input in inputs.Where(i => i.Result.Status == RiskResult.Scored && i.Result.Tier != "No action").Append(stress).Distinct())
            {
                var (path, pdf) = AccountBrief.Write(input, "output/_test/briefs");
                if (pdf == null) { Log("No Chrome or Edge on this machine: checked the HTML only (" + path + ")", LogLevel.Warn); continue; }
                var pages = AccountBrief.PdfPageCount(pdf);
                Log(input.Result.AccountId + ": " + pages + " page(s), " + pdf);
                // Every brief is one landscape sheet, even the extreme one (two 500-character notes): its columns shrink to fit.
                testing.VerifyExpression(pages == 1, input.Result.AccountId + "'s brief should be one page; it has " + pages);
            }
        }

        void Has(string html, string text, string what) =>
            testing.VerifyExpression(html.Contains(text), "The brief should show " + what + ": '" + text + "'");
    }
}
