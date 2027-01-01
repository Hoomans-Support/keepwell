using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;

namespace researchcopilot
{
    // Fieldwork tracking: plan checks, counts against quotas, the report gate, and the report files.
    // Everything here is deterministic arithmetic on the saved responses; nothing is interpreted by an AI.
    public static class Fieldwork
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static FieldworkPlan LoadPlan(string path)
        {
            return JsonSerializer.Deserialize<FieldworkPlan>(File.ReadAllText(PipelineSteps.Resolve(path)), PipelineSteps.Json);
        }

        public static StatSelection LoadSelection(string path)
        {
            var full = PipelineSteps.Resolve(path);
            return File.Exists(full) ? JsonSerializer.Deserialize<StatSelection>(File.ReadAllText(full), PipelineSteps.Json) : null;
        }

        public static SurveySpec LoadSpec(string path)
        {
            return JsonSerializer.Deserialize<SurveySpec>(File.ReadAllText(PipelineSteps.Resolve(path)), PipelineSteps.Json);
        }

        public static double MarginOfError(int n)
        {
            return n <= 0 ? double.NaN : 1.96 * Math.Sqrt(0.25 / n) * 100;
        }

        // Reasons the plan cannot be accepted. Empty means it can.
        public static List<string> ValidatePlan(FieldworkPlan plan, SurveySpec spec)
        {
            var issues = new List<string>();
            if (plan.TargetN < plan.MinTotal)
                issues.Add("Target " + plan.TargetN + " is below the minimum of " + plan.MinTotal + " (margin of error about plus or minus "
                           + MarginOfError(plan.TargetN).ToString("0.0", Inv) + " points)");
            if (plan.GatePercent < 1 || plan.GatePercent > 100)
                issues.Add("Report gate " + plan.GatePercent + "% must be between 1 and 100");

            foreach (var quota in plan.Quotas)
            {
                var q = spec.Questions.FirstOrDefault(x => x.Id == quota.Variable && !x.Excluded);
                if (q == null) { issues.Add("Quota '" + quota.Name + "': " + quota.Variable + " is not a question in this survey"); continue; }
                if (!quota.Variable.StartsWith("S", StringComparison.OrdinalIgnoreCase))
                    issues.Add("Quota '" + quota.Name + "': " + quota.Variable + " is not a screener question");
                if (q.Type != "SINGLE")
                    issues.Add("Quota '" + quota.Name + "': " + quota.Variable + " must be a single-answer question");

                var seen = new HashSet<int>();
                foreach (var cell in quota.Cells)
                    foreach (var code in cell.Codes)
                    {
                        if (code < 1 || code > q.Options.Count) issues.Add("Quota '" + quota.Name + "': code " + code + " is not an answer to " + quota.Variable);
                        else if (!seen.Add(code)) issues.Add("Quota '" + quota.Name + "': code " + code + " is in two cells");
                    }

                if (quota.Cells.Count > 0 && quota.Cells.All(c => !c.Minimum) && quota.Cells.Sum(c => c.Target) != plan.TargetN)
                    issues.Add("Quota '" + quota.Name + "': cells add up to " + quota.Cells.Sum(c => c.Target) + ", not the target " + plan.TargetN);
            }

            foreach (var stat in plan.StatMenu)
                if (!spec.Questions.Any(x => x.Id == stat.Question && !x.Excluded))
                    issues.Add("Stat '" + stat.Id + "': " + stat.Question + " is not a question in this survey");
            return issues;
        }

        public static List<FieldResponse> LoadResponses(string dir)
        {
            var list = new List<FieldResponse>();
            var full = PipelineSteps.Resolve(dir);
            if (!Directory.Exists(full)) return list;
            foreach (var file in Directory.GetFiles(full, ResponseFiles.Pattern).OrderBy(f => f, StringComparer.Ordinal))
            {
                JsonElement root;
                try { root = JsonDocument.Parse(File.ReadAllText(file)).RootElement; }
                catch (JsonException) { continue; }
                if (!root.TryGetProperty("answers", out var answers) || answers.ValueKind != JsonValueKind.Object) continue;

                var r = new FieldResponse
                {
                    Id = Path.GetFileNameWithoutExtension(file).Substring(ResponseFiles.Prefix.Length),
                    Outcome = root.TryGetProperty("outcome", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() : "",
                    Synthetic = root.TryGetProperty("synthetic", out var s) && s.ValueKind == JsonValueKind.True
                };
                if (root.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.Array)
                    r.Path = p.EnumerateArray().Select(e => e.GetString()).ToList();
                foreach (var a in answers.EnumerateObject()) r.Answers[a.Name] = a.Value.Clone();
                list.Add(r);
            }
            return list;
        }

        static bool Number(FieldResponse r, string q, out double v)
        {
            v = 0;
            if (!r.Answers.TryGetValue(q, out var el) || el.ValueKind != JsonValueKind.Number) return false;
            v = el.GetDouble();
            return true;
        }

        public static FieldStatus Compute(FieldworkPlan plan, List<FieldResponse> all)
        {
            var completes = all.Where(r => r.Outcome == "COMPLETE").ToList();
            var status = new FieldStatus
            {
                Survey = plan.SurveyName,
                TargetN = plan.TargetN,
                Completes = completes.Count,
                ScreenOuts = all.Count(r => r.Outcome == "TERMINATE"),
                GatePercent = plan.GatePercent,
                CompletesNeeded = (int)Math.Ceiling(plan.TargetN * plan.GatePercent / 100.0),
                AllSynthetic = all.Count > 0 && all.All(r => r.Synthetic)
            };
            status.PercentOfTarget = plan.TargetN > 0 ? Math.Round(100.0 * status.Completes / plan.TargetN, 1) : 0;
            status.GateOpen = status.Completes >= status.CompletesNeeded;
            status.MarginOfError = status.Completes > 0 ? Math.Round(MarginOfError(status.Completes), 1) : 0;

            foreach (var quota in plan.Quotas)
            {
                var qs = new QuotaStatus { Name = quota.Name, Variable = quota.Variable };
                foreach (var cell in quota.Cells)
                {
                    var achieved = completes.Count(r => Number(r, quota.Variable, out var v) && cell.Codes.Contains((int)v));
                    string state;
                    if (cell.Minimum) state = achieved >= cell.Target ? "minimum met" : "below minimum";
                    else state = achieved >= cell.Target ? "full" : "filling";
                    if (achieved < plan.IndicativeBelow) state += ", indicative only";
                    qs.Cells.Add(new CellStatus { Label = cell.Label, Target = cell.Target, Minimum = cell.Minimum, Achieved = achieved, State = state });
                }
                status.Quotas.Add(qs);
            }
            return status;
        }

        // Numbers the researcher can pick from: a few fixed ones, then the ones listed in the plan.
        public static List<MenuItem> Menu(FieldworkPlan plan, FieldStatus st, List<FieldResponse> all)
        {
            var completes = all.Where(r => r.Outcome == "COMPLETE").ToList();
            var items = new List<MenuItem>
            {
                new MenuItem { Id = "completes", Label = "Completes against target", Value = st.Completes + " of " + st.TargetN + " (" + st.PercentOfTarget.ToString("0.0", Inv) + "%)", Base = st.Completes },
                new MenuItem { Id = "eligible_rate", Label = "Eligible rate (completes out of all who started)", Value = Pct(st.Completes, st.Completes + st.ScreenOuts), Base = st.Completes + st.ScreenOuts },
                new MenuItem { Id = "margin", Label = "Margin of error at this sample size (95%)", Value = "plus or minus " + st.MarginOfError.ToString("0.0", Inv) + " points", Base = st.Completes }
            };
            foreach (var quota in st.Quotas)
                items.Add(new MenuItem
                {
                    Id = "quota_" + quota.Variable.ToLowerInvariant(),
                    Label = "Quota progress: " + quota.Name,
                    Value = string.Join("; ", quota.Cells.Select(c => c.Label + " " + c.Achieved + "/" + c.Target)),
                    Base = st.Completes
                });
            foreach (var stat in plan.StatMenu)
            {
                var values = completes.Where(r => Number(r, stat.Question, out _)).Select(r => { Number(r, stat.Question, out var v); return v; }).ToList();
                string text;
                if (values.Count == 0) text = "no answers";
                else if (stat.Kind == "nps")
                {
                    var promoters = values.Count(v => v >= 9); var detractors = values.Count(v => v <= 6);
                    text = ((promoters - detractors) * 100.0 / values.Count).ToString("+0;-0;0", Inv) + " (promoters " + Pct(promoters, values.Count) + ", detractors " + Pct(detractors, values.Count) + ")";
                }
                else if (stat.Kind == "mean") text = values.Average().ToString("0.00", Inv) + " on the answer codes";
                else text = Pct(values.Count(v => stat.Codes.Contains((int)v)), values.Count);
                items.Add(new MenuItem { Id = stat.Id, Label = stat.Label, Value = text, Base = values.Count });
            }
            return items;
        }

        static string Pct(int part, int whole)
        {
            return whole == 0 ? "n/a" : (100.0 * part / whole).ToString("0.0", Inv) + "%";
        }

        // The complete fixed record, written so a person or an AI can read it without the survey open.
        public static void WriteMarkdown(string path, SurveySpec spec, FieldworkPlan plan, FieldStatus st, List<MenuItem> menu, List<FieldResponse> all)
        {
            var completes = all.Where(r => r.Outcome == "COMPLETE").ToList();
            var sb = new StringBuilder();
            sb.AppendLine("# Fieldwork readout: " + (plan.SurveyName ?? spec.Title));
            sb.AppendLine();
            sb.AppendLine("Interim readout. " + (st.AllSynthetic ? "**All responses are synthetic demo data, not real respondents.** " : "") +
                          "Unweighted counts. Do not read it as a final result.");
            sb.AppendLine();
            sb.AppendLine("## Status");
            sb.AppendLine("- Completes: " + st.Completes + " of target " + st.TargetN + " (" + st.PercentOfTarget.ToString("0.0", Inv) + "%)");
            sb.AppendLine("- Report gate: opens at " + st.GatePercent + "% of target (" + st.CompletesNeeded + " completes): " + (st.GateOpen ? "open" : "closed"));
            sb.AppendLine("- Screened out: " + st.ScreenOuts);
            sb.AppendLine("- Margin of error at " + st.Completes + " completes: plus or minus " + st.MarginOfError.ToString("0.0", Inv) + " points (95%, worst case, simple random sample)");
            sb.AppendLine();
            sb.AppendLine("## Quota progress");
            foreach (var quota in st.Quotas)
            {
                sb.AppendLine("### " + quota.Name + " (" + quota.Variable + ")");
                sb.AppendLine("| Cell | Target | Achieved | State |");
                sb.AppendLine("|---|---|---|---|");
                foreach (var c in quota.Cells)
                    sb.AppendLine("| " + c.Label + " | " + (c.Minimum ? "min " : "") + c.Target + " | " + c.Achieved + " | " + c.State + " |");
                sb.AppendLine();
            }
            sb.AppendLine("## Key numbers");
            sb.AppendLine("| Id | Measure | Value | Base (n) |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var m in menu) sb.AppendLine("| " + m.Id + " | " + m.Label + " | " + m.Value + " | " + m.Base + " |");
            sb.AppendLine();
            sb.AppendLine("## Answers by question");
            sb.AppendLine("Base is the number of completes who were asked and answered the question. Skip logic changes the base.");
            sb.AppendLine();
            foreach (var q in spec.Questions.Where(x => !x.Excluded))
            {
                var asked = completes.Where(r => r.Answers.ContainsKey(q.Id)).ToList();
                sb.AppendLine("### " + q.Id + ". " + q.Text);
                sb.AppendLine("Type " + q.Type + ", base n = " + asked.Count);
                if (asked.Count == 0) { sb.AppendLine(); continue; }
                if (q.Type == "SINGLE" || q.Type == "MULTI")
                {
                    for (var i = 0; i < q.Options.Count; i++)
                    {
                        var code = i + 1;
                        var n = asked.Count(r => Chosen(r.Answers[q.Id], code));
                        sb.AppendLine("- " + code + ". " + q.Options[i] + ": " + n + " (" + Pct(n, asked.Count) + ")");
                    }
                }
                else if (q.Type == "GRID")
                {
                    sb.AppendLine("Scale: " + string.Join("; ", q.Scale.Select((l, i) => (i + 1) + " = " + l)));
                    for (var i = 0; i < q.Rows.Count; i++)
                    {
                        var codes = asked.Select(r => r.Answers[q.Id])
                            .Where(a => a.ValueKind == JsonValueKind.Object && a.TryGetProperty((i + 1).ToString(), out _))
                            .Select(a => a.GetProperty((i + 1).ToString()).GetInt32()).ToList();
                        sb.AppendLine("- " + q.Rows[i].Text + " (n " + codes.Count + "): " +
                                      string.Join(", ", Enumerable.Range(1, q.Scale.Count).Select(c => c + "=" + codes.Count(x => x == c))));
                    }
                }
                else if (q.Type == "NUMERIC")
                {
                    var v = asked.Select(r => r.Answers[q.Id].GetDouble()).OrderBy(x => x).ToList();
                    var median = v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
                    sb.AppendLine("- mean " + v.Average().ToString("0.0", Inv) + ", median " + median.ToString("0.0", Inv) + ", min " + v.First().ToString("0.#", Inv) + ", max " + v.Last().ToString("0.#", Inv));
                }
                else
                {
                    sb.AppendLine("- " + asked.Count + " answers. Examples: " + string.Join(" | ", asked.Select(r => r.Answers[q.Id].GetString()).Distinct().Take(3)));
                }
                sb.AppendLine();
            }
            Directory.CreateDirectory(Path.GetDirectoryName(PipelineSteps.Resolve(path)));
            File.WriteAllText(PipelineSteps.Resolve(path), sb.ToString());
        }

        static bool Chosen(JsonElement a, int code)
        {
            if (a.ValueKind == JsonValueKind.Array) return a.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Number && e.GetInt32() == code);
            return a.ValueKind == JsonValueKind.Number && a.GetInt32() == code;
        }

        // The menu for the researcher to choose from, written as a short markdown file.
        public static void WriteMenu(string path, List<MenuItem> menu, int maxPicks)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Choose the numbers for the one-page report");
            sb.AppendLine("Pick up to " + maxPicks + " ids and put them in the selection file, for example {\"chosenBy\": \"Researcher\", \"stats\": [\"completes\", \"nps\"]}.");
            sb.AppendLine();
            foreach (var m in menu) sb.AppendLine("- **" + m.Id + "**: " + m.Label + " = " + m.Value + " (n " + m.Base + ")");
            File.WriteAllText(PipelineSteps.Resolve(path), sb.ToString());
        }

        // A one-page report as HTML, printed to PDF afterwards. Text stays real text so it can be read by an AI.
        public static string OnePageHtml(FieldworkPlan plan, FieldStatus st, List<MenuItem> chosen, string chosenBy)
        {
            string E(string s) { return WebUtility.HtmlEncode(s ?? ""); }
            // "-3 (promoters 22.0%, detractors 25.0%)" becomes a big "-3" and a small detail line.
            void Split(string v, out string big, out string small)
            {
                v = v ?? "";
                var i = v.IndexOf(" (", StringComparison.Ordinal);
                if (i > 0 && v.EndsWith(")")) { big = v.Substring(0, i); small = v.Substring(i + 2, v.Length - i - 3); }
                else { big = v; small = ""; }
            }
            var pct = Math.Min(100.0, st.PercentOfTarget).ToString("0.0", Inv);
            var gate = plan.GatePercent.ToString("0.#", Inv);
            var sb = new StringBuilder();
            sb.Append("<!doctype html><html><head><meta charset='utf-8'><title>Fieldwork readout</title><style>");
            sb.Append("@page{size:A4;margin:10mm}*{box-sizing:border-box}body{font-family:'Segoe UI',Arial,sans-serif;color:#1f1f1f;font-size:10pt;margin:0}");
            sb.Append(".card{border:1px solid #e3e3e8;border-radius:4mm;padding:7mm;margin-bottom:5mm}");
            sb.Append(".top{display:flex;justify-content:space-between;align-items:center;margin-bottom:6mm}.eyebrow{color:#1a62d6;font-size:11pt}");
            sb.Append(".pill{display:inline-block;font-size:8.5pt;padding:1mm 3mm;border-radius:5mm;margin-left:3mm;background:#fde8e6;color:#b3261e}.pill.ok{background:#e4f4e8;color:#1b6b34}");
            sb.Append("h1{font-size:24pt;font-weight:300;margin:0 0 6mm}.hero{background:#f7f7f9;border-radius:3mm;padding:6mm;display:grid;grid-template-columns:1.1fr 1fr;gap:8mm}");
            sb.Append(".lab{font-size:9pt;color:#555;margin-bottom:1.5mm}.big{font-size:26pt;font-weight:300;line-height:1.1}.num{font-size:20pt;font-weight:300;line-height:1.15}");
            sb.Append(".bar{position:relative;height:3mm;background:#e4e4e8;border-radius:2mm;margin:3mm 0}.bar i{display:block;height:100%;border-radius:2mm;background:#1a62d6}.bar b{position:absolute;top:-1mm;width:0.6mm;height:5mm;background:#1f1f1f}");
            sb.Append(".note{font-size:9pt;color:#555;margin:1mm 0}.grid{display:grid;grid-template-columns:1fr 1fr 1fr;gap:6mm 8mm;margin-top:6mm;padding-top:5mm;border-top:1px solid #e3e3e8}");
            sb.Append(".sm{font-size:8.5pt;color:#777;margin-top:1mm}h2{font-size:12pt;font-weight:500;margin:0 0 4mm}.qt{display:grid;grid-template-columns:1fr 1fr 1fr;gap:6mm}");
            sb.Append(".q{font-size:9pt}.q .n{font-weight:600;margin-bottom:2mm}.cell{margin-bottom:2.5mm}.cell .r{display:flex;justify-content:space-between;font-size:8.5pt;color:#444}.cell .bar{height:1.8mm;margin:1mm 0}.cell .bar i{background:#2e8b57}.cell .bar i.low{background:#c08a00}");
            sb.Append(".foot{font-size:8pt;color:#777;margin-top:3mm}</style></head><body>");

            sb.Append("<div class='card'><div class='top'><span class='eyebrow'>Fieldwork readout</span><span>");
            sb.Append("<span class='pill ok'>" + (st.GateOpen ? "Report open" : "Below gate") + "</span>");
            if (st.AllSynthetic) sb.Append("<span class='pill'>Demo data</span>");
            sb.Append("</span></div><h1>" + E(plan.SurveyName ?? "Fieldwork readout") + "</h1>");
            sb.Append("<div class='hero'><div><div class='lab'>Completes against target</div><div class='big'>" + st.Completes + " <span style='font-size:14pt;color:#777'>of " + st.TargetN + "</span></div>");
            sb.Append("<div class='note'>Margin of error plus or minus " + st.MarginOfError.ToString("0.0", Inv) + " points (95%)</div></div>");
            sb.Append("<div><div class='big'>" + pct + "%</div><div class='bar'><i style='width:" + pct + "%'></i><b style='left:" + Math.Min(100.0, plan.GatePercent).ToString("0.#", Inv) + "%'></b></div>");
            sb.Append("<div class='note'>Tick marks the " + gate + "% gate where the report opens.</div>");
            sb.Append("<div class='note'>Unweighted. Cells under " + plan.IndicativeBelow + " completes are indicative only.</div></div></div>");

            sb.Append("<div class='grid'>");
            foreach (var m in chosen)
            {
                if (m.Id == "completes" || m.Id == "margin") continue; // already shown in the top block
                Split(m.Value, out var big, out var small);
                sb.Append("<div><div class='lab'>" + E(m.Label) + "</div><div class='num'>" + E(big) + "</div>");
                sb.Append("<div class='sm'>" + (small.Length > 0 ? E(small) + " &middot; " : "") + "base n = " + m.Base + "</div></div>");
            }
            sb.Append("</div></div>");

            sb.Append("<div class='card'><h2>Quota progress</h2><div class='qt'>");
            foreach (var quota in st.Quotas)
            {
                sb.Append("<div class='q'><div class='n'>" + E(quota.Name) + "</div>");
                foreach (var c in quota.Cells)
                {
                    var w = c.Target > 0 ? Math.Min(100.0, 100.0 * c.Achieved / c.Target) : 0;
                    sb.Append("<div class='cell'><div class='r'><span>" + E(c.Label) + "</span><span>" + c.Achieved + " / " + (c.Minimum ? "min " : "") + c.Target + "</span></div>");
                    sb.Append("<div class='bar'><i" + (c.Achieved < plan.IndicativeBelow ? " class='low'" : "") + " style='width:" + w.ToString("0.#", Inv) + "%'></i></div></div>");
                }
                sb.Append("</div>");
            }
            sb.Append("</div></div><p class='foot'>Numbers chosen by " + E(chosenBy ?? "the researcher") + ". Produced by the Research Production Copilot robot from the saved responses. Full counts for every question are in the companion markdown file.</p>");
            sb.Append("</body></html>");
            return sb.ToString();
        }

        // Prints the HTML to PDF with Chrome in headless mode. Returns false when Chrome is not installed or printing fails.
        public static bool TryPrintPdf(string htmlPath, string pdfPath)
        {
            var chrome = new[]
            {
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
            }.FirstOrDefault(File.Exists);
            if (chrome == null) return false;

            var pdf = PipelineSteps.Resolve(pdfPath);
            // A PDF open in a viewer (Acrobat) cannot be replaced: say so plainly instead of failing somewhere deeper.
            try { if (File.Exists(pdf)) File.Delete(pdf); }
            catch (IOException) { throw new IOException(Path.GetFileName(pdf) + " is open in another program (a PDF viewer?). Close it and run again."); }
            var profile = Path.Combine(Path.GetTempPath(), "rpc-pdf-" + Guid.NewGuid().ToString("N"));
            var psi = new ProcessStartInfo(chrome) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[]
            {
                "--headless=new", "--disable-gpu", "--no-pdf-header-footer", "--user-data-dir=" + profile,
                "--print-to-pdf=" + pdf, new Uri(PipelineSteps.Resolve(htmlPath)).AbsoluteUri
            }) psi.ArgumentList.Add(a);

            using (var p = Process.Start(psi))
            {
                if (!p.WaitForExit(60000)) { try { p.Kill(true); } catch { } return false; }
            }
            try { Directory.Delete(profile, true); } catch { }
            return File.Exists(pdf) && new FileInfo(pdf).Length > 0;
        }
    }
}
