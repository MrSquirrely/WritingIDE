using System.Collections.ObjectModel;

namespace WritingIDE.Core.Model;

public enum AuditSeverity {
    Critical,
    Major,
    Minor
}

/// <summary>A row of an audit's findings table.</summary>
public sealed class AuditFinding : ObservableObject {
    public int Number { get; set => SetProperty(ref field, value); }

    public AuditSeverity Severity { get; set => SetProperty(ref field, value); } = AuditSeverity.Minor;

    public string Category { get; set => SetProperty(ref field, value); } = "";

    /// <summary>A scene ID and a short quote (12 words or fewer), so the app can jump to the spot.</summary>
    public string Location { get; set => SetProperty(ref field, value); } = "";

    public string Issue { get; set => SetProperty(ref field, value); } = "";

    /// <summary>The style rule or bible entry the passage breaks ("S-POV-1", "CHR-wren-ashby").</summary>
    public string Source { get; set => SetProperty(ref field, value); } = "";

    public string SuggestedFix { get; set => SetProperty(ref field, value); } = "";
}

/// <summary>
/// A chapter's audit report (<c>audits/ch-NN.md</c>): continuity and style problems found by reading the chapter
/// against the bible, the recap and the style guide. An audit only reports; it changes nothing.
/// </summary>
public sealed class ChapterAudit : ObservableObject {
    public ChapterAudit() {
        Track(Header, nameof(Header));
        Track(Findings, nameof(Findings));
    }

    public FieldList Header { get; } = [];

    public string Verdict { get; set => SetProperty(ref field, value); } = "";

    public ObservableCollection<AuditFinding> Findings { get; } = [];

    public string OutlineAdherence { get; set => SetProperty(ref field, value); } = "";

    public string VoiceProfile { get; set => SetProperty(ref field, value); } = "";

    public string StyleMetrics { get; set => SetProperty(ref field, value); } = "";

    /// <summary>The "Suggested /revise Commands" section.</summary>
    public string SuggestedRevisions { get; set => SetProperty(ref field, value); } = "";

    /// <summary>Anything in the report that fitted none of the above, kept as it was written.</summary>
    public string Unsorted { get; set => SetProperty(ref field, value); } = "";

    public int Count(AuditSeverity severity) {
        return Findings.Count(finding => finding.Severity == severity);
    }
}