using System.Windows;
using System.Windows.Controls;

using WritingIDE.Core.Analysis;
using WritingIDE.Core.Model;
using WritingIDE.Core.Workflow;
using WritingIDE.ViewModels;

namespace WritingIDE.Views;

/// <summary>A row of the Draft step: one outlined scene and whether the chapter has prose for it.</summary>
public sealed record DraftSceneRow(OutlineScene Scene, int Number, string Title, string Goal, string State);

/// <summary>The Draft step: the outlined scenes of a chapter, with what is written of each. The shell makes every change.</summary>
public partial class DraftStepDialog : Muzzle.Theme.Controls.MuzzleWindow {
    private readonly MainViewModel _shell;
    private readonly Chapter _chapter;
    private readonly ChapterOutline _outline;

    public DraftStepDialog(MainViewModel shell, Chapter chapter, ChapterOutline outline, IReadOnlyList<string> warnings) {
        InitializeComponent();
        _shell = shell;
        _chapter = chapter;
        _outline = outline;
        HeadingText.Text = $"Draft {chapter.ForgeId} \u2014 {chapter.Title}";
        WarningList.ItemsSource = warnings;
        WarningPanel.Visibility = warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DraftedBox.IsChecked = outline.Status == OutlineStatus.Drafted;
        Reload();
    }

    private void Reload() {
        int selected = Math.Max(0, Grid.SelectedIndex);
        string text = _shell.GetChapterText(_chapter);
        List<DraftSceneRow> rows = [];
        foreach (OutlineScene scene in _outline.Scenes) {
            bool hasMarkers = DraftStep.SceneRange(text, _chapter.ForgeId, scene.Number) is not null;
            int words = TextStatistics.CountWords(DraftStep.SceneText(text, _chapter.ForgeId, scene.Number));
            rows.Add(new DraftSceneRow(scene, scene.Number, scene.Title, scene.Fields.Get("Scene goal"),
                !hasMarkers ? "not laid out" : words == 0 ? "laid out, empty" : $"{words:N0} words"));
        }
        Grid.ItemsSource = rows;
        Grid.SelectedIndex = rows.Count == 0 ? -1 : Math.Min(selected, rows.Count - 1);
        LayOutButton.IsEnabled = rows.Any(static row => row.State == "not laid out");
        AiButton.IsEnabled = Grid.SelectedItem is not null;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) {
        AiButton.IsEnabled = Grid.SelectedItem is not null;
    }

    private void OnLayOut(object sender, RoutedEventArgs e) {
        _shell.LayOutScenes(_chapter);
        Reload();
    }

    private async void OnDraftWithAi(object sender, RoutedEventArgs e) {
        if (Grid.SelectedItem is DraftSceneRow row) {
            await _shell.DraftSceneAsync(_chapter, row.Scene, this);
            Reload();
        }
    }

    private void OnOpenChapter(object sender, RoutedEventArgs e) {
        _shell.OpenChapter(_chapter);
        Close();
    }

    private void OnDraftedChanged(object sender, RoutedEventArgs e) {
        _outline.Status = DraftedBox.IsChecked == true ? OutlineStatus.Drafted : OutlineStatus.Approved;
    }
}