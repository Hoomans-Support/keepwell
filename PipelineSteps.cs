using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace researchcopilot
{
    // Shared stage helpers used by the pipeline workflow and the test cases.
    public static class PipelineSteps
    {
        public static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        // Set by a published Orchestrator job (from the asset AccountRisk_ProjectFolder): the job runs from the package
        // folder, but reads the playbook and writes briefs and boards in the project folder, like a run from the CLI.
        public static string Home { get; set; }

        // Relative paths resolve against Home if set, else the project folder (found by walking up to project.json).
        public static string ProjectDir()
        {
            if (!string.IsNullOrEmpty(Home) && Directory.Exists(Home)) return Home;
            foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "project.json"))) return dir.FullName;
                    dir = dir.Parent;
                }
            }
            return Directory.GetCurrentDirectory();
        }

        public static string Resolve(string path)
        {
            return Path.IsPathRooted(path) ? path : Path.Combine(ProjectDir(), path);
        }

        public static void Write(string path, object content)
        {
            var full = Resolve(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, JsonSerializer.Serialize(content, Json));
        }

        public static ApprovalFile LoadApproval(string approvalPath)
        {
            var full = Resolve(approvalPath);
            if (!File.Exists(full)) return null;
            return JsonSerializer.Deserialize<ApprovalFile>(File.ReadAllText(full), Json);
        }

        // Review gate: the spec cannot move on until the researcher has approved it and resolved every flag.
        public static GateResult ApplyApproval(SurveySpec spec, string approvalPath)
        {
            var gate = new GateResult();
            var approval = LoadApproval(approvalPath);
            if (approval == null)
            {
                gate.Blockers.Add("No approval on file: the researcher has not reviewed this spec");
                return gate;
            }
            if (!approval.Approved)
            {
                gate.Blockers.Add("Researcher has not approved the spec");
                return gate;
            }

            foreach (var flag in spec.Flags.Where(f => !f.Resolved))
            {
                var res = approval.Resolutions.FirstOrDefault(r => r.Question == flag.Question && r.Kind == flag.Kind);
                if (res == null)
                {
                    gate.Blockers.Add("Unresolved " + flag.Kind + " on " + flag.Question + ": " + flag.Text);
                    continue;
                }

                var question = spec.Questions.FirstOrDefault(q => q.Id == flag.Question);
                if (res.Ignore)
                {
                    flag.Resolution = "researcher confirmed this can be ignored";
                }
                else if (question == null)
                {
                    gate.Blockers.Add("Resolution for " + flag.Question + " needs the questionnaire fixed: " + flag.Kind);
                    continue;
                }
                else if (res.Exclude)
                {
                    question.Excluded = true;
                    flag.Resolution = "excluded from survey";
                }
                else if (res.SetOptions != null && question.Type == "GRID")
                {
                    var rows = new List<GridRow>();
                    foreach (var line in res.SetOptions)
                    {
                        rows.Add(QreParser.ParseRow(line, out var bad));
                        foreach (var b in bad) gate.Blockers.Add("Researcher row for " + flag.Question + " has an unreadable condition: " + b);
                    }
                    if (gate.Blockers.Count > 0) continue;
                    question.Rows = rows;
                    flag.Resolution = "researcher set " + rows.Count + " rows";
                }
                else if (res.SetOptions != null)
                {
                    question.Options.Clear();
                    question.Exclusive.Clear();
                    foreach (var o in res.SetOptions)
                    {
                        var text = System.Text.RegularExpressions.Regex.Replace(o, @"\s*\[EXCL\]\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        question.Options.Add(text.Trim());
                        if (text != o) question.Exclusive.Add(question.Options.Count);
                    }
                    flag.Resolution = "researcher set " + res.SetOptions.Count + " answer options";
                }
                else if (res.SetValidation != null)
                {
                    var rule = QreParser.ParseValidation(res.SetValidation, "researcher: " + res.SetValidation);
                    if (rule == null)
                    {
                        gate.Blockers.Add("Researcher validation for " + flag.Question + " is not valid");
                        continue;
                    }
                    question.Validation = rule;
                    flag.Resolution = "researcher set validation: " + res.SetValidation;
                }
                else if (res.SetRouting != null)
                {
                    var parsed = res.SetRouting.Select(l => QreParser.ParseRouting(l, "researcher: " + l)).ToList();
                    if (parsed.Any(p => p == null))
                    {
                        gate.Blockers.Add("Researcher routing for " + flag.Question + " is not valid");
                        continue;
                    }
                    question.Routing.Clear();
                    question.Routing.AddRange(parsed);
                    flag.Resolution = "researcher set routing: " + string.Join("; ", res.SetRouting);
                }
                else
                {
                    gate.Blockers.Add("Resolution for " + flag.Question + " does nothing");
                    continue;
                }
                flag.Resolved = true;
            }

            RedirectAroundExcluded(spec);
            gate.Passed = gate.Blockers.Count == 0;
            return gate;
        }

        // A route to a question the researcher excluded is sent on to the place that question would have gone next,
        // so leaving a question out skips it instead of breaking the route.
        static void RedirectAroundExcluded(SurveySpec spec)
        {
            var byId = spec.Questions.ToDictionary(q => q.Id);
            foreach (var q in spec.Questions.Where(q => !q.Excluded))
            {
                foreach (var rule in q.Routing.Where(r => r.Action == "GOTO" && r.Target != null && byId.TryGetValue(r.Target, out var t) && t.Excluded))
                {
                    var target = rule.Target;
                    for (var step = 0; step < 100 && target != null && byId.TryGetValue(target, out var ex) && ex.Excluded; step++)
                    {
                        var next = ex.Routing.FirstOrDefault(r => r.Condition == null);
                        if (next == null)
                        {
                            var i = spec.Questions.IndexOf(ex);
                            target = i + 1 < spec.Questions.Count ? spec.Questions[i + 1].Id : null;
                            if (target == null) { rule.Action = "END"; rule.Target = null; }
                        }
                        else if (next.Action == "GOTO") target = next.Target;
                        else { rule.Action = next.Action; rule.Target = null; target = null; }
                    }
                    if (target != null) rule.Target = target;
                }
            }
        }

        // Parse + review gate. Throws if the gate blocks.
        public static SurveySpec ParseApproved(string qrePath, string approvalPath)
        {
            var spec = QreParser.Parse(Resolve(qrePath));
            var gate = ApplyApproval(spec, approvalPath);
            if (!gate.Passed) throw new InvalidOperationException("Review gate blocked: " + string.Join("; ", gate.Blockers));
            return spec;
        }

        // Writes a self-contained HTML dashboard (data inlined, no server) so a run can be read in any browser.
        public static void WriteDashboard(string path, object report)
        {
            var camel = new JsonSerializerOptions(Json) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var data = JsonSerializer.Serialize(report, camel).Replace("</", "<\\/");
            var html = DashboardTemplate.Html.Replace("/*DATA*/null", data);
            var full = Resolve(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, html);
        }

        public static UiRunResult LoadUiResults(string outputDir)
        {
            var full = Resolve(outputDir + "/ui_test_results.json");
            if (!File.Exists(full)) return null;
            try { return JsonSerializer.Deserialize<UiRunResult>(File.ReadAllText(full), Json); }
            catch (JsonException) { return null; }
        }

        public static StageEvent UiEvent(UiRunResult ui)
        {
            var ok = ui.Cases.Count > 0 && ui.Cases.All(c => c.Passed);
            return new StageEvent
            {
                Stage = "Survey robot",
                Status = ok ? "Passed" : "Failed",
                Detail = ui.Cases.Count(c => c.Passed) + " of " + ui.Cases.Count + " browser cases passed (last run " + ui.RanAt + ")",
                At = ui.RanAt
            };
        }

        // The UI robot runs on its own, after the pipeline. It adds its results to the last report and rebuilds the dashboard.
        public static void WriteDashboardWithUi(string outputDir, UiRunResult ui)
        {
            var reportPath = Resolve(outputDir + "/report.json");
            if (!File.Exists(reportPath)) return;

            var camel = new JsonSerializerOptions(Json) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var report = (JsonObject)CamelKeys(JsonNode.Parse(File.ReadAllText(reportPath)));
            report["uiTests"] = JsonSerializer.SerializeToNode(ui, camel);

            var events = report["events"] as JsonArray ?? new JsonArray();
            for (var i = events.Count - 1; i >= 0; i--)
                if ((string)events[i]["stage"] == "Survey robot") events.RemoveAt(i);
            events.Add(JsonSerializer.SerializeToNode(UiEvent(ui), camel));
            report["events"] = events;

            File.WriteAllText(reportPath, report.ToJsonString(Json));
            WriteDashboard(outputDir + "/dashboard.html", report);
        }

        // report.json holds PascalCase keys for model classes; the dashboard reads camelCase.
        static JsonNode CamelKeys(JsonNode node)
        {
            if (node is JsonObject obj)
            {
                var copy = new JsonObject();
                foreach (var kv in obj) copy[JsonNamingPolicy.CamelCase.ConvertName(kv.Key)] = CamelKeys(kv.Value);
                return copy;
            }
            if (node is JsonArray arr)
            {
                var copy = new JsonArray();
                foreach (var item in arr) copy.Add(CamelKeys(item));
                return copy;
            }
            return node?.DeepClone();
        }

        // Writes the respondent-facing survey for an approved spec. Nothing is launched or sent anywhere.
        public static void WriteSurvey(string path, SurveySpec spec)
        {
            var full = Resolve(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, SurveyGenerator.Html(spec));
        }

        public static StageEvent Event(string stage, string status, string detail)
        {
            return new StageEvent { Stage = stage, Status = status, Detail = detail, At = DateTime.Now.ToString("s") };
        }
    }
}
