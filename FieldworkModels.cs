using System.Collections.Generic;
using System.Text.Json;

namespace researchcopilot
{
    // The researcher's fieldwork plan: how many completes, in which quota cells, and when a report may open.
    public class FieldworkPlan
    {
        public string SurveyName { get; set; }
        public int TargetN { get; set; }
        // Plans below this total are rejected: the margin of error would be too wide to report.
        public int MinTotal { get; set; } = 100;
        // The report opens once completes reach this share of the target.
        public int GatePercent { get; set; } = 25;
        // A quota cell with fewer completes than this is shown as "indicative only".
        public int IndicativeBelow { get; set; } = 30;
        public List<QuotaDef> Quotas { get; set; } = new List<QuotaDef>();
        // Survey-specific numbers the researcher can pick for the one-page report.
        public List<StatDef> StatMenu { get; set; } = new List<StatDef>();
    }

    public class QuotaDef
    {
        public string Name { get; set; }
        // A single-answer screener question, e.g. S4 (region).
        public string Variable { get; set; }
        public List<QuotaCell> Cells { get; set; } = new List<QuotaCell>();
    }

    public class QuotaCell
    {
        public string Label { get; set; }
        // Answer codes (option positions) that count towards this cell.
        public List<int> Codes { get; set; } = new List<int>();
        public int Target { get; set; }
        // A minimum is met when reached; a normal target is the number wanted.
        public bool Minimum { get; set; }
    }

    public class StatDef
    {
        public string Id { get; set; }
        public string Label { get; set; }
        // nps (0 to 10 question), share (percent answering one of Codes), mean (average answer code).
        public string Kind { get; set; }
        public string Question { get; set; }
        public List<int> Codes { get; set; } = new List<int>();
    }

    public class StatSelection
    {
        public string ChosenBy { get; set; }
        public List<string> Stats { get; set; } = new List<string>();
    }

    public class FieldResponse
    {
        public string Id { get; set; }
        public string Outcome { get; set; }
        public List<string> Path { get; set; } = new List<string>();
        public Dictionary<string, JsonElement> Answers { get; set; } = new Dictionary<string, JsonElement>();
        public bool Synthetic { get; set; }
    }

    public class CellStatus
    {
        public string Label { get; set; }
        public int Target { get; set; }
        public bool Minimum { get; set; }
        public int Achieved { get; set; }
        public string State { get; set; }
    }

    public class QuotaStatus
    {
        public string Name { get; set; }
        public string Variable { get; set; }
        public List<CellStatus> Cells { get; set; } = new List<CellStatus>();
    }

    public class FieldStatus
    {
        public string Survey { get; set; }
        public int TargetN { get; set; }
        public int Completes { get; set; }
        public int ScreenOuts { get; set; }
        public double PercentOfTarget { get; set; }
        public int GatePercent { get; set; }
        public int CompletesNeeded { get; set; }
        public bool GateOpen { get; set; }
        public double MarginOfError { get; set; }
        public bool AllSynthetic { get; set; }
        public List<QuotaStatus> Quotas { get; set; } = new List<QuotaStatus>();
    }

    public class MenuItem
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public string Value { get; set; }
        public int Base { get; set; }
    }
}
