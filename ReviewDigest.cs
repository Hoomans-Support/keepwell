using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace researchcopilot
{
    // One email to the director per review run instead of one per account (owner's call, 17 Nov). The quarterly run
    // starts a digest with the accounts it queued; every review job adds its account's outcome (call booked, no action,
    // a person takes it, waiting for answers); the job that adds the last one sends the digest, with every brief
    // attached. A review that belongs to no open digest (a complaint, or an account that answers after the digest went)
    // sends its own brief email as before. Review jobs run one at a time (queue trigger, at most 1 job), so the file
    // needs no locking.
    public static class ReviewDigest
    {
        public const string Dir = "output/account_risk/digests";

        public class Entry
        {
            public string Account { get; set; }
            public string Company { get; set; }
            public string Kind { get; set; }      // call, noaction, person, waiting
            public string Tier { get; set; }
            public string Manager { get; set; }
            public string Call { get; set; }      // "Thu 19 Nov 09:00-09:30" or the booking line
            public string CallLink { get; set; }
            public string Brief { get; set; }     // PDF path (or HTML when no PDF printer)
            public string Note { get; set; }      // why a person takes it, or what the robot is waiting for
        }

        class State
        {
            public string Trigger { get; set; }
            public string Quarter { get; set; }
            public List<string> Expected { get; set; } = new List<string>();
            public List<Entry> Entries { get; set; } = new List<Entry>();
            public bool Sent { get; set; }
        }

        static string PathFor(string trigger, string quarter) =>
            Dir + "/" + Regex.Replace((quarter + "_" + trigger).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-') + ".json";

        static State Read(string trigger, string quarter)
        {
            var p = PipelineSteps.Resolve(PathFor(trigger, quarter));
            return File.Exists(p) ? JsonSerializer.Deserialize<State>(File.ReadAllText(p)) : null;
        }

        static void Save(State s)
        {
            var p = PipelineSteps.Resolve(PathFor(s.Trigger, s.Quarter));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        }

        // The quarterly run: a new digest for the accounts it is about to queue (replaces an older one for the same run).
        public static void Start(string trigger, string quarter, IEnumerable<string> accounts) =>
            Save(new State { Trigger = trigger, Quarter = quarter, Expected = accounts.Distinct().ToList() });

        // True when this account belongs to an open digest, so the review job should not send its own email.
        public static bool Collects(string trigger, string quarter, string account)
        {
            var s = Read(trigger, quarter);
            return s != null && !s.Sent && s.Expected.Contains(account);
        }

        // Adds the account's outcome. Returns the finished digest (every expected account in) while it is complete and
        // not yet sent, so the caller sends it and then calls MarkSent; null otherwise. (Marked only after a successful
        // send: if Gmail fails, the queue retries the item and the digest is sent then.)
        public static (string Trigger, string Quarter, List<Entry> Entries)? Add(string trigger, string quarter, Entry e)
        {
            var s = Read(trigger, quarter);
            if (s == null || s.Sent || !s.Expected.Contains(e.Account)) return null;
            s.Entries.RemoveAll(x => x.Account == e.Account);
            s.Entries.Add(e);
            var complete = s.Expected.All(a => s.Entries.Any(x => x.Account == a));
            Save(s);
            return complete ? (s.Trigger, s.Quarter, s.Entries.OrderBy(x => Order(x.Kind)).ThenBy(x => x.Account).ToList()) : ((string, string, List<Entry>)?)null;
        }

        public static void MarkSent(string trigger, string quarter)
        {
            var s = Read(trigger, quarter);
            if (s == null) return;
            s.Sent = true;
            Save(s);
        }

        static int Order(string kind) => kind switch { "call" => 0, "person" => 1, "waiting" => 2, _ => 3 };
    }
}
