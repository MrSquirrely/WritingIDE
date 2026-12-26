namespace WritingIDE.Core.Model;

public enum PlotThreadStatus {
    Open,

    /// <summary>Moved forward since it was planted, but not paid off. Novel Forge's "advanced".</summary>
    Advanced,

    /// <summary>Paid off. Novel Forge writes "paid off ch-NN", with the chapter from <see cref="PlotThread.PaidOffIn"/>.</summary>
    Resolved,

    /// <summary>Dropped on purpose. Novel Forge has no word for this, so it is written as it is.</summary>
    Abandoned
}

/// <summary>
/// A plot thread or piece of foreshadowing: a promise the story makes ("the compass points out to sea") whose setups,
/// developments and payoffs are marked in the manuscript. A row of the bible's Open Threads table.
/// </summary>
public sealed class PlotThread(string name) : ObservableObject {
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The thread's permanent Novel Forge ID, such as <c>THR-the-compass</c>. Given by the project when the thread is added.</summary>
    public string ForgeId { get; set => SetProperty(ref field, value); } = "";

    public string Name { get; set => SetProperty(ref field, value); } = name;

    /// <summary>The setup: what was promised.</summary>
    public string Description { get; set => SetProperty(ref field, value); } = "";

    /// <summary>The chapter the thread was planted in ("ch-02").</summary>
    public string Planted { get; set => SetProperty(ref field, value); } = "";

    /// <summary>Where and how the writer means to pay it off.</summary>
    public string PlannedPayoff { get; set => SetProperty(ref field, value); } = "";

    /// <summary>The chapter that paid the thread off, once it is <see cref="PlotThreadStatus.Resolved"/>.</summary>
    public string PaidOffIn { get; set => SetProperty(ref field, value); } = "";

    public PlotThreadStatus Status { get; set => SetProperty(ref field, value); } = PlotThreadStatus.Open;

    /// <summary>The status as Novel Forge writes it: "open", "advanced", "paid off ch-12".</summary>
    public string ForgeStatus => Status switch {
        PlotThreadStatus.Advanced => "advanced",
        PlotThreadStatus.Resolved => PaidOffIn.Length > 0 ? $"paid off {PaidOffIn}" : "paid off",
        PlotThreadStatus.Abandoned => "abandoned",
        _ => "open"
    };

    /// <summary>Reads a Novel Forge status. Anything unrecognised leaves the thread open.</summary>
    public void SetForgeStatus(string text) {
        string status = ForgeTags.Strip(text).Trim();
        if (status.StartsWith("paid off", StringComparison.OrdinalIgnoreCase)) {
            Status = PlotThreadStatus.Resolved;
            string chapter = status["paid off".Length..].Trim();
            PaidOffIn = ChapterRef.TryParse(chapter, out ChapterRef parsed) ? parsed.ToString() : chapter;
        }
        else if (status.Equals("advanced", StringComparison.OrdinalIgnoreCase)) {
            Status = PlotThreadStatus.Advanced;
        }
        else if (status.Equals("abandoned", StringComparison.OrdinalIgnoreCase)) {
            Status = PlotThreadStatus.Abandoned;
        }
        else {
            Status = PlotThreadStatus.Open;
        }
    }

    public override string ToString() {
        return Name;
    }
}