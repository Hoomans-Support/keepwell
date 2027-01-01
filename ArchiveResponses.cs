using System.Data;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Last step of saving answers: move the saved files out of the inbox.
    public class ArchiveResponses : CodedWorkflow
    {
        [Workflow]
        public int Execute(DataTable rows, string inboxDir = "")
        {
            var moved = ResponseFiles.Archive(rows, inboxDir);
            Log("Moved " + moved + " saved response files to survey-responses-saved");
            return moved;
        }
    }
}
