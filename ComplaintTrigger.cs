using System;
using System.Collections.Generic;
using System.Linq;

namespace researchcopilot
{
    public class TriggerDecision
    {
        public bool NeedsReview { get; set; }
        // Why, in one line: what the new complaint changed, or why it is only recorded.
        public string Reason { get; set; }
        public RiskResult Before { get; set; }
        public RiskResult After { get; set; }
        // Scored rules the complaint made fire that did not fire before.
        public List<string> NewRules { get; set; } = new List<string>();
    }

    // A new complaint in Arunika Tickets does not mean a new questionnaire. The robot re-scores the account with the
    // fresh Arunika Tickets numbers and the account manager's answers from the last review. Only if that changes the
    // outcome (a new scored rule fires, or the tier goes up) does the account go into the review queue; otherwise the
    // complaint is recorded and waits for the quarter. The playbook decides when people get interrupted.
    public static class ComplaintTrigger
    {
        public static TriggerDecision Check(Playbook book, Account lastReviewed, IDictionary<string, string> freshSystemSignals, string ticket)
        {
            var before = AccountRisk.Score(book, lastReviewed);
            var updated = new Account
            {
                Id = lastReviewed.Id, Name = lastReviewed.Name, Manager = lastReviewed.Manager, Role = lastReviewed.Role,
                Signals = new Dictionary<string, string>(lastReviewed.Signals, StringComparer.OrdinalIgnoreCase)
            };
            foreach (var kv in freshSystemSignals) updated.Signals[kv.Key] = kv.Value;
            var after = AccountRisk.Score(book, updated);

            var decision = new TriggerDecision { Before = before, After = after };
            decision.NewRules = after.Hits.Where(h => !h.IsDiscussion).Select(h => h.Rule)
                .Except(before.Hits.Select(h => h.Rule), StringComparer.OrdinalIgnoreCase).ToList();

            if (after.Status == RiskResult.NeedsHuman)
            {
                decision.NeedsReview = true;
                decision.Reason = ticket + ": the account can no longer be scored (" + string.Join(" ", after.Problems) + "). A person checks it.";
                return decision;
            }

            var tierUp = Rank(book, after.Tier) > Rank(book, before.Tier);
            if (decision.NewRules.Count == 0 && !tierUp)
            {
                decision.NeedsReview = false;
                decision.Reason = ticket + ": recorded. The outcome stays " + after.Tier + " (" + after.Points + " points); no new warning sign, so the account manager is not asked now.";
                return decision;
            }

            decision.NeedsReview = true;
            var fired = string.Join(", ", decision.NewRules.Select(id =>
            {
                var hit = after.Hits.First(h => h.Rule == id);
                return id + " (+" + hit.Points + ": " + hit.Why + ")";
            }));
            decision.Reason = ticket + ": " + (fired == "" ? "" : fired + ". ")
                + (tierUp ? before.Tier + " → " + after.Tier + "." : "Stays " + after.Tier + ", " + before.Points + " → " + after.Points + " points.")
                + " Review queued: the account manager gets the complaint questions.";
            return decision;
        }

        static int Rank(Playbook book, string tier) =>
            book.Tiers.FirstOrDefault(t => t.Name.Equals(tier ?? "", StringComparison.OrdinalIgnoreCase))?.FromPoints ?? -1;
    }
}
