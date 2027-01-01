using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace researchcopilot
{
    // Account Risk Review: scores each business account against the commercial team's playbook (an Excel file
    // they write and own) and proves the playbook against hand-written test accounts before anything goes out.
    // The robot never invents weights; it only checks and applies the ones in the playbook.

    public class SignalDef
    {
        public string Name { get; set; }
        public string Source { get; set; }
        // "number" or "choice".
        public string Type { get; set; }
        public List<string> Allowed { get; set; } = new List<string>();
        // A number signal's range from "Allowed values" (e.g. "1-5", "1 to 5", "0..10"); null means any number.
        public double? Min { get; set; }
        public double? Max { get; set; }
        public bool Required { get; set; }
        public string Meaning { get; set; }
    }

    public class RuleDef
    {
        public string Id { get; set; }
        public string Signal { get; set; }
        // Stored as <=, <, >=, >, = ; written in the sheet as at most, under, at least, over, is ("is" is the only test for a choice).
        public string Test { get; set; }
        public string Value { get; set; }
        public int Points { get; set; }
        // When the rule fires, the account gets at least this tier whatever its points.
        public string AtLeastTier { get; set; }
        public string Why { get; set; }
        // What the account manager reads when the rule fires ("What it means" column). {signal} placeholders are
        // filled with the account's values; {contract_days_left:when} reads as "in 51 days" / "19 days ago".
        // Written by the commercial team, like the points. Empty means the robot shows Why.
        public string Insight { get; set; }
        // The checklist item for the review call ("To do" column), same placeholders. Empty means no checklist item.
        public string ToDo { get; set; }
        // "Replaces To do of" column: when this rule fires, these rules' checklist items are left out (their points still
        // count), so one situation gives the account manager one item. E.g. R11 (lapsed) replaces R1 and R2.
        public List<string> ReplacesToDo { get; set; } = new List<string>();
    }

    // A tier says what happens next. It carries no discount: pricing is decided by people in the review call.
    public class TierDef
    {
        public string Name { get; set; }
        public int FromPoints { get; set; }
        public string Action { get; set; }
    }

    public class Playbook
    {
        public string Path { get; set; }
        public List<SignalDef> Signals { get; set; } = new List<SignalDef>();
        public List<RuleDef> Rules { get; set; } = new List<RuleDef>();
        // Highest tier first.
        public List<TierDef> Tiers { get; set; } = new List<TierDef>();
        // Role -> the most discount that role may give without the business unit director. A reference line in the
        // brief only; the robot never proposes a discount.
        public Dictionary<string, double> Authority { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        // Problems found in the playbook itself. A flagged playbook is never used to score.
        public List<string> Flags { get; set; } = new List<string>();
    }

    public class Account
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Manager { get; set; }
        public string Role { get; set; }
        // Signal name -> value as read. A signal that is absent was not found.
        public Dictionary<string, string> Signals { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Test accounts only: the tier the commercial team expects, written by hand.
        public string ExpectedTier { get; set; }
        public string Note { get; set; }
    }

    public class RuleHit
    {
        public string Rule { get; set; }
        public int Points { get; set; }
        public string Why { get; set; }
        // The rule's "What it means", filled with this account's values.
        public string Insight { get; set; }
        // Where the signal came from (the Signals sheet's Source), shown next to the insight.
        public string Source { get; set; }
        // The rule's "To do", filled with this account's values; a checklist item for the review call.
        public string ToDo { get; set; }
        // A 0-point rule never changes the tier or the offer; the brief lists it under "Discuss on the call".
        public bool IsDiscussion => Points == 0;
    }

    public class RiskResult
    {
        public const string Scored = "SCORED";
        public const string NeedsHuman = "NEEDS_HUMAN";

        public string AccountId { get; set; }
        public string Name { get; set; }
        public string Manager { get; set; }
        public string Role { get; set; }
        public string Status { get; set; }
        public int Points { get; set; }
        public string Tier { get; set; }
        public string Action { get; set; }
        // The account manager's discount authority (Authority sheet), for the brief's reference line; null if the role is not listed.
        public double? DiscountAuthority { get; set; }
        public string FloorApplied { get; set; }
        public List<RuleHit> Hits { get; set; } = new List<RuleHit>();
        // Why the account went to a human instead of being scored.
        public List<string> Problems { get; set; } = new List<string>();
    }

    public class Mismatch
    {
        public string AccountId { get; set; }
        public string Name { get; set; }
        public string Expected { get; set; }
        public string Got { get; set; }
        public string Detail { get; set; }
    }

    public class PlaybookCheck
    {
        public string Playbook { get; set; }
        public string TestAccounts { get; set; }
        public bool Passed { get; set; }
        public List<string> Flags { get; set; } = new List<string>();
        public List<Mismatch> Mismatches { get; set; } = new List<Mismatch>();
        public List<RiskResult> Results { get; set; } = new List<RiskResult>();
    }

    public static class AccountRisk
    {
        public const string NeedsHumanTier = "Needs human";
        static readonly string[] Tests = { "<=", "<", ">=", ">", "=" };
        static readonly string[] AccountColumns = { "Account", "Name", "Account manager", "AM role", "Expected tier", "Note" };

        // ---------- Reading ----------

        public static Playbook LoadPlaybook(string path) => FromTables(Xlsx.ReadTables(path), path);

        // The same reading and checks from sheet tables already in memory (tests build small playbooks this way).
        public static Playbook FromTables(Dictionary<string, List<Dictionary<string, string>>> tables, string path = "")
        {
            var book = new Playbook { Path = path };
            List<Dictionary<string, string>> Sheet(string name)
            {
                if (tables.TryGetValue(name, out var t)) return t;
                book.Flags.Add("The playbook has no '" + name + "' sheet.");
                return new List<Dictionary<string, string>>();
            }

            foreach (var row in Sheet("Signals"))
            {
                var name = Cell(row, "Signal");
                if (name == "") { book.Flags.Add("Signals: a row has no signal name."); continue; }
                var type = Cell(row, "Type").ToLowerInvariant();
                var signal = new SignalDef
                {
                    Name = name,
                    Source = Cell(row, "Source"),
                    Type = type,
                    Allowed = Cell(row, "Allowed values").Split(',').Select(v => v.Trim()).Where(v => v != "").ToList(),
                    Required = IsYes(Cell(row, "Required")),
                    Meaning = Cell(row, "Meaning")
                };
                if (type != "number" && type != "choice")
                    book.Flags.Add("Signals: " + name + " has type '" + Cell(row, "Type") + "'. Use number or choice.");
                if (type == "choice" && signal.Allowed.Count == 0)
                    book.Flags.Add("Signals: " + name + " is a choice but lists no allowed values.");
                if (type == "number" && Cell(row, "Allowed values") != "")
                {
                    if (TryRange(Cell(row, "Allowed values"), out var lo, out var hi)) { signal.Min = lo; signal.Max = hi; }
                    else book.Flags.Add("Signals: " + name + " has allowed values '" + Cell(row, "Allowed values")
                        + "'. For a number, write a range like 1-5 or 0 to 10, or leave it empty.");
                }
                if (book.Signals.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    book.Flags.Add("Signals: " + name + " is listed twice.");
                book.Signals.Add(signal);
            }

            foreach (var row in Sheet("Tiers"))
            {
                var name = Cell(row, "Tier");
                if (name == "") { book.Flags.Add("Tiers: a row has no tier name."); continue; }
                if (!int.TryParse(Cell(row, "From points"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var from))
                    book.Flags.Add("Tiers: " + name + " starts at '" + Cell(row, "From points") + "', which is not a whole number.");
                book.Tiers.Add(new TierDef { Name = name, FromPoints = from, Action = Cell(row, "Action") });
            }
            book.Tiers = book.Tiers.OrderByDescending(t => t.FromPoints).ToList();

            foreach (var row in Sheet("Authority"))
            {
                var role = Cell(row, "Role");
                if (role == "") continue;
                var limitText = Cell(row, "Max discount %");
                if (!TryNumber(limitText, out var max) || max < 0 || max > 100)
                    book.Flags.Add("Authority: " + role + " may discount '" + limitText + "'. Use a number from 0 to 100.");
                else book.Authority[role] = max;
            }

            foreach (var row in Sheet("Rules"))
            {
                var id = Cell(row, "Rule");
                if (id == "") { book.Flags.Add("Rules: a row has no rule id."); continue; }
                var rule = new RuleDef
                {
                    Id = id,
                    Signal = Cell(row, "Signal"),
                    Test = NormaliseTest(Cell(row, "Test")),
                    Value = Cell(row, "Value"),
                    AtLeastTier = Cell(row, "At least tier"),
                    Why = Cell(row, "Why"),
                    Insight = Cell(row, "What it means"),
                    ToDo = Cell(row, "To do"),
                    ReplacesToDo = Cell(row, "Replaces To do of").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => x.Trim()).Where(x => x != "").ToList()
                };
                if (!int.TryParse(Cell(row, "Points"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var points))
                    book.Flags.Add("Rules: " + id + " gives '" + Cell(row, "Points") + "' points, which is not a whole number.");
                rule.Points = points;
                if (book.Rules.Any(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
                    book.Flags.Add("Rules: " + id + " is used twice.");
                book.Rules.Add(rule);
            }

            Validate(book);
            return book;
        }

        public static List<Account> LoadAccounts(string path, string sheet = "Accounts")
        {
            var tables = Xlsx.ReadTables(path);
            if (!tables.TryGetValue(sheet, out var rows))
                throw new InvalidOperationException(path + " has no '" + sheet + "' sheet.");

            var accounts = new List<Account>();
            foreach (var row in rows)
            {
                var account = new Account
                {
                    Id = Cell(row, "Account"),
                    Name = Cell(row, "Name"),
                    Manager = Cell(row, "Account manager"),
                    Role = Cell(row, "AM role"),
                    ExpectedTier = Cell(row, "Expected tier"),
                    Note = Cell(row, "Note")
                };
                // Every other column is a signal; an empty cell means the value was not found.
                foreach (var kv in row.Where(kv => !AccountColumns.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)))
                    if (kv.Value != "") account.Signals[kv.Key] = kv.Value;
                accounts.Add(account);
            }
            return accounts;
        }

        // ---------- Checking the playbook itself ----------

        static void Validate(Playbook book)
        {
            foreach (var rule in book.Rules)
                foreach (var other in rule.ReplacesToDo)
                    if (!book.Rules.Any(r => r.Id.Equals(other, StringComparison.OrdinalIgnoreCase)) || other.Equals(rule.Id, StringComparison.OrdinalIgnoreCase))
                        book.Flags.Add("Rules: " + rule.Id + " replaces the To do of '" + other + "', which is not another rule.");
            foreach (var rule in book.Rules)
            {
                var signal = FindSignal(book, rule.Signal);
                if (signal == null)
                {
                    book.Flags.Add("Rules: " + rule.Id + " uses signal '" + rule.Signal + "', which is not on the Signals sheet. Check the spelling.");
                    continue;
                }
                if (!Tests.Contains(rule.Test))
                    book.Flags.Add("Rules: " + rule.Id + " has test '" + rule.Test + "'. Use at most, under, at least, over, or is.");
                else if (signal.Type == "number" && !TryNumber(rule.Value, out _))
                    book.Flags.Add("Rules: " + rule.Id + " compares " + signal.Name + " with '" + rule.Value + "', which is not a number.");
                else if (signal.Type == "number" && signal.Min != null && !CanFire(rule.Test, Number(rule.Value), signal.Min.Value, signal.Max.Value))
                    book.Flags.Add("Rules: " + rule.Id + " tests " + signal.Name + " " + rule.Test + " " + rule.Value + ", but its allowed range is "
                        + Fmt(signal.Min.Value) + " to " + Fmt(signal.Max.Value) + ". The rule could never fire.");
                else if (signal.Type == "choice" && rule.Test != "=")
                    book.Flags.Add("Rules: " + rule.Id + " compares " + signal.Name + " by size, but it is a choice. Use is.");
                else if (signal.Type == "choice" && !signal.Allowed.Contains(rule.Value, StringComparer.OrdinalIgnoreCase))
                    book.Flags.Add("Rules: " + rule.Id + " checks " + signal.Name + " = '" + rule.Value + "', but the allowed values are "
                        + string.Join(", ", signal.Allowed) + ". The rule could never fire.");
                if (rule.AtLeastTier != "" && FindTier(book, rule.AtLeastTier) == null)
                    book.Flags.Add("Rules: " + rule.Id + " sets at least tier '" + rule.AtLeastTier + "', which is not on the Tiers sheet.");
                book.Flags.AddRange(InsightProblems(book, rule));
            }

            if (book.Tiers.Count < 2) book.Flags.Add("Tiers: the playbook needs at least two tiers.");
            if (book.Tiers.Count > 0 && book.Tiers.Last().FromPoints != 0)
                book.Flags.Add("Tiers: the lowest tier starts at " + book.Tiers.Last().FromPoints
                    + ", so an account with fewer points would get no tier. Start the lowest tier at 0.");
            foreach (var dup in book.Tiers.GroupBy(t => t.FromPoints).Where(g => g.Count() > 1))
                book.Flags.Add("Tiers: " + string.Join(" and ", dup.Select(t => t.Name)) + " both start at " + dup.Key + ".");
            foreach (var dup in book.Tiers.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                book.Flags.Add("Tiers: " + dup.Key + " is listed twice.");

            // An upper bound (every positive rule at once). A tier above even that can never be reached.
            var most = book.Rules.Where(r => r.Points > 0).Sum(r => r.Points);
            foreach (var tier in book.Tiers.Where(t => t.FromPoints > most))
                book.Flags.Add("Tiers: " + tier.Name + " starts at " + tier.FromPoints + " points, but even if every rule fired an account would score "
                    + most + ". No account can ever reach it.");
        }

        // ---------- Scoring ----------

        public static RiskResult Score(Playbook book, Account account)
        {
            if (book.Flags.Count > 0)
                throw new InvalidOperationException("The playbook has " + book.Flags.Count + " problem(s) and cannot be used: " + string.Join(" ", book.Flags));

            var result = new RiskResult { AccountId = account.Id, Name = account.Name, Manager = account.Manager, Role = account.Role };

            foreach (var signal in book.Signals)
            {
                if (!account.Signals.TryGetValue(signal.Name, out var value))
                {
                    if (signal.Required)
                        result.Problems.Add(signal.Name + " is missing" + (signal.Source != "" ? " (from " + signal.Source + ")" : "") + ".");
                    continue;
                }
                if (signal.Type == "number")
                {
                    if (!TryNumber(value, out var n))
                        result.Problems.Add(signal.Name + " is '" + value + "', which is not a number.");
                    else if (signal.Min != null && (n < signal.Min || n > signal.Max))
                        result.Problems.Add(signal.Name + " is " + value + ", outside its range " + Fmt(signal.Min.Value) + " to " + Fmt(signal.Max.Value) + ".");
                }
                if (signal.Type == "choice" && !signal.Allowed.Contains(value, StringComparer.OrdinalIgnoreCase))
                    result.Problems.Add(signal.Name + " is '" + value + "', not one of " + string.Join(", ", signal.Allowed) + ".");
            }
            if (result.Problems.Count > 0)
            {
                result.Status = RiskResult.NeedsHuman;
                result.Tier = NeedsHumanTier;
                result.Action = "A person checks this account by hand";
                return result;
            }

            foreach (var rule in book.Rules)
            {
                if (!account.Signals.TryGetValue(rule.Signal, out var value)) continue; // optional signal not available
                var ruleSignal = FindSignal(book, rule.Signal);
                if (!Fires(ruleSignal, rule, value)) continue;
                result.Hits.Add(new RuleHit
                {
                    Rule = rule.Id, Points = rule.Points, Why = rule.Why,
                    Insight = RenderInsight(rule, account), Source = ruleSignal.Source,
                    ToDo = string.IsNullOrEmpty(rule.ToDo) ? "" : Render(rule.ToDo, account)
                });
                result.Points += rule.Points;
            }

            // One situation, one checklist item: a rule that fired drops the To do of the rules it replaces.
            foreach (var hit in result.Hits.ToList())
                foreach (var other in book.Rules.First(r => r.Id == hit.Rule).ReplacesToDo)
                    foreach (var replaced in result.Hits.Where(h => h.Rule.Equals(other, StringComparison.OrdinalIgnoreCase)))
                        replaced.ToDo = "";

            var tier = book.Tiers.First(t => t.FromPoints <= result.Points);
            foreach (var hit in result.Hits)
            {
                var floor = FindTier(book, book.Rules.First(r => r.Id == hit.Rule).AtLeastTier);
                if (floor != null && floor.FromPoints > tier.FromPoints)
                {
                    tier = floor;
                    result.FloorApplied = hit.Rule + ": " + hit.Why;
                }
            }

            result.Status = RiskResult.Scored;
            result.Tier = tier.Name;
            result.Action = tier.Action;
            if (book.Authority.TryGetValue(account.Role ?? "", out var authority)) result.DiscountAuthority = authority;
            return result;
        }

        static bool Fires(SignalDef signal, RuleDef rule, string value)
        {
            if (signal.Type == "choice") return value.Equals(rule.Value, StringComparison.OrdinalIgnoreCase);
            var a = Number(value);
            var b = Number(rule.Value);
            switch (rule.Test)
            {
                case "<=": return a <= b;
                case "<": return a < b;
                case ">=": return a >= b;
                case ">": return a > b;
                default: return a == b;
            }
        }

        // ---------- Insights: the rule's advice in the account's own numbers ----------

        static readonly System.Text.RegularExpressions.Regex Placeholder =
            new System.Text.RegularExpressions.Regex(@"\{([^{}:]*)(?::([^{}]*))?\}");

        // A placeholder must name a signal on the Signals sheet; ":when" only works on a number (days).
        // An insight that names an unknown signal would reach the account manager with a hole in it, so it is
        // flagged like any other playbook mistake.
        public static List<string> InsightProblems(Playbook book, RuleDef rule)
        {
            var problems = TextProblems(book, rule.Id, "What it means", rule.Insight);
            problems.AddRange(TextProblems(book, rule.Id, "To do", rule.ToDo));
            return problems;
        }

        static List<string> TextProblems(Playbook book, string ruleId, string column, string text)
        {
            var problems = new List<string>();
            if (string.IsNullOrEmpty(text)) return problems;
            foreach (System.Text.RegularExpressions.Match m in Placeholder.Matches(text))
            {
                var name = m.Groups[1].Value.Trim();
                var format = m.Groups[2].Success ? m.Groups[2].Value.Trim() : "";
                var signal = FindSignal(book, name);
                if (signal == null)
                    problems.Add("Rules: " + ruleId + "'s '" + column + "' uses {" + name + "}, which is not a signal on the Signals sheet. Check the spelling.");
                else if (format != "" && !((format.Equals("when", StringComparison.OrdinalIgnoreCase) || format.Equals("ends", StringComparison.OrdinalIgnoreCase)) && signal.Type == "number"))
                    problems.Add("Rules: " + ruleId + "'s '" + column + "' writes {" + name + ":" + format + "}. The only formats are :when and :ends, on a number of days.");
            }
            var leftover = Placeholder.Replace(text, "");
            if (leftover.Contains("{") || leftover.Contains("}"))
                problems.Add("Rules: " + ruleId + "'s '" + column + "' has a { or } that does not close. Write placeholders as {signal_name}.");
            return problems;
        }

        // Falls back to Why when the text is empty, or when a placeholder names a signal this account has no value for
        // (an optional one, e.g. no complaint resolved yet), so the account manager never reads a sentence with a hole in it.
        public static string RenderInsight(RuleDef rule, Account account)
        {
            if (string.IsNullOrEmpty(rule.Insight)) return rule.Why;
            var missing = Placeholder.Matches(rule.Insight).Cast<System.Text.RegularExpressions.Match>()
                .Any(m => !account.Signals.ContainsKey(m.Groups[1].Value.Trim()));
            return missing ? rule.Why : Render(rule.Insight, account);
        }

        public static string Render(string text, Account account)
        {
            return Placeholder.Replace(text ?? "", m =>
            {
                var name = m.Groups[1].Value.Trim();
                // An optional signal can be absent (e.g. no complaint resolved yet); say so plainly.
                if (!account.Signals.TryGetValue(name, out var value)) return "not recorded";
                var format = m.Groups[2].Success ? m.Groups[2].Value.Trim().ToLowerInvariant() : "";
                if ((format == "when" || format == "ends") && TryNumber(value, out var days))
                {
                    var d = (int)Math.Round(days);
                    string Days(int n) => n + (n == 1 ? " day" : " days");
                    // :when  -> "in 51 days" / "today" / "19 days ago"
                    // :ends  -> "ends in 51 days" / "ends today" / "ended 19 days ago", so one sentence reads right either way
                    if (format == "when") return d == 0 ? "today" : d > 0 ? "in " + Days(d) : Days(-d) + " ago";
                    return d == 0 ? "ends today" : d > 0 ? "ends in " + Days(d) : "ended " + Days(-d) + " ago";
                }
                return value;
            });
        }

        // ---------- The proof: the playbook against hand-written test accounts ----------

        public static PlaybookCheck Check(string playbookPath, string testAccountsPath)
        {
            var book = LoadPlaybook(playbookPath);
            var check = new PlaybookCheck { Playbook = playbookPath, TestAccounts = testAccountsPath, Flags = book.Flags.ToList() };
            var accounts = LoadAccounts(testAccountsPath);
            foreach (var a in accounts.Where(a => a.ExpectedTier == ""))
                check.Flags.Add("Test account " + a.Id + " has no expected tier, so it proves nothing.");

            if (book.Flags.Count == 0)
            {
                foreach (var account in accounts)
                {
                    var result = Score(book, account);
                    check.Results.Add(result);
                    if (account.ExpectedTier == "") continue;

                    if (result.Tier.Equals(account.ExpectedTier, StringComparison.OrdinalIgnoreCase)) continue;
                    check.Mismatches.Add(new Mismatch
                    {
                        AccountId = account.Id,
                        Name = account.Name,
                        Expected = account.ExpectedTier,
                        Got = result.Tier,
                        Detail = Explain(result)
                    });
                }
            }

            check.Passed = check.Flags.Count == 0 && check.Mismatches.Count == 0;
            return check;
        }

        public static string Explain(RiskResult r)
        {
            if (r.Status == RiskResult.NeedsHuman) return "sent to a person: " + string.Join(" ", r.Problems);
            var rules = r.Hits.Count == 0 ? "no rule fired" : "from " + string.Join(", ", r.Hits.Select(h => h.Rule + " +" + h.Points));
            return r.Points + " points " + rules + (r.FloorApplied != null ? "; raised to " + r.Tier + " by " + r.FloorApplied : "");
        }

        // ---------- Small helpers ----------

        static string Cell(Dictionary<string, string> row, string header) => row.TryGetValue(header, out var v) ? v : "";

        static bool IsYes(string s) => new[] { "yes", "y", "true", "1" }.Contains(s.Trim().ToLowerInvariant());

        // The sheet uses words, because a cell starting with "=" turns into a formula in Excel. Symbols also work.
        static readonly Dictionary<string, string> TestWords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["at most"] = "<=", ["under"] = "<", ["less than"] = "<", ["at least"] = ">=", ["over"] = ">", ["more than"] = ">",
            ["is"] = "=", ["≤"] = "<=", ["≥"] = ">=", ["=="] = "="
        };

        static string NormaliseTest(string s)
        {
            var t = string.Join(" ", (s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return TestWords.TryGetValue(t, out var symbol) ? symbol : t.Replace(" ", "");
        }

        static bool TryNumber(string s, out double d) =>
            double.TryParse((s ?? "").Replace("%", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d);

        static double Number(string s) => TryNumber(s, out var d) ? d : double.NaN;

        static string Fmt(double d) => d.ToString(CultureInfo.InvariantCulture);

        static readonly System.Text.RegularExpressions.Regex Range = new System.Text.RegularExpressions.Regex(
            @"^\s*(?:between\s+)?(-?\d+(?:\.\d+)?)\s*(?:-|–|—|to|\.\.|and)\s*(-?\d+(?:\.\d+)?)\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        // "1-5", "1 to 5", "1–5", "0..10", "between 1 and 5", "-3650 to 3650".
        public static bool TryRange(string s, out double min, out double max)
        {
            min = max = 0;
            var m = Range.Match(s ?? "");
            if (!m.Success) return false;
            min = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            max = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            return min <= max;
        }

        // Whether any value in [min, max] passes the test against v.
        static bool CanFire(string test, double v, double min, double max)
        {
            switch (test)
            {
                case "<=": return min <= v;
                case "<": return min < v;
                case ">=": return max >= v;
                case ">": return max > v;
                default: return v >= min && v <= max;
            }
        }

        static SignalDef FindSignal(Playbook book, string name) =>
            book.Signals.FirstOrDefault(s => s.Name.Equals(name ?? "", StringComparison.OrdinalIgnoreCase));

        static TierDef FindTier(Playbook book, string name) =>
            string.IsNullOrEmpty(name) ? null : book.Tiers.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }
}
