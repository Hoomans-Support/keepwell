using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Writes the mock Arunika Accounts and Tickets pages the Account Risk Review robot works on.
    public class BuildMockSystems : CodedWorkflow
    {
        [Workflow]
        public string Execute(string dataPath = "samples/account_risk/mock_systems.json", string outputDir = "output/account_risk/systems")
        {
            dataPath = string.IsNullOrEmpty(dataPath) ? "samples/account_risk/mock_systems.json" : dataPath;
            outputDir = string.IsNullOrEmpty(outputDir) ? "output/account_risk/systems" : outputDir;
            var pages = MockSystems.Write(dataPath, outputDir);
            Log("Arunika Accounts: " + pages.Crm);
            Log("Arunika Tickets: " + pages.ServiceDesk);
            return "Mock systems written (data as of " + pages.AsOf + "): " + pages.Crm + " ; " + pages.ServiceDesk;
        }
    }
}
