using System.ComponentModel;
using System.Windows;

using WritingIDE.Core.Workflow;

namespace WritingIDE.Views;

/// <summary>
/// Shows what a workflow step would change, one row per change with a tick. Nothing is saved here: the caller applies
/// the ticked rows when the dialog is accepted. Conflicts with fixed facts are shown and cannot be ticked.
/// </summary>
public partial class ForgeChangesDialog : Muzzle.Theme.Controls.MuzzleWindow {
    private readonly bool _allowEmpty;

    /// <param name="allowEmpty">True when accepting with nothing ticked still does something (Sync marks the chapter synced).</param>
    public ForgeChangesDialog(string heading, string intro, string acceptLabel, IReadOnlyList<ForgeChange> changes, IReadOnlyList<string> conflicts, IReadOnlyList<string> warnings, bool allowEmpty = false) {
        InitializeComponent();
        _allowEmpty = allowEmpty;
        Title = heading;
        HeadingText.Text = heading;
        IntroText.Text = intro;
        ApplyButton.Content = acceptLabel;
        Changes = changes;
        foreach (ForgeChange change in changes) {
            change.PropertyChanged += OnChanged;
        }
        Grid.ItemsSource = changes;
        ConflictList.ItemsSource = conflicts;
        ConflictPanel.Visibility = conflicts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        WarningList.ItemsSource = warnings;
        WarningPanel.Visibility = warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateState();
    }

    public IReadOnlyList<ForgeChange> Changes { get; }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) {
        UpdateState();
    }

    private void UpdateState() {
        int ticked = Changes.Count(static change => change.IsAccepted);
        ApplyButton.IsEnabled = _allowEmpty || (ticked > 0);
        StateText.Text = Changes.Count == 0 ? "Nothing would change." : $"{ticked} of {Changes.Count} will be saved.";
    }

    private void OnTickAll(object sender, RoutedEventArgs e) {
        foreach (ForgeChange change in Changes) {
            change.IsAccepted = true;
        }
    }

    private void OnUntickAll(object sender, RoutedEventArgs e) {
        foreach (ForgeChange change in Changes) {
            change.IsAccepted = false;
        }
    }

    private void OnApply(object sender, RoutedEventArgs e) {
        DialogResult = true;
    }
}