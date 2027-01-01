using System.Collections.Generic;

namespace researchcopilot
{
    // The neutral survey spec: single source of truth for generation, tests, traceability.
    public class SurveySpec
    {
        public string Title { get; set; }
        public string Source { get; set; }
        public List<SurveyQuestion> Questions { get; set; } = new List<SurveyQuestion>();
        public List<ParserFlag> Flags { get; set; } = new List<ParserFlag>();
    }

    public class SurveyQuestion
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public string Type { get; set; }
        public bool Required { get; set; } = true;
        public bool Excluded { get; set; }
        public List<string> Options { get; set; } = new List<string>();
        public ValidationRule Validation { get; set; }
        public List<RouteRule> Routing { get; set; } = new List<RouteRule>();
        // Grid questions: the rows, and the answer scale shared by every row (label position = answer code).
        public List<GridRow> Rows { get; set; } = new List<GridRow>();
        public List<string> Scale { get; set; } = new List<string>();
        // Programmer notes and scale labels from the QRE, kept for the reviewer.
        public List<string> Notes { get; set; } = new List<string>();
        // Single-answer question whose chosen option is shown in later text as [PipeAs].
        public string PipeAs { get; set; }
        // Option positions that cannot be combined with any other option.
        public List<int> Exclusive { get; set; } = new List<int>();
        // Who answers it ("ACCOUNT MANAGER", "TECHNICAL"), from [TEAM: ...] on the question or its section. Null when the QRE names no teams.
        public string Team { get; set; }
        // Where the robot reads the value from before sending ("Arunika Accounts, Segment"). Set = the respondent never sees the question;
        // routing treats the value like any answer.
        public string RobotFills { get; set; }
        // The playbook signal this answer feeds ("am_relationship"), from [SIGNAL: ...]. For a choice signal,
        // option n stands for the signal's nth allowed value in the playbook.
        public string Signal { get; set; }
        // Traceability: the QRE lines this question was built from.
        public List<string> SourceLines { get; set; } = new List<string>();
    }

    // One person's turn at a questionnaire: who answers, for which account, and the values the robot read from the systems.
    // The page shows only this team's questions and takes robot-filled answers from Prefill.
    public class Sitting
    {
        public string Team { get; set; }
        public string AccountId { get; set; }
        public string AccountName { get; set; }
        public string Respondent { get; set; }
        public Dictionary<string, double> Prefill { get; set; } = new Dictionary<string, double>();
    }

    public class GridRow
    {
        public string Text { get; set; }
        // A row is left out when HideIf matches, or when ShowIf is set and does not match.
        public string HideIf { get; set; }
        public string ShowIf { get; set; }
        public bool AttentionCheck { get; set; }
    }

    public class ValidationRule
    {
        public string Kind { get; set; }   // range | minSelections | maxLength
        public double? Min { get; set; }
        public double? Max { get; set; }
        public string SourceText { get; set; }
    }

    public class RouteRule
    {
        public string Condition { get; set; }   // null = default branch
        public string Action { get; set; }      // GOTO | TERMINATE | END
        public string Target { get; set; }
        public string SourceText { get; set; }
    }

    public class ParserFlag
    {
        public string Question { get; set; }
        public string Kind { get; set; }
        public string Text { get; set; }
        public bool Resolved { get; set; }
        public string Resolution { get; set; }
    }

    public class Clause
    {
        public string QuestionId { get; set; }
        public string Op { get; set; }
        public double Value { get; set; }
    }

    public class ApprovalFile
    {
        public string ApprovedBy { get; set; }
        public bool Approved { get; set; }
        public bool LaunchApproved { get; set; }
        public List<ApprovalResolution> Resolutions { get; set; } = new List<ApprovalResolution>();
    }

    public class ApprovalResolution
    {
        public string Question { get; set; }
        public string Kind { get; set; }
        public List<string> SetRouting { get; set; }
        public bool Exclude { get; set; }
        // The researcher supplies a validation rule in the supported wording, e.g. "whole number between 0 and 100".
        public string SetValidation { get; set; }
        // The researcher supplies the answer list for a carry-forward placeholder ("[EXCL]" at the end marks an exclusive option).
        public List<string> SetOptions { get; set; }
        // The researcher confirms the flagged line is harmless (a programming note, for example).
        public bool Ignore { get; set; }
    }

    public class GateResult
    {
        public bool Passed { get; set; }
        public List<string> Blockers { get; set; } = new List<string>();
    }

    public class RunResult
    {
        public List<string> Path { get; set; } = new List<string>();
        public string Outcome { get; set; }
        public string Detail { get; set; }
    }

    public class ValidationResult
    {
        public bool Ok { get; set; }
        public string Reason { get; set; }
    }

    public class CaseResult
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Kind { get; set; }
        public bool Passed { get; set; }
        public string Expected { get; set; }
        public string Actual { get; set; }
    }

    // One run of the UI robot: what it checked in the browser and when.
    public class UiRunResult
    {
        public string RanAt { get; set; }
        public string Summary { get; set; }
        public List<CaseResult> Cases { get; set; } = new List<CaseResult>();
    }

    public class StageEvent
    {
        public string Stage { get; set; }
        public string Status { get; set; }
        public string Detail { get; set; }
        public string At { get; set; }
    }
}
