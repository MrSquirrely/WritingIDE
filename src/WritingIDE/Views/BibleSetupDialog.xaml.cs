using System.ComponentModel;
using System.Windows;

using WritingIDE.Core.Ai;
using WritingIDE.Core.Model;
using WritingIDE.Core.Workflow;
using WritingIDE.ViewModels;

namespace WritingIDE.Views;

/// <summary>The Bible step: lists the gaps in the bible and takes an answer for each. Nothing is saved until the dialog is accepted.</summary>
public partial class BibleSetupDialog : Muzzle.Theme.Controls.MuzzleWindow {
    /// <summary>The most gaps sent to an AI at once, so the request stays small.</summary>
    private const int MaxGapsForAi = 60;

    private readonly MainViewModel _shell;
    private readonly NovelProject _project;

    public BibleSetupDialog(MainViewModel shell, NovelProject project) {
        InitializeComponent();
        _shell = shell;
        _project = project;
        Gaps = BibleStep.FindGaps(project);
        foreach (BibleGap gap in Gaps) {
            gap.PropertyChanged += OnGapChanged;
        }
        Grid.ItemsSource = Gaps;
        IReadOnlyList<string> missing = BibleStep.MissingParts(project);
        MissingList.ItemsSource = missing;
        MissingPanel.Visibility = missing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SuggestButton.Visibility = Gaps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateState();
    }

    public IReadOnlyList<BibleGap> Gaps { get; }

    private void OnGapChanged(object? sender, PropertyChangedEventArgs e) {
        UpdateState();
    }

    private void UpdateState() {
        int answered = Gaps.Count(static gap => gap.Answer.Trim().Length > 0);
        SaveButton.IsEnabled = answered > 0;
        StateText.Text = Gaps.Count == 0 ? "The bible has no gaps in the fields this setup asks about." : $"{Gaps.Count} gap(s); {answered} answered.";
    }

    private async void OnSuggest(object sender, RoutedEventArgs e) {
        List<BibleGap> open = Gaps.Where(static gap => gap.Answer.Trim().Length == 0).Take(MaxGapsForAi).ToList();
        if (open.Count == 0) {
            return;
        }
        string? reply = await _shell.Ai.RunAsync("Bible setup", ForgePrompts.BibleGaps(_project, open));
        if (reply is null) {
            return;
        }
        int filled = BibleStep.ReadAnswers(reply, open);
        MainViewModel.Notify(filled == 0 ? "The AI had no suggestions it could support from the bible." : $"The AI suggested {filled} answer(s). Read and edit them before saving.",
            filled == 0 ? MainViewModel.NotificationKind.Warning : MainViewModel.NotificationKind.Info);
    }

    private void OnSave(object sender, RoutedEventArgs e) {
        Grid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, exitEditingMode: true);
        DialogResult = true;
    }
}