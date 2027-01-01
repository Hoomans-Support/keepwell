using System;
using System.Activities;
using System.Collections.Generic;
using UiPath.PDF.Activities;

namespace researchcopilot
{
    // Reads a PDF page by page with UiPath's own PDF activities (Get PDF Page Count, Read PDF Text), so every annual-report
    // note can say which page it came from. Only the first maxPages are read: the plans and the directors' letters sit at
    // the front of an annual report, and a 400-page report would otherwise take minutes.
    public static class PdfText
    {
        public static int PageCount(string path) =>
            Convert.ToInt32(WorkflowInvoker.Invoke(new UiPath.PDF.Activities.PDF.GetPDFPageCount { FileName = path })["PageCount"]);

        public static List<string> Pages(string path, int maxPages = 60)
        {
            var pages = new List<string>();
            var count = PageCount(path);
            for (var p = 1; p <= Math.Min(count, maxPages); p++)
                pages.Add(WorkflowInvoker.Invoke(new ReadPDFText { FileName = path, Range = p.ToString() })["Text"] as string ?? "");
            return pages;
        }
    }
}
