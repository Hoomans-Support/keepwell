using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace researchcopilot
{
    // One account's outcome in an earlier review, as recorded at the time.
    public class PastReview
    {
        public string Quarter { get; set; }
        public string AccountId { get; set; }
        public string Name { get; set; }
        public string ReviewedOn { get; set; }
        public string Tier { get; set; }
        public int Points { get; set; }
        public List<string> Rules { get; set; } = new List<string>();
    }

    // How an account moved since its last review.
    public class ReviewChange
    {
        public const string Up = "UP", Down = "DOWN", Same = "SAME", First = "FIRST";
        public string AccountId { get; set; }
        public string Direction { get; set; }
        public string BeforeQuarter { get; set; }
        public string BeforeTier { get; set; }
        public int BeforePoints { get; set; }
        public string NowTier { get; set; }
        public int NowPoints { get; set; }
        public List<string> NewRules { get; set; } = new List<string>();
        public List<string> GoneRules { get; set; } = new List<string>();
        // One line for the brief and the review sheet, e.g. "Up from Check-in call (35) last quarter to Retention case (65)."
        public string Summary { get; set; }
        // The new warning signs, in the playbook's own words.
        public List<string> NewSigns { get; set; } = new List<string>();
    }

    // The review history workbook: one sheet per quarter ("2026-Q3"), one row per account. The robot appends a sheet
    // after each review and compares every account with the latest earlier sheet, so the business sees movement,
    // not just a snapshot. The robot never changes a past sheet.
    public static class ReviewHistory
    {
        public static Dictionary<string, Dictionary<string, PastReview>> Load(string path)
        {
            var quarters = new Dictionary<string, Dictionary<string, PastReview>>(StringComparer.OrdinalIgnoreCase);
            foreach (var sheet in Xlsx.ReadTables(path).Where(t => IsQuarter(t.Key)))
            {
                var rows = new Dictionary<string, PastReview>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in sheet.Value)
                {
                    var id = Cell(row, "Account");
                    if (id == "") continue;
                    int.TryParse(Cell(row, "Points"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var points);
                    rows[id] = new PastReview
                    {
                        Quarter = sheet.Key, AccountId = id, Name = Cell(row, "Name"), ReviewedOn = Cell(row, "Reviewed on"),
                        Tier = Cell(row, "Tier"), Points = points,
                        Rules = Cell(row, "Rules fired").Split(',').Select(r => r.Trim()).Where(r => r != "").ToList()
                    };
                }
                quarters[sheet.Key] = rows;
            }
            return quarters;
        }

        // The latest quarter before the given one ("2026-Q4" -> "2026-Q3"), or null when there is none.
        public static Dictionary<string, PastReview> Previous(Dictionary<string, Dictionary<string, PastReview>> history, string quarter)
        {
            var key = history.Keys.Where(q => string.Compare(q, quarter, StringComparison.OrdinalIgnoreCase) < 0)
                .OrderByDescending(q => q, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            return key == null ? null : history[key];
        }

        public static ReviewChange Compare(Playbook book, RiskResult now, PastReview before)
        {
            var change = new ReviewChange { AccountId = now.AccountId, NowTier = now.Tier, NowPoints = now.Points };
            if (before == null)
            {
                change.Direction = ReviewChange.First;
                change.Summary = "First review for this account.";
                return change;
            }
            change.BeforeQuarter = before.Quarter;
            change.BeforeTier = before.Tier;
            change.BeforePoints = before.Points;

            // Only scored rules count as warning signs; 0-point discussion rules are not movement.
            var nowRules = now.Hits.Where(h => !h.IsDiscussion).Select(h => h.Rule).ToList();
            change.NewRules = nowRules.Except(before.Rules, StringComparer.OrdinalIgnoreCase).ToList();
            change.GoneRules = before.Rules.Except(nowRules, StringComparer.OrdinalIgnoreCase).ToList();
            change.NewSigns = change.NewRules
                .Select(id => book.Rules.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase))?.Why)
                .Where(w => !string.IsNullOrEmpty(w)).ToList();

            var rankNow = Rank(book, now.Tier);
            var rankBefore = Rank(book, before.Tier);
            change.Direction = rankNow > rankBefore ? ReviewChange.Up : rankNow < rankBefore ? ReviewChange.Down : ReviewChange.Same;

            var was = before.Tier + " (" + before.Points + ")";
            var isNow = now.Tier + (now.Status == RiskResult.Scored ? " (" + now.Points + ")" : "");
            change.Summary = change.Direction == ReviewChange.Up ? "Up from " + was + " in " + before.Quarter + " to " + isNow + "."
                : change.Direction == ReviewChange.Down ? "Down from " + was + " in " + before.Quarter + " to " + isNow + "."
                : "Same tier as " + before.Quarter + ": " + isNow + (now.Points != before.Points ? ", was " + before.Points + " points." : ".");
            return change;
        }

        // Higher tier = higher rank. "Needs human" ranks above everything: a person has to look at it.
        static int Rank(Playbook book, string tier)
        {
            if (tier == AccountRisk.NeedsHumanTier) return int.MaxValue;
            var t = book.Tiers.FirstOrDefault(x => x.Name.Equals(tier ?? "", StringComparison.OrdinalIgnoreCase));
            return t == null ? -1 : t.FromPoints;
        }

        static bool IsQuarter(string name) =>
            name.Length == 7 && char.IsDigit(name[0]) && name.Substring(4, 2).Equals("-Q", StringComparison.OrdinalIgnoreCase);

        static string Cell(Dictionary<string, string> row, string header) => row.TryGetValue(header, out var v) ? v : "";
    }
}
