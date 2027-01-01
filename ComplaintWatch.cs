using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace researchcopilot
{
    // The complaint side of the review (build item 9): the robot watches Arunika Tickets' "complaints logged today",
    // reads the account's tickets for each new complaint, and re-scores it with the account manager's answers from the
    // last review (ComplaintTrigger). Only when the playbook says the complaint changes something does the account go
    // into the review queue; otherwise it is recorded and waits for the quarter.
    public static class ComplaintWatch
    {
        public static TriggerDecision Decide(BriefInput lastReview, List<ServiceTicket> ticketsNow, string asOf, string ticket)
        {
            if (lastReview.Result.Status != RiskResult.Scored)
                return new TriggerDecision
                {
                    NeedsReview = false, Before = lastReview.Result, After = lastReview.Result,
                    Reason = ticket + ": recorded. " + lastReview.Result.AccountId + " is already with a person (" + string.Join(" ", lastReview.Result.Problems) + ")"
                };
            // Fresh Arunika Tickets numbers; the contract date and the account manager's answers stay as last reviewed.
            var fresh = MockSystemsData.Signals(null, ticketsNow, asOf);
            return ComplaintTrigger.Check(lastReview.Book, lastReview.Account, fresh, ticket);
        }

        // "3 Sep 2026" (as Arunika Tickets shows dates) -> "2026-09-03"; empty stays empty.
        public static string IsoDate(string shown)
        {
            if (string.IsNullOrWhiteSpace(shown)) return "";
            return DateTime.ParseExact(shown.Trim(), "d MMM yyyy", CultureInfo.InvariantCulture).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        // ---------- Which complaints the robot has already handled ----------

        public static HashSet<string> Seen(string seenPath)
        {
            var full = PipelineSteps.Resolve(seenPath);
            if (!File.Exists(full)) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return new HashSet<string>(JsonSerializer.Deserialize<List<string>>(File.ReadAllText(full)) ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
        }

        public static void MarkSeen(string seenPath, IEnumerable<string> tickets)
        {
            var all = Seen(seenPath);
            foreach (var t in tickets) all.Add(t);
            var full = PipelineSteps.Resolve(seenPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, JsonSerializer.Serialize(all.OrderBy(x => x, StringComparer.Ordinal).ToList(), new JsonSerializerOptions { WriteIndented = true }));
        }

        // ---------- The review queue (a file until the Orchestrator queue exists, build item 10) ----------

        // Same shape as review_queue_demo.json, so the review run can take it as its queue. Returns false when that
        // complaint is already queued (the robot never queues the same complaint twice).
        public static bool Enqueue(string queuePath, string quarter, string account, string trigger, string reason, string addedAt)
        {
            var full = PipelineSteps.Resolve(queuePath);
            var root = File.Exists(full) ? JsonNode.Parse(File.ReadAllText(full)).AsObject()
                : new JsonObject { ["about"] = "Reviews queued by the complaint watcher. Same shape as review_queue_demo.json.", ["quarter"] = quarter, ["items"] = new JsonArray() };
            var items = root["items"].AsArray();
            if (items.Any(i => (string)i["account"] == account && (string)i["trigger"] == trigger)) return false;
            items.Add(new JsonObject { ["account"] = account, ["trigger"] = trigger, ["reason"] = reason, ["addedAt"] = addedAt });
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            return true;
        }
    }
}
