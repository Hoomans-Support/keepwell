using System.Data;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Step 1 of saving answers: read the downloaded response files into rows (one per answer).
    public class ReadResponses : CodedWorkflow
    {
        [Workflow]
        public DataTable Execute(string inboxDir = "")
        {
            var rows = ResponseFiles.Read(inboxDir);
            Log("Read " + rows.Rows.Count + " answers from the response files");
            return rows;
        }
    }
}
