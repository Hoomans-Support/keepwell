using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Idea 1: whatever GenAI replies, the outcome form only gets what the code allows. A good draft passes through;
    // an invented owner, an impossible date, an unknown decision, a discount the notes never mention, a brief item
    // that doesn't exist and any "signed off by" are removed; the notes are shown word for word; prose is never read.
    public class TestNotesDraft : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var today = new DateTime(2026, 11, 18);
            const string notes = "Agreed to renegotiate, no price change. Dewi Lestari calls their IT head by Friday. NOC fix by Budi.";

            // GIVEN a clean reply wrapped in prose
            var good = "Here you go:\n{\"agreedAction\":\"renegotiate\",\"touchType\":\"Call\",\"owner\":\"Dewi Lestari\",\"dueDate\":\"2026-11-20\"," +
                "\"directorNotes\":\"We agreed to renegotiate.\",\"promises\":[\"Named engineer\",\"Monthly uptime report\"],\"fixes\":\"Re-route; Budi; 2026-12-04\"," +
                "\"successCheck\":\"No P1 for 60 days\",\"covered\":[1,2],\"followUpEmail\":\"Dewi, as agreed...\",\"signedOffBy\":\"Hana Siregar\"}";
            var a = JObject.Parse(NotesDraft.Check(good, notes, "Dewi Lestari", 3, today, out var droppedA));
            testing.VerifyExpression((string)a["agreedAction"] == "Renegotiate" && (string)a["owner"] == "Dewi Lestari" && (string)a["dueDate"] == "2026-11-20",
                "A good draft should keep its decision (in the form's spelling), owner and date");
            testing.VerifyExpression((string)a["promises"] == "Named engineer\nMonthly uptime report" && (bool)a["done1"] && (bool)a["done2"] && !(bool)a["done3"] && (bool)a["sendFollowUp"],
                "Lists become one per line, covered items are ticked, the follow-up is offered for sending");
            testing.VerifyExpression((string)a["signedOffBy"] == "" && droppedA.Count == 0, "Signing off is never drafted");

            // GIVEN a reply that invents things
            var bad = "{\"agreedAction\":\"Give a discount\",\"owner\":\"Rudi Hartono\",\"dueDate\":\"2025-01-01\",\"promises\":\"A 15% discount next quarter\",\"covered\":[1,7]}";
            var b = JObject.Parse(NotesDraft.Check(bad, notes, "Dewi Lestari", 3, today, out var droppedB));
            testing.VerifyExpression((string)b["agreedAction"] == "" && (string)b["owner"] == "" && (string)b["dueDate"] == "" && (string)b["promises"] == "",
                "An unknown decision, an owner not in the notes, a past date and an unmentioned discount should all be removed");
            testing.VerifyExpression((bool)b["done1"] && !(bool)b["done6"] && droppedB.Count == 4, "Only brief items that exist can be ticked; four things were left out");
            testing.VerifyExpression(NotesDraft.FromNotesBox(notes, droppedB).StartsWith("Your notes, word for word:\n" + notes) && NotesDraft.FromNotesBox(notes, droppedB).Contains("Left out of the draft"),
                "The director sees the notes word for word and what was left out");

            // GIVEN an unreadable reply THEN no pre-fill
            testing.VerifyExpression(NotesDraft.Check("Sorry, I can't help with that.", notes, "Dewi Lestari", 3, today, out _) == null, "No JSON, no pre-fill");

            // AND the notes doc's own prompts are not counted as notes
            var typed = CallNotes.Typed("Free notes for the review call with PT X. Type anything.\nWhat we decided\nRenew as is.\nAnything else\n");
            testing.VerifyExpression(typed == "Renew as is.", "Only what the director typed counts");
            testing.VerifyExpression(CallNotes.IdFrom("https://docs.google.com/document/d/abc_DEF-1/edit") == "abc_DEF-1", "The doc id comes out of its link");
        }
    }
}
