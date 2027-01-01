using System;
using System.Collections.Generic;
using System.Linq;
using UiPath.CodedWorkflows;
using UiPath.GSuite.Activities.Api;

namespace researchcopilot
{
    // Developer check for idea 1 (not part of a run): creates a real call-notes doc, types sample notes into it, reads it
    // back, asks GenAI for the draft and checks it, then deletes the doc (keep:=true leaves it in the robot's Drive).
    public class DevNotesProbe : CodedWorkflow
    {
        [Workflow]
        public string Execute(bool keep = false)
        {
            var c = services.Container;
            var link = CallNotes.Create(c, "PT Sinar Bahari Shipping", "ENT-2044", DateTimeOffset.Now, "");
            var google = c.Resolve<IGoogleConnectionsService>();
            var docs = google.Docs(new DocsConnection(CallNotes.DocsConnectionId, c));
            var doc = docs.GetDocuments().FirstOrDefault(d => d.Id == CallNotes.IdFrom(link));
            docs.WriteText(doc, "Agreed to renegotiate the bandwidth tier, no price change. Dewi Lestari calls their IT head by next Friday. " +
                "We promised a named engineer for their port sites and a monthly uptime report. Fix: NOC to re-route the Surabaya link, Budi, by 4 Dec. " +
                "Covered the billing dispute and the lapsed SLA. Success = no P1 ticket for 60 days.", TextStyle.NormalText, TextLocation.End);
            string text, notes, reply, draft; List<string> dropped;
            try
            {
                text = CallNotes.Read(c, link);
                notes = CallNotes.Typed(text);
                var today = DateTimeOffset.Now.ToOffset(CallSlots.Jakarta).Date;
                var checklist = new List<string> { "Settle the open billing dispute", "Agree a new SLA", "Ask about the competitor offer" };
                reply = NotesDraft.Ask((path, args) => RunWorkflow(path, args), NotesDraft.Instruction, NotesDraft.Prompt("PT Sinar Bahari Shipping", "Dewi Lestari", checklist, notes, today));
                draft = NotesDraft.Check(reply, notes, "Dewi Lestari", checklist.Count, today, out dropped);
            }
            finally
            {
                if (!keep) google.Drive(new DriveConnection(CallNotes.DriveConnectionId, c)).DeleteItem(CallNotes.IdFrom(link));
            }
            var result = "LINK " + link + "\nREAD " + text.Length + " chars\nNOTES " + notes + "\nREPLY " + reply + "\nDRAFT " + draft + "\nDROPPED " + string.Join("; ", dropped);
            Log(result);
            return result;
        }
    }
}
