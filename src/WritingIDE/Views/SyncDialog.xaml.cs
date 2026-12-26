using System.Windows;
using System.Windows.Controls;

using WritingIDE.Core.Ai;
using WritingIDE.Core.Analysis;
using WritingIDE.Core.Model;
using WritingIDE.Core.Workflow;
using WritingIDE.ViewModels;

namespace WritingIDE.Views;

/// <summary>
/// The Sync step: a record of what happened in a finished chapter, filled in by hand or by an AI that read the prose.
/// The record changes nothing. Review turns it into proposed changes, and only the approved ones are saved.
/// </summary>
public partial class SyncDialog : Muzzle.Theme.Controls.MuzzleWindow {
    private readonly MainViewModel _shell;
    private readonly NovelProject _project;
    private readonly Chapter _chapter;
    private readonly string _text;
    private readonly SyncDraft _draft;

    public SyncDialog(MainViewModel shell, NovelProject project, Chapter chapter, string text) {
        InitializeComponent();
        _shell = shell;
        _project = project;
        _chapter = chapter;
        _text = text;
        _draft = ForgeSync.Prefill(project, chapter, text);
        Title = $"Sync {chapter.ForgeId}";
        HeadingText.Text = $"Sync {chapter.ForgeId} \u2014 {chapter.Title}";
        IReadOnlyList<string> warnings = ForgeOrder.SyncWarnings(project, chapter, shell.GetChapterText);
        WarningList.ItemsSource = warnings;
        WarningPanel.Visibility = warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        RecapEditor.Fields = _draft.Recap;
        BeatColumn.ItemsSource = (project.BeatSheet?.Beats ?? []).Concat(project.Arcs.SelectMany(static arc => arc.Beats)).Select(static beat => beat.Name).Where(static name => name.Length > 0).Distinct().ToList();
        KindColumn.ItemsSource = EntityKindInfo.All.Where(static info => info.Kind != EntityKind.Lore).Select(static info => info.DisplayName).ToList();
        StateGrid.ItemsSource = _draft.States;
        RelationshipGrid.ItemsSource = _draft.Relationships;
        WorldGrid.ItemsSource = _draft.World;
        ThreadGrid.ItemsSource = _draft.Threads;
        BeatGrid.ItemsSource = _draft.Beats;
        NameGrid.ItemsSource = _draft.NewNames;
        FlagGrid.ItemsSource = _draft.Flags;
        ShowDraft();
        StateText.Text = $"{TextStatistics.CountWords(text):N0} words in the chapter.";
    }

    /// <summary>The approved proposal, after the dialog is accepted. The caller saves it.</summary>
    public SyncProposal? Proposal { get; private set; }

    /// <summary>Puts the record's single values into their boxes (after it is prefilled, or read by the AI).</summary>
    private void ShowDraft() {
        DateBox.Text = _draft.Timeline.StoryDate;
        ElapsedBox.Text = _draft.Timeline.Elapsed;
        LocationsBox.Text = _draft.Timeline.Locations;
        PovBox.Text = _draft.Timeline.PointOfView;
        StoryBox.Text = _draft.StorySoFar;
        ConflictBox.Text = string.Join(Environment.NewLine, _draft.Conflicts);
    }

    private void ReadBoxes() {
        foreach (DataGrid grid in new[] { StateGrid, RelationshipGrid, WorldGrid, ThreadGrid, BeatGrid, NameGrid, FlagGrid }) {
            grid.CommitEdit(DataGridEditingUnit.Row, exitEditingMode: true);
        }
        _draft.Timeline.StoryDate = DateBox.Text;
        _draft.Timeline.Elapsed = ElapsedBox.Text;
        _draft.Timeline.Locations = LocationsBox.Text;
        _draft.Timeline.PointOfView = PovBox.Text;
        _draft.StorySoFar = StoryBox.Text;
        _draft.Conflicts.Clear();
        _draft.Conflicts.AddRange(ConflictBox.Text.Split('\n').Select(static line => line.Trim()).Where(static line => line.Length > 0));
    }

    private void OnStoryChanged(object sender, TextChangedEventArgs e) {
        int words = TextStatistics.CountWords(StoryBox.Text);
        StoryLabel.Text = $"Story so far (the whole book, including this chapter): {words} of {StoryRecap.StorySoFarWordLimit} words"
            + (words > StoryRecap.StorySoFarWordLimit ? " \u2014 over the limit; fold older events into an arc digest" : "");
    }

    private async void OnReadWithAi(object sender, RoutedEventArgs e) {
        ReadBoxes();
        string? reply = await _shell.Ai.RunAsync("Sync", ForgePrompts.Sync(_project, _chapter, _text));
        if (reply is null) {
            return;
        }
        if (!ForgeSync.TryRead(reply, _draft)) {
            _shell.Log($"Sync: the AI's reply could not be read as a record.\n{reply}");
            MainViewModel.Notify("The AI's reply could not be read as a record (it is in the Output window). Nothing was filled in.", MainViewModel.NotificationKind.Warning);
            return;
        }
        ShowDraft();
        MainViewModel.Notify("The AI filled in the record from the chapter. Check every tab before you review the changes.");
    }

    private void OnReview(object sender, RoutedEventArgs e) {
        ReadBoxes();
        SyncProposal proposal = ForgeSync.Propose(_project, _chapter, _draft, _shell.GetChapterText);
        ForgeChangesDialog review = new(
            $"Sync {_chapter.ForgeId}: review the changes",
            "Tick what should be saved. Saving also marks the chapter as synced and moves \"last synced\" and \"state as of\" on. Fixed facts, outlines and the chapter's prose are not touched.",
            "Save and mark synced", proposal.Changes, proposal.Conflicts, proposal.Warnings, allowEmpty: true) { Owner = this };
        if (review.ShowDialog() == true) {
            Proposal = proposal;
            DialogResult = true;
        }
    }
}