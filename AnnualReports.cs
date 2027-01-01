using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace researchcopilot
{
    // Annual-report scan for listed customers (added 15 Nov). The commercial team writes the signals in
    // samples/account_risk/report_signals.xlsx (sheet "Signals": Signal, Kind, Look for, What it means, Suggested next step),
    // like the playbook. The robot fetches each listed customer's annual report from the disclosures page, reads it page by
    // page, and every sentence that contains a "Look for" phrase becomes a note with its page number. No AI and no scoring:
    // the notes never change points or tiers; they sit beside the account as talking points (Opportunity or Watch).
    public static class AnnualReports
    {
        public const string SignalsPath = "samples/account_risk/report_signals.xlsx";
        public const string NotesPath = "output/account_risk/annual_report_notes.json";
        public const string DownloadDir = "output/account_risk/reports";

        public class Signal
        {
            public string Id { get; set; }
            public string Kind { get; set; }
            public List<string> LookFor { get; set; } = new();
            public string Meaning { get; set; }
            public string NextStep { get; set; }
        }

        public class Finding
        {
            public string Signal { get; set; }
            public string Kind { get; set; }
            public int Page { get; set; }
            public string Phrase { get; set; }
            public string Sentence { get; set; }
            public string Meaning { get; set; }
            public string NextStep { get; set; }
        }

        public class AccountNotes
        {
            public string AccountId { get; set; }
            public string Company { get; set; }
            public bool Listed { get; set; }
            public string Report { get; set; }          // file name of the report read, or null
            public int Pages { get; set; }
            public string Status { get; set; }          // "read", "no public filings", "not found", "unreadable: ..."
            public List<Finding> Findings { get; set; } = new();
        }

        // A listed Indonesian company carries "Tbk" (Terbuka) at the end of its name.
        public static bool IsListed(string company) =>
            !string.IsNullOrWhiteSpace(company) && Regex.IsMatch(company.Trim(), @"\bTbk\.?$", RegexOptions.IgnoreCase);

        public static List<Signal> LoadSignals(string path = SignalsPath)
        {
            var tables = Xlsx.ReadTables(PipelineSteps.Resolve(path));
            if (!tables.TryGetValue("Signals", out var rows)) throw new InvalidDataException("report_signals.xlsx has no 'Signals' sheet.");
            var list = new List<Signal>();
            foreach (var r in rows)
            {
                string Get(string k) => r.TryGetValue(k, out var v) ? (v ?? "").Trim() : "";
                var id = Get("Signal");
                if (id == "") continue;
                var kind = Get("Kind");
                if (kind != "Opportunity" && kind != "Watch") throw new InvalidDataException("Signal " + id + ": Kind must be Opportunity or Watch, not '" + kind + "'.");
                var look = Get("Look for").Split(';').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
                if (look.Count == 0) throw new InvalidDataException("Signal " + id + ": 'Look for' is empty.");
                list.Add(new Signal { Id = id, Kind = kind, LookFor = look, Meaning = Get("What it means"), NextStep = Get("Suggested next step") });
            }
            if (list.Select(s => s.Id).Distinct().Count() != list.Count) throw new InvalidDataException("report_signals.xlsx: a Signal id is used twice.");
            return list;
        }

        // Sentences of one page: PDF text breaks lines mid-sentence, so lines are joined first. A short line that doesn't
        // end in punctuation is a heading ("Strategy and plans for 2026 to 2027") and stands on its own, so it never
        // glues onto the first sentence under it. Wrapped lines inside a paragraph are full width, so they are not mistaken.
        public static List<string> Sentences(string pageText)
        {
            var lines = (pageText ?? "").Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)
                .Select(l => l.Length < 60 && !Regex.IsMatch(l, @"[.!?,;:]$") && char.IsUpper(l[0]) ? l + "." : l);
            var flat = Regex.Replace(string.Join(" ", lines), @"\s+", " ").Trim();
            if (flat.Length == 0) return new List<string>();
            return Regex.Split(flat, @"(?<=[.!?])\s+(?=[A-Z0-9""'(])").Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        }

        // Real annual reports are bilingual and full of tables, timelines and bullet fragments. Only clean English prose is
        // quoted: a sentence of sensible length that ends with a full stop, no bullet, mostly letters, and not the
        // Indonesian half of a bilingual column.
        static readonly HashSet<string> IdWords = new(StringComparer.OrdinalIgnoreCase)
            { "dan", "yang", "untuk", "dengan", "di", "dari", "dalam", "pada", "ini", "sebagai", "tahun", "gerai", "gudang", "perseroan", "entitas", "menjadi", "telah" };
        public static bool IsProse(string s)
        {
            if (s.Length < 30 || s.Length > 420 || !s.EndsWith(".") || s.Contains('•') || !char.IsUpper(s[0])) return false;
            var letters = s.Count(char.IsLetter);
            if (letters < s.Length * 0.6) return false;
            var words = Regex.Matches(s, @"[A-Za-z]+").Select(m => m.Value).ToList();
            if (words.Count < 7 || words.Count(w => IdWords.Contains(w)) >= 2) return false;
            // a real English sentence has function words; a Title Case table heading or caption doesn't
            if (words.Count(w => EnWords.Contains(w)) < 2) return false;
            return words.Skip(1).Count(w => char.IsUpper(w[0])) <= (words.Count - 1) * 0.6;
        }
        static readonly Regex Setback = new(@"\b(declin\w*|decreas\w*|fell|fall\w*|lower|loss(es)?|non-renewal\w*|impair\w*|weak\w*|drop\w*|churn\w*|terminat\w*|consolidation|downturn|negative|slow\w*|challeng\w*|risk\w*|pressure\w*)\b", RegexOptions.IgnoreCase);
        static readonly HashSet<string> EnWords = new(StringComparer.OrdinalIgnoreCase)
            { "the", "we", "our", "will", "is", "are", "was", "were", "has", "have", "of", "to", "by", "in", "its", "this", "with", "for", "a", "an", "at", "on" };

        // PDF line breaks sometimes leave a stray full stop between two lowercase words ("mobile network. operators").
        // A hyphenated word split across lines comes out as "next- generation".
        public static string Clean(string sentence) =>
            Regex.Replace(Regex.Replace(sentence ?? "", @"(?<=[a-z,])\. (?=[a-z])", " "), @"(?<=[A-Za-z])- (?=[a-z])", "-");

        // Keeps the first of two notes that state the same figures (a report repeats its headline numbers).
        public static List<Finding> DropRepeats(IEnumerable<Finding> found)
        {
            // Figures, not years: "1,280", "36,247", "185,000"; two notes sharing one of these (4+ characters) or two
            // smaller ones say the same thing.
            static HashSet<string> Figures(string s) => Regex.Matches(s, @"\d[\d.,]*\d|\d").Select(m => m.Value)
                .Where(v => !Regex.IsMatch(v, @"^(19|20)\d\d$") && v.Length >= 3).ToHashSet();
            var kept = new List<Finding>();
            foreach (var f in found)
            {
                var mine = Figures(f.Sentence);
                if (mine.Count > 0 && kept.Any(k => { var shared = Figures(k.Sentence).Intersect(mine).ToList(); return shared.Any(v => v.Length >= 4) || shared.Count >= 2; })) continue;
                kept.Add(f);
            }
            return kept;
        }

        // pages[0] is page 1. One finding per signal per sentence (the first phrase that matched), clean prose only,
        // and at most maxPerSignal quotes per signal (the earliest pages), so a long report gives a short, readable list.
        public static List<Finding> Scan(IList<string> pages, IList<Signal> signals, int maxPerSignal = 2)
        {
            var found = new List<Finding>();
            for (var p = 0; p < pages.Count; p++)
                foreach (var sentence in Sentences(pages[p]).Where(IsProse))
                    foreach (var s in signals)
                    {
                        if (found.Count(f => f.Signal == s.Id) >= maxPerSignal) continue;
                        var phrase = s.LookFor.FirstOrDefault(ph => sentence.IndexOf(ph, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (phrase == null) continue;
                        // An Opportunity is never quoted from a sentence that also reports a setback: a growth phrase next
                        // to "declined" or "non-renewal" is not a growth story, and these are real companies' words.
                        if (s.Kind == "Opportunity" && Setback.IsMatch(sentence)) continue;
                        found.Add(new Finding { Signal = s.Id, Kind = s.Kind, Page = p + 1, Phrase = phrase, Sentence = Clean(sentence), Meaning = s.Meaning, NextStep = s.NextStep });
                    }
            return DropRepeats(found);
        }

        // The notes file other pages read (dashboard). Keyed by account id.
        public static Dictionary<string, AccountNotes> LoadNotes(string path = NotesPath)
        {
            var full = PipelineSteps.Resolve(path);
            if (!File.Exists(full)) return new Dictionary<string, AccountNotes>();
            var list = System.Text.Json.JsonSerializer.Deserialize<List<AccountNotes>>(File.ReadAllText(full),
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<AccountNotes>();
            return list.Where(n => n.AccountId != null).ToDictionary(n => n.AccountId);
        }
    }
}
