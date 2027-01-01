using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace researchcopilot
{
    // Rule-based QRE parser. No LLM: anything it cannot read becomes a flag for the researcher.
    public static class QreParser
    {
        public static readonly string[] SupportedTypes = { "NUMERIC", "SINGLE", "MULTI", "OPEN" };

        public static List<string> ReadParagraphs(string docxPath)
        {
            using var zip = ZipFile.OpenRead(docxPath);
            var entry = zip.GetEntry("word/document.xml");
            if (entry == null) throw new InvalidDataException("Not a Word document: word/document.xml missing");
            using var stream = entry.Open();
            var doc = XDocument.Load(stream);
            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            var lines = new List<string>();
            foreach (var p in doc.Descendants(w + "p"))
            {
                var text = string.Concat(p.Descendants(w + "t").Select(t => t.Value)).Trim();
                if (text.Length > 0) lines.Add(text);
            }
            return lines;
        }

        public static SurveySpec Parse(string docxPath)
        {
            var lines = ReadParagraphs(docxPath);
            var spec = new SurveySpec
            {
                Source = Path.GetFileName(docxPath),
                Title = lines.Count > 0 ? lines[0] : "Untitled"
            };

            SurveyQuestion current = null;
            string sectionTeam = null;
            foreach (var line in lines.Skip(1))
            {
                // Everything after this marker (revision notes, change logs) is not part of the questionnaire.
                if (Regex.IsMatch(line, @"^END OF QUESTIONNAIRE\b", RegexOptions.IgnoreCase)) break;

                // Section headings ("SECTION B: Overall") are navigation for the reader, not content.
                // "[TEAM: ACCOUNT MANAGER]" on a heading says who answers every question in that section.
                if (Regex.IsMatch(line, @"^SECTION\s+\S+\s*[:\-]", RegexOptions.IgnoreCase))
                {
                    var team = Regex.Match(line, @"\[TEAM:\s*(.+?)\]", RegexOptions.IgnoreCase);
                    sectionTeam = team.Success ? team.Groups[1].Value.Trim().ToUpperInvariant() : null;
                    continue;
                }

                // Rows of a grid ("R1. Signal strength") belong to the grid question above them.
                var row = Regex.Match(line, @"^R\d+\.\s+(.+)$");
                if (row.Success && current != null && current.Type != null && current.Type.StartsWith("GRID"))
                {
                    var gridRow = ParseRow(row.Groups[1].Value.Trim(), out var badConditions);
                    foreach (var badCondition in badConditions)
                        spec.Flags.Add(new ParserFlag { Question = current.Id, Kind = "unrecognised-row-condition", Text = badCondition });
                    current.Rows.Add(gridRow);
                    current.SourceLines.Add(line);
                    continue;
                }

                var qm = Regex.Match(line, @"^([A-Z]\d+)\.\s+(.+)$");
                if (qm.Success)
                {
                    var qtext = qm.Groups[2].Value;
                    current = new SurveyQuestion { Id = qm.Groups[1].Value, Team = sectionTeam };
                    // "[PREPAID]" / "[POSTPAID]" at the start only labels who the question is for; the routing decides who sees it.
                    var label = Regex.Match(qtext, @"^\[(PREPAID|POSTPAID)\]\s*(.+)$", RegexOptions.IgnoreCase);
                    if (label.Success)
                    {
                        current.Notes.Add("LABEL: " + label.Groups[1].Value.ToUpperInvariant() + " only");
                        qtext = label.Groups[2].Value;
                    }
                    current.Text = qtext;
                    current.SourceLines.Add(line);
                    spec.Questions.Add(current);
                    continue;
                }
                // Looks like a question start but not in "Q1. text" form: flag it, never drop it silently.
                var bad = Regex.Match(line, @"^([A-Z]\d+)\b");
                if (bad.Success)
                {
                    spec.Flags.Add(new ParserFlag { Question = bad.Groups[1].Value, Kind = "malformed-question-id", Text = line });
                    continue;
                }
                if (current == null) continue;

                var tag = Regex.Match(line, @"^\[(TYPE|REQUIRED|VALIDATION|ROUTING|NOTE|SCALE|PIPE|TEAM|ROBOT FILLS|SIGNAL):\s*(.+?)\]$", RegexOptions.IgnoreCase);
                if (tag.Success)
                {
                    var key = tag.Groups[1].Value.ToUpperInvariant();
                    var val = tag.Groups[2].Value.Trim();
                    current.SourceLines.Add(line);
                    if (key == "TYPE")
                    {
                        current.Type = NormaliseType(val.ToUpperInvariant());
                    }
                    else if (key == "REQUIRED")
                    {
                        current.Required = val.Equals("yes", StringComparison.OrdinalIgnoreCase);
                    }
                    else if (key == "SCALE")
                    {
                        current.Notes.Add("SCALE: " + val);
                        current.Scale = ParseScale(val);
                        if (current.Scale.Count == 0)
                            spec.Flags.Add(new ParserFlag { Question = current.Id, Kind = "unrecognised-scale", Text = val });
                    }
                    else if (key == "NOTE")
                    {
                        // Programmer notes and scale labels: kept for traceability, not interpreted.
                        current.Notes.Add(key + ": " + val);
                    }
                    else if (key == "PIPE")
                    {
                        current.PipeAs = val.ToUpperInvariant();
                    }
                    else if (key == "TEAM")
                    {
                        current.Team = val.ToUpperInvariant();
                    }
                    else if (key == "ROBOT FILLS")
                    {
                        current.RobotFills = val;
                    }
                    else if (key == "SIGNAL")
                    {
                        current.Signal = val.ToLowerInvariant();
                    }
                    else if (key == "VALIDATION")
                    {
                        // "at least 1 selection; code 4 is exclusive": each part is read on its own.
                        foreach (var part in val.Split(';').Select(p => p.Trim()).Where(p => p.Length > 0))
                        {
                            var ex = Regex.Match(part, @"^codes? (\d+(?:\s*(?:,|and)\s*\d+)*) (?:is|are) exclusive$", RegexOptions.IgnoreCase);
                            if (ex.Success)
                            {
                                foreach (Match num in Regex.Matches(ex.Groups[1].Value, @"\d+"))
                                {
                                    var n = int.Parse(num.Value);
                                    if (!current.Exclusive.Contains(n)) current.Exclusive.Add(n);
                                }
                                continue;
                            }
                            var rule = ParseValidation(part, line);
                            if (rule != null) current.Validation = rule;
                            else spec.Flags.Add(new ParserFlag { Question = current.Id, Kind = "unrecognised-validation", Text = part });
                        }
                    }
                    else
                    {
                        var rule = ParseRouting(val, line);
                        if (rule != null) current.Routing.Add(rule);
                        else spec.Flags.Add(new ParserFlag { Question = current.Id, Kind = "ambiguous-routing", Text = val });
                    }
                    continue;
                }

                var opt = Regex.Match(line, @"^\d+\.\s+(.+)$");
                if (opt.Success)
                {
                    var optText = opt.Groups[1].Value.Trim();
                    // "[EXCL]" marks an option that cannot be combined with others.
                    if (Regex.IsMatch(optText, @"\s*\[EXCL\]\s*$", RegexOptions.IgnoreCase))
                    {
                        optText = Regex.Replace(optText, @"\s*\[EXCL\]\s*$", "", RegexOptions.IgnoreCase);
                        var pos = current.Options.Count + 1;
                        if (!current.Exclusive.Contains(pos)) current.Exclusive.Add(pos);
                    }
                    current.Options.Add(optText);
                    current.SourceLines.Add(line);
                    continue;
                }

                // Anything else inside a question block is text the parser does not understand.
                spec.Flags.Add(new ParserFlag { Question = current.Id, Kind = "unrecognised-line", Text = line });
            }

            var ids = new HashSet<string>(spec.Questions.Select(q => q.Id));
            var pipes = new HashSet<string>(spec.Questions.Where(q => q.PipeAs != null && q.Type == "SINGLE").Select(q => q.PipeAs));
            var usesTeams = spec.Questions.Any(q => q.Team != null);
            foreach (var q in spec.Questions)
            {
                // The robot can fill a code (segment) or a number (days left, complaint count); anything else needs a person.
                if (q.RobotFills != null && q.Type != "SINGLE" && q.Type != "NUMERIC")
                    spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "unsupported-robot-fill", Text = "[ROBOT FILLS] works only on a single-answer or numeric question, not " + (q.Type ?? "no type") });
                // Once one question names its team, every question a person answers must: otherwise nobody is sent it.
                if (usesTeams && q.RobotFills == null && q.Team == null)
                    spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "missing-team", Text = "no [TEAM] on the question or its section" });

                if (q.PipeAs != null && q.Type != "SINGLE")
                    spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "unsupported-pipe", Text = "[PIPE: " + q.PipeAs + "] works only on a single-answer question" });
                // A [TOKEN] in the question or its options must be a declared pipe, or the survey would show it literally.
                var tokens = new HashSet<string>(
                    Regex.Matches(q.Text + " " + string.Join(" ", q.Options) + " " + string.Join(" ", q.Rows.Select(r => r.Text)), @"\[([A-Z]+)\]").Cast<Match>().Select(m => m.Groups[1].Value));
                foreach (var t in tokens.Where(t => !pipes.Contains(t)))
                    spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "unresolved-token", Text = "[" + t + "] is not a declared pipe" });

                if (string.IsNullOrEmpty(q.Type))
                    spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "missing-type", Text = "no [TYPE] tag" });
                else if (q.Type == "GRID")
                {
                    // A grid is supported when it has rows (R1., R2.) and one answer scale. Numbered-option grids are not.
                    if (q.Rows.Count == 0 || q.Scale.Count == 0)
                        spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "unsupported-type", Text = q.Type });
                    else
                    {
                        var rowPlaceholder = q.Rows.FirstOrDefault(r => Regex.IsMatch(r.Text, @"^\[[^\]]*\]$"));
                        var scalePlaceholder = q.Scale.FirstOrDefault(l => Regex.IsMatch(l, @"^\[[^\]]*\]$"));
                        if (rowPlaceholder != null || scalePlaceholder != null)
                            spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "carry-forward-list", Text = rowPlaceholder != null ? rowPlaceholder.Text : scalePlaceholder });
                    }
                }
                else if (!SupportedTypes.Contains(q.Type))
                    spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "unsupported-type", Text = q.Type });

                if ((q.Type == "SINGLE" || q.Type == "MULTI") && q.Options.Count == 0)
                    spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "no-options", Text = q.Type + " question has no numbered options (1. 2. 3.)" });

                foreach (var r in q.Routing.Where(r => r.Action == "GOTO" && !ids.Contains(r.Target)))
                    spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "unknown-target", Text = r.Target });

                // A list like "[Show brands selected at S9]" is a carry-forward instruction, not an answer option.
                if (q.Type != null && !q.Type.StartsWith("GRID"))
                {
                    var placeholder = q.Options.FirstOrDefault(o => Regex.IsMatch(o, @"^\[[^\]]*\]$"));
                    if (placeholder != null)
                        spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "carry-forward-list", Text = placeholder });
                }

                // "Q = 3" on a multiple-choice question can never match (the answer is a list): the researcher must say INCLUDES.
                var conditions = q.Routing.Where(r => r.Condition != null).Select(r => r.Condition)
                    .Concat(q.Rows.Where(r => r.HideIf != null).Select(r => r.HideIf))
                    .Concat(q.Rows.Where(r => r.ShowIf != null).Select(r => r.ShowIf)).ToList();
                foreach (var condition in conditions)
                {
                    if (!Conditions.TryParse(condition, out _, out var clauses)) continue;
                    foreach (var c in clauses)
                    {
                        var refQ = spec.Questions.FirstOrDefault(x => x.Id == c.QuestionId);
                        if (refQ == null)
                            spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "unknown-condition-question", Text = condition });
                        else if (q.RobotFills == null && refQ.RobotFills == null && q.Team != null && refQ.Team != null && q.Team != refQ.Team)
                        {
                            // Each team answers in its own sitting, so the other team's answer may not exist yet.
                            // Robot-filled values are known before anyone is sent anything, so branching on them is fine.
                            var text = condition + " (asked of " + q.Team + ", but branches on an answer from " + refQ.Team + ")";
                            if (!spec.Flags.Any(f => f.Question == q.Id && f.Kind == "cross-team-condition" && f.Text == text))
                                spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "cross-team-condition", Text = text });
                        }
                        else if (refQ.Type == "MULTI" && c.Op != "INCLUDES")
                        {
                            var text = condition + " (a multiple-choice answer needs INCLUDES)";
                            if (!spec.Flags.Any(f => f.Question == q.Id && f.Kind == "condition-on-multi" && f.Text == text))
                                spec.Flags.Add(new ParserFlag { Question = q.Id, Kind = "condition-on-multi", Text = text });
                        }
                    }
                }
            }
            return spec;
        }

        // "1 = Very dissatisfied, 2 = Dissatisfied, ..." into a list where position n holds the label of code n.
        // Returns an empty list when the codes are not 1, 2, 3 ... in order.
        public static List<string> ParseScale(string text)
        {
            var labels = new List<string>();
            foreach (var part in Regex.Split(text, @",\s*(?=\d+\s*=)"))
            {
                var m = Regex.Match(part.Trim(), @"^(\d+)\s*=\s*(.+)$");
                if (!m.Success || int.Parse(m.Groups[1].Value) != labels.Count + 1) return new List<string>();
                labels.Add(m.Groups[2].Value.Trim());
            }
            return labels;
        }

        // A grid row, with its optional "[HIDE IF ...]", "[SHOW ONLY IF ...]" and "[ATTENTION CHECK]" markers taken off the text.
        public static GridRow ParseRow(string text, out List<string> badConditions)
        {
            badConditions = new List<string>();
            var row = new GridRow();
            while (true)
            {
                var m = Regex.Match(text, @"\s*\[(HIDE IF|SHOW ONLY IF)\s+(.+?)\]\s*$", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    var cond = NormaliseCondition(m.Groups[2].Value.Trim());
                    if (!Conditions.TryParse(cond, out _, out _)) badConditions.Add(m.Groups[0].Value.Trim());
                    else if (m.Groups[1].Value.StartsWith("HIDE", StringComparison.OrdinalIgnoreCase)) row.HideIf = cond;
                    else row.ShowIf = cond;
                    text = text.Substring(0, m.Index);
                    continue;
                }
                m = Regex.Match(text, @"\s*\[ATTENTION CHECK\]\s*$", RegexOptions.IgnoreCase);
                if (m.Success) { row.AttentionCheck = true; text = text.Substring(0, m.Index); continue; }
                break;
            }
            row.Text = text.Trim();
            return row;
        }

        // Industry shorthand used in real QREs: SA single answer, MA multiple answer, OE open end.
        static string NormaliseType(string t)
        {
            // "SA (dropdown)" and "GRID (SA per row)": the bracket is a presentation hint.
            t = Regex.Replace(t, @"\s*\(.*\)\s*$", "").Trim();
            switch (t)
            {
                case "SA": return "SINGLE";
                case "MA": return "MULTI";
                case "OE": return "OPEN";
                default: return t;
            }
        }

        public static ValidationRule ParseValidation(string text, string source)
        {
            // Negative bounds allowed: days until a contract ends go below 0 once it has lapsed.
            var m = Regex.Match(text, @"^whole number between (-?\d+) and (-?\d+)$", RegexOptions.IgnoreCase);
            if (m.Success)
                return new ValidationRule { Kind = "range", Min = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Max = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), SourceText = source };
            m = Regex.Match(text, @"^at least (\d+) selections?$", RegexOptions.IgnoreCase);
            if (m.Success)
                return new ValidationRule { Kind = "minSelections", Min = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), SourceText = source };
            m = Regex.Match(text, @"^(\d+) to (\d+) selections?$", RegexOptions.IgnoreCase);
            if (m.Success)
                return new ValidationRule { Kind = "minSelections", Min = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Max = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), SourceText = source };
            m = Regex.Match(text, @"^maximum (\d+) characters?$", RegexOptions.IgnoreCase);
            if (m.Success)
                return new ValidationRule { Kind = "maxLength", Max = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), SourceText = source };
            return null;
        }

        public static RouteRule ParseRouting(string text, string source)
        {
            var m = Regex.Match(text, @"^IF\s+(.+?)\s+THEN\s+(.+)$", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                var cond = NormaliseCondition(m.Groups[1].Value.Trim());
                if (!Conditions.TryParse(cond, out _, out _)) return null;
                var act = ParseAction(m.Groups[2].Value.Trim());
                if (act == null) return null;
                act.Condition = cond;
                act.SourceText = source;
                return act;
            }
            m = Regex.Match(text, @"^ELSE\s+(.+)$", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                var act = ParseAction(m.Groups[1].Value.Trim());
                if (act != null) act.SourceText = source;
                return act;
            }
            var plain = ParseAction(text.Trim());
            if (plain != null) plain.SourceText = source;
            return plain;
        }

        // Drops trailing remarks "S10 = 8 (Other)" and expands "S5 INCLUDES 1 OR 2 OR 3" to one test per code.
        static string NormaliseCondition(string cond)
        {
            cond = Regex.Replace(cond, @"\s*\([^)]*\)", "").Trim();
            var m = Regex.Match(cond, @"^([A-Z]\d+)\s+INCLUDES\s+(\d+(?:\s+OR\s+\d+)*)$", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                var codes = Regex.Split(m.Groups[2].Value, @"\s+OR\s+", RegexOptions.IgnoreCase);
                return string.Join(" OR ", codes.Select(c => m.Groups[1].Value + " INCLUDES " + c));
            }
            return cond;
        }

        static RouteRule ParseAction(string t)
        {
            var g = Regex.Match(t, @"^GO\s*TO\s+([A-Z]\d+)$", RegexOptions.IgnoreCase);
            if (g.Success) return new RouteRule { Action = "GOTO", Target = g.Groups[1].Value.ToUpperInvariant() };
            if (Regex.IsMatch(t, @"^(TERMINATE|STOP\s+RECRUITMENT)\b", RegexOptions.IgnoreCase)) return new RouteRule { Action = "TERMINATE" };
            if (Regex.IsMatch(t, @"^END$", RegexOptions.IgnoreCase)) return new RouteRule { Action = "END" };
            return null;
        }
    }

    public static class Conditions
    {
        // Supports "Q4 = 1 OR Q4 = 2", "Q1 > 5 AND Q2 = 1" and "Q16 INCLUDES 4" (a multiple-choice answer contains option 4).
        // Mixing OR and AND is rejected as ambiguous.
        public static bool TryParse(string cond, out bool any, out List<Clause> clauses)
        {
            any = false;
            clauses = new List<Clause>();
            var hasOr = Regex.IsMatch(cond, @"\sOR\s", RegexOptions.IgnoreCase);
            var hasAnd = Regex.IsMatch(cond, @"\sAND\s", RegexOptions.IgnoreCase);
            if (hasOr && hasAnd) return false;
            any = hasOr;
            var parts = Regex.Split(cond, @"\s+(?:OR|AND)\s+", RegexOptions.IgnoreCase);
            foreach (var p in parts)
            {
                var m = Regex.Match(p.Trim(), @"^([A-Z]\d+)\s*(<=|>=|!=|=|<|>|INCLUDES)\s*(-?\d+(?:\.\d+)?)$", RegexOptions.IgnoreCase);
                if (!m.Success) return false;
                clauses.Add(new Clause
                {
                    QuestionId = m.Groups[1].Value.ToUpperInvariant(),
                    Op = m.Groups[2].Value.ToUpperInvariant(),
                    Value = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)
                });
            }
            return clauses.Count > 0;
        }
    }
}
