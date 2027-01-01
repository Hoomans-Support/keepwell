using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace researchcopilot
{
    // What the robot types into an account's "Account review" panel in Arunika Accounts.
    public class CrmEntry
    {
        public string AccountId { get; set; }
        // False when the account is not in the CRM: nothing to write to, a person deals with it.
        public bool InCrm { get; set; }
        public string Quarter { get; set; }
        public string Status { get; set; }
        public string NextStep { get; set; }
        // yyyy-MM-dd, or empty when the tier has no call.
        public string CallBy { get; set; }
        public string Brief { get; set; }
        // The status radio button on the page (#rv-status-retention-case).
        public string RadioId { get; set; }
    }

    // The CRM write-back (build item 7): every account's review outcome goes back into the system the sales team
    // already works in, so nobody has to look for it in a separate report.
    public static class CrmWriteBack
    {
        public const string NeedsAPerson = "Needs a person";

        public static CrmEntry Entry(BriefInput i, string quarter)
        {
            var r = i.Result;
            var book = i.Book;
            var scored = r.Status == RiskResult.Scored;
            var call = scored && r.Tier != book.Tiers.Last().Name;
            var days = call ? CallByDays(r.Action) : null;
            var status = scored ? r.Tier : NeedsAPerson;
            return new CrmEntry
            {
                AccountId = r.AccountId, InCrm = i.Crm != null, Quarter = quarter, Status = status,
                NextStep = ReviewWorkbook.NextStep(i, book),
                CallBy = days == null ? "" : DateTime.ParseExact(i.PreparedOn, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(days.Value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Brief = call ? r.AccountId + "_brief.pdf" : "none",
                RadioId = "rv-status-" + Slug(status)
            };
        }

        // "within a week" -> 7, "within 2 weeks" -> 14, "within 3 days" -> 3; null when the action names no deadline.
        public static int? CallByDays(string action)
        {
            var m = Regex.Match(action ?? "", @"within\s+(a|an|one|\d+)\s+(day|week)s?", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            var n = int.TryParse(m.Groups[1].Value, out var x) ? x : 1;
            return m.Groups[2].Value.Equals("week", StringComparison.OrdinalIgnoreCase) ? n * 7 : n;
        }

        // Same as the page's slug(): lower case, anything else becomes a dash.
        public static string Slug(string s) => Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
    }
}
