using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Idea 1 (18 Nov), called by ProcessAccountReview.xaml after the review call has ended (Resume After Delay): reads the
    // call's notes doc, asks GenAI for a draft of the outcome form, checks the draft (NotesDraft.Check) and returns it as
    // the form's pre-fill. Returns "" when there is nothing to draft from (no doc, empty notes, GenAI unreachable or
    // unusable reply): the director then gets the plain form, as before. Never fails the review.
    public class DraftOutcome : CodedWorkflow
    {
        public const string LogPath = "output/account_risk/drafts";

        [Workflow]
        public string Execute(Dictionary<string, string> taskFields)
        {
            string F(string k) => taskFields != null && taskFields.TryGetValue(k, out var v) ? v ?? "" : "";
            var link = F("notesLink");
            if (link == "") { Log("No call notes doc for this review; the outcome form is not pre-filled."); return ""; }
            try
            {
                var notes = CallNotes.Typed(CallNotes.Read(services.Container, link));
                if (notes.Length < 15) { Log("The call notes are empty; the outcome form is not pre-filled."); return ""; }
                var checklist = Enumerable.Range(1, 6).Select(i => F("todo" + i)).Where(t => t != "").ToList();
                var today = DateTimeOffset.Now.ToOffset(CallSlots.Jakarta).Date;
                var reply = NotesDraft.Ask((path, args) => RunWorkflow(path, args), NotesDraft.Instruction, NotesDraft.Prompt(F("accountName"), F("manager"), checklist, notes, today));
                var draft = NotesDraft.Check(reply, notes, F("manager"), checklist.Count, today, out var dropped);
                PipelineSteps.Write(LogPath + "/" + F("account") + ".json", new { account = F("account"), at = DateTimeOffset.Now.ToString("o"), link, notes, reply, draft, dropped });
                if (draft == null) { Log("GenAI draft unusable (" + string.Join("; ", dropped) + "); the outcome form is not pre-filled.", LogLevel.Warn); return ""; }
                var o = Newtonsoft.Json.Linq.JObject.Parse(draft);
                o["fromNotes"] = NotesDraft.FromNotesBox(notes, dropped);
                Log("Outcome form drafted from the call notes" + (dropped.Count > 0 ? "; left out: " + string.Join("; ", dropped) : "") + ".");
                return Newtonsoft.Json.JsonConvert.SerializeObject(o);
            }
            catch (Exception ex)
            {
                Log("Could not draft from the call notes (" + ex.Message + "); the outcome form is not pre-filled.", LogLevel.Warn);
                return "";
            }
        }
    }
}
