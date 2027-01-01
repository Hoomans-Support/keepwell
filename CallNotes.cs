using System;
using System.Linq;
using UiPath.CodedWorkflows;
using UiPath.GSuite.Activities.Api;

namespace researchcopilot
{
    // The "Call notes" Google Doc of a review call (idea 1, 18 Nov). The robot creates one per booked call in its own Drive
    // (the Google Docs and Google Drive connections, both the robot's account), shares it with the director as an editor,
    // and puts its link in the invite and on the dashboard card. The director types free notes in it during or after the
    // call; after the call the review job reads it and GenAI drafts the outcome form from it (NotesDraft). The doc is a
    // plain page with five headings as prompts; nothing in it is required, and nothing in it ever changes the score.
    public static class CallNotes
    {
        public const string DocsConnectionId = "8ce819de-641a-41cf-9f44-20ac7e1f73b0";  // uipath-google-docs, robot's account
        public const string DriveConnectionId = "0d76aade-6fee-4b78-8372-8c12fc2584f2"; // uipath-google-drive, robot's account

        public static readonly string[] Headings =
        {
            "What we decided",
            "What we promised the client",
            "What we fix on our side (what, who, by when)",
            "Next time we talk to the client",
            "Anything else"
        };

        public static string Title(string company, string accountId, DateTimeOffset start) =>
            "Call notes: " + company + " (" + accountId + "), " + start.ToOffset(CallSlots.Jakarta).ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

        public static string Url(string documentId) => "https://docs.google.com/document/d/" + documentId + "/edit";

        // The document id inside a Google Docs link (or the id itself).
        public static string IdFrom(string urlOrId)
        {
            if (string.IsNullOrWhiteSpace(urlOrId)) return null;
            var m = System.Text.RegularExpressions.Regex.Match(urlOrId, @"/document/d/([A-Za-z0-9_-]+)");
            return m.Success ? m.Groups[1].Value : urlOrId.Trim();
        }

        static (IGoogleDocsService Docs, IGoogleDriveService Drive) Services(ICodedWorkflowsServiceContainer container)
        {
            var google = container.Resolve<IGoogleConnectionsService>();
            return (google.Docs(new DocsConnection(DocsConnectionId, container)), google.Drive(new DriveConnection(DriveConnectionId, container)));
        }

        // Creates the doc, writes the heading prompts, shares it with the director (no Google share email: the invite
        // carries the link). Returns the doc's link.
        public static string Create(ICodedWorkflowsServiceContainer container, string company, string accountId, DateTimeOffset start, string shareWith)
        {
            var (docs, drive) = Services(container);
            var doc = docs.AddDocument(null, Title(company, accountId, start), ConflictBehavior.AddSeparate);
            // Written bottom-up at the beginning, so the page reads top-down: intro, then the headings in order.
            foreach (var h in Headings.Reverse())
            {
                docs.WriteText(doc, "\n", TextStyle.NormalText, TextLocation.Beginning);
                docs.WriteText(doc, h + "\n", TextStyle.Heading2, TextLocation.Beginning);
            }
            docs.WriteText(doc, "Free notes for the review call with " + company + ". Type anything, in any order. After the call the review robot reads this page and drafts the outcome form for you to check; it never changes the score.\n",
                TextStyle.NormalText, TextLocation.Beginning);
            if (!string.IsNullOrWhiteSpace(shareWith) && drive.GetItem(doc.Id) is IFile file)
                drive.ShareFile(file, GranteeType.User, shareWith, false, Role.Writer);
            return Url(doc.Id);
        }

        // The doc's text (empty when the doc is gone or unreadable: the form is then simply not pre-filled).
        public static string Read(ICodedWorkflowsServiceContainer container, string urlOrId)
        {
            var id = IdFrom(urlOrId);
            if (id == null) return "";
            var (docs, _) = Services(container);
            var info = docs.GetDocument(id);
            return info == null ? "" : docs.ReadText(info as IDocument ?? throw new InvalidOperationException("The notes doc could not be opened as a document.")) ?? "";
        }

        // What the director typed: the doc's text minus the robot's intro line and the heading prompts.
        public static string Typed(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var lines = text.Replace("\r", "").Split('\n')
                .Where(l => !l.StartsWith("Free notes for the review call", StringComparison.Ordinal))
                .Where(l => !Headings.Contains(l.Trim()))
                .Select(l => l.TrimEnd());
            return string.Join("\n", lines).Trim();
        }
    }
}
