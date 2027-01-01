using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // Reads a PDF with PdfText and scans it with the report signals; prints what it found. Sends nothing.
    public class PdfProbe : CodedWorkflow
    {
        [Workflow]
        public string Execute(string path = "samples/account_risk/annual_reports/test/TEST_watch_report.pdf", int maxPages = 60)
        {
            var full = PipelineSteps.Resolve(path);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var pages = PdfText.Pages(full, maxPages);
            var found = AnnualReports.Scan(pages, AnnualReports.LoadSignals());
            foreach (var f in found) Log(f.Signal + " p" + f.Page + ": " + f.Sentence);
            return pages.Count + " page(s) of " + PdfText.PageCount(full) + " read in " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s; " + found.Count + " note(s): " +
                string.Join(", ", found.Select(f => f.Signal + "p" + f.Page));
        }
    }
}
