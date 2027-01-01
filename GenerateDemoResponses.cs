using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Writes demo respondents (marked synthetic) as response files, in the same shape the survey's Download button saves.
    // Run it again with a higher startIndex to add a second batch.
    public class GenerateDemoResponses : CodedWorkflow
    {
        [Workflow]
        public string Execute(
            string approvedSpecPath = "output/spec_approved.json",
            string planPath = "samples/csat_full/fieldwork_plan.json",
            string outDir = "output/fieldwork/responses",
            int count = 40,
            int seed = 1,
            int startIndex = 1)
        {
            approvedSpecPath = string.IsNullOrEmpty(approvedSpecPath) ? "output/spec_approved.json" : approvedSpecPath;
            planPath = string.IsNullOrEmpty(planPath) ? "samples/csat_full/fieldwork_plan.json" : planPath;
            outDir = string.IsNullOrEmpty(outDir) ? "output/fieldwork/responses" : outDir;
            count = count <= 0 ? 40 : count;
            seed = seed == 0 ? 1 : seed;
            startIndex = startIndex <= 0 ? 1 : startIndex;

            var spec = Fieldwork.LoadSpec(approvedSpecPath);
            var plan = Fieldwork.LoadPlan(planPath);
            var result = SyntheticRespondents.Generate(spec, plan, outDir, count, seed, startIndex);
            var message = result.Files + " demo respondents written: " + result.Completes + " completes, " + result.ScreenOuts + " screened out (synthetic data)";
            Log(message);
            return message;
        }
    }
}
