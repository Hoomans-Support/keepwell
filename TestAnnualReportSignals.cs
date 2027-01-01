using System.Collections.Generic;
using System.Linq;
using UiPath.CodedWorkflows;

namespace researchcopilot
{
    // The annual-report scan finds the commercial team's phrases sentence by sentence, says which page each came from,
    // never scores anything, and only applies to listed (Tbk) companies.
    public class TestAnnualReportSignals : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            // GIVEN the commercial team's signals sheet
            var signals = AnnualReports.LoadSignals();
            testing.VerifyExpression(signals.Count >= 6 && signals.Any(s => s.Kind == "Opportunity") && signals.Any(s => s.Kind == "Watch"),
                "The signals sheet should load, with Opportunity and Watch signals; got " + signals.Count);

            // WHEN a growing retailer's report is scanned (text as the PDF gives it: lines broken mid-sentence)
            var healthy = new List<string> {
                "Message from the President Director\nOur customers came back to stores in record numbers in 2025.",
                // full-width lines wrap at ~90 characters, as in the real PDFs; the heading is a short line without a full stop
                "Strategy and plans for 2026 to 2027\nWe will open 40 new stores in 2026 and 2027, mostly in Sumatra and Kalimantan. A new\ndistribution centre in Surabaya will open in early 2027 to serve eastern Indonesia.\nEvery store will get self-checkout and digital signage by the end of 2026." };
            var f = AnnualReports.Scan(healthy, signals);
            foreach (var x in f) Log(x.Signal + " p" + x.Page + ": " + x.Sentence);
            // THEN each growth plan is found once, on page 2, with the whole sentence, and nothing to watch
            testing.VerifyExpression(f.Any(x => x.Signal == "O1" && x.Page == 2 && x.Sentence == "We will open 40 new stores in 2026 and 2027, mostly in Sumatra and Kalimantan."),
                "O1 should quote the new-stores sentence from page 2, joined across the line break");
            testing.VerifyExpression(f.Any(x => x.Signal == "O2" && x.Sentence.StartsWith("A new distribution centre in Surabaya")), "O2 should find the distribution centre");
            testing.VerifyExpression(f.Any(x => x.Signal == "O7"), "O7 should find self-checkout and signage");
            testing.VerifyExpression(f.All(x => x.Kind == "Opportunity"), "A healthy report should give no Watch notes");
            testing.VerifyExpression(f.Select(x => x.Signal + x.Sentence).Distinct().Count() == f.Count, "No signal should be reported twice for the same sentence");

            // WHEN a report has warning phrases, in any capitalisation
            var watch = new List<string> { "The Board approved a COST REDUCTION programme. In October we appointed a new Chief Financial Officer.", "Our telecommunications contracts will go to a re-tender in 2026." };
            var w = AnnualReports.Scan(watch, signals);
            // THEN each is a Watch note with its page
            testing.VerifyExpression(w.Any(x => x.Signal == "W1" && x.Page == 1) && w.Any(x => x.Signal == "W2" && x.Page == 1) && w.Any(x => x.Signal == "W3" && x.Page == 2),
                "W1 and W2 should be found on page 1 and W3 on page 2; got " + string.Join(", ", w.Select(x => x.Signal + "p" + x.Page)));

            // AND the noise of a real bilingual report (timelines, bullets, the Indonesian column, table headings) is never quoted
            var noisy = new List<string> { "2023 • Pembukaan gudang di Madiun untuk memperkuat jaringan distribusi; • Warehouse development for Rembang area; • 15,400+ stores are operating.\nLogistics and warehouse; 2.\nPerdagangan dan Penyimpanan Warehouse and Storage." };
            var n = AnnualReports.Scan(noisy, signals);
            testing.VerifyExpression(n.Count == 0, "Bullets, table headings and the Indonesian column should not be quoted; got " + string.Join(" | ", n.Select(x => x.Sentence)));
            // AND an opportunity is never quoted from a sentence that also reports a setback (these are real companies' words)
            var mixed = new List<string> { "Net tenancies declined after non-renewals, although we completed new site builds in Java. During the year we completed new site builds across Sumatra and Kalimantan." };
            var mx = AnnualReports.Scan(mixed, signals);
            testing.VerifyExpression(mx.Count(x => x.Signal == "O8") == 1 && mx.All(x => !x.Sentence.Contains("declined")),
                "Only the clean growth sentence should be quoted; got " + string.Join(" | ", mx.Select(x => x.Sentence)));
            // AND PDF line-break full stops are cleaned, and a figure the report repeats is quoted once
            testing.VerifyExpression(AnnualReports.Clean("As a trusted partner to Indonesia's mobile network. operators, we grew.") == "As a trusted partner to Indonesia's mobile network operators, we grew.",
                "A stray full stop between lowercase words should be removed");
            var rep = AnnualReports.Scan(new List<string> { "During the year, we added 1,280 gross tenancies across Java.", "", "In 2025, the Company added a total of 1,280 gross tenancies to our portfolio." }, signals);
            testing.VerifyExpression(rep.Count(x => x.Sentence.Contains("1,280")) == 1 && rep.First().Page == 1, "The repeated 1,280 tenancies should be quoted once, from page 1");
            // AND a long report gives at most two quotes per signal
            var many = new List<string> { string.Join(" ", Enumerable.Range(1, 6).Select(i => "In " + (2020 + i) + " we opened many new stores across the island of Java and Bali.")) };
            testing.VerifyExpression(AnnualReports.Scan(many, signals).Count(x => x.Signal == "O1") == 2, "At most two quotes per signal");

            // AND only listed companies are scanned
            testing.VerifyExpression(AnnualReports.IsListed("PT Mutiara Retail Nusantara Tbk") && AnnualReports.IsListed("PT Harmoni Property Tbk.")
                && !AnnualReports.IsListed("PT Pelita Niaga Digital") && !AnnualReports.IsListed("PT Tbk Holdings Indonesia"),
                "Only names ending in Tbk are listed");
            Log("Annual-report signals: " + f.Count + " opportunity notes on the healthy report, " + w.Count + " watch notes on the test report.");
        }
    }
}
