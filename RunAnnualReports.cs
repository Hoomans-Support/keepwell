using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Reads the latest annual report of each listed customer from its own investor-relations page (screen robot: run it
    // from your own PowerShell, Chrome open). fresh:=true reads every report again even if it was read before.
    // Writes output/account_risk/annual_report_notes.json, which the dashboard shows. Sends nothing, scores nothing.
    public class RunAnnualReports : CodedWorkflow
    {
        [Workflow]
        public string Execute(bool fresh = false, int maxPages = 60)
        {
            var line = AnnualReportFetch.Run(uiAutomation, s => Log(s), fresh, maxPages <= 0 ? 60 : maxPages);
            Log(line);
            return line;
        }
    }
}
