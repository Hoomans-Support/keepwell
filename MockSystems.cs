using System;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace researchcopilot
{
    // Builds the two mock systems (Arunika Accounts, Arunika Tickets) as local pages from samples/account_risk/mock_systems.json.
    // The data file is the systems' own database; the robot never reads it, only the pages on screen.
    public static class MockSystems
    {
        public class Pages
        {
            public string Crm { get; set; }
            public string ServiceDesk { get; set; }
            public string AsOf { get; set; }
        }

        public static Pages Write(string dataPath, string outDir)
        {
            var json = File.ReadAllText(PipelineSteps.Resolve(dataPath));
            using var doc = JsonDocument.Parse(json); // fails loudly on a broken data file
            var asOfIso = doc.RootElement.GetProperty("asOf").GetString();
            var asOf = DateTime.ParseExact(asOfIso, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d MMM yyyy", CultureInfo.InvariantCulture);

            var dir = PipelineSteps.Resolve(outDir);
            Directory.CreateDirectory(dir);
            var pages = new Pages { Crm = Path.Combine(dir, "crm.html"), ServiceDesk = Path.Combine(dir, "service_desk.html"), AsOf = asOfIso };
            File.WriteAllText(pages.Crm, MockSystemsTemplate.Page(MockSystemsTemplate.Crm, json, asOf));
            File.WriteAllText(pages.ServiceDesk, MockSystemsTemplate.Page(MockSystemsTemplate.ServiceDesk, json, asOf));
            return pages;
        }
    }
}
