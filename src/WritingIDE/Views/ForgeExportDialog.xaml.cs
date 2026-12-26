using System.IO;
using System.Windows;

using WritingIDE.Core.Export;
using WritingIDE.Core.Import;
using WritingIDE.Core.Model;

namespace WritingIDE.Views;

/// <summary>
/// Chooses a folder and the form of the bible, recap and style guide, and shows every file the export would write and
/// what is in the folder now. Nothing is written here; the caller writes <see cref="Plan"/> when the dialog is accepted.
/// </summary>
public partial class ForgeExportDialog : Muzzle.Theme.Controls.MuzzleWindow {
    private readonly NovelProject _project;
    private readonly Func<Chapter, string> _getChapterText;
    private bool _ready;

    public ForgeExportDialog(NovelProject project, Func<Chapter, string> getChapterText, Book? currentBook) {
        InitializeComponent();
        _project = project;
        _getChapterText = getChapterText;
        BibleBox.SelectedIndex = RecapBox.SelectedIndex = StyleBox.SelectedIndex = 0;
        if (project.IsSeries) {
            BookPanel.Visibility = Visibility.Visible;
            BookBox.ItemsSource = project.Books;
            BookBox.SelectedItem = currentBook ?? project.Books.FirstOrDefault();
        }
        SharedStyleCheck.Visibility = project.StyleGuide?.IsShared == true ? Visibility.Visible : Visibility.Collapsed;
        _ready = true;
        Rebuild();
    }

    /// <summary>What the writer agreed to write, or null until a folder has been chosen.</summary>
    public ForgeExportPlan? Plan { get; private set; }

    private void OnChooseFolder(object sender, RoutedEventArgs e) {
        string? initial = Directory.Exists(FolderBox.Text) ? FolderBox.Text : _project.DirectoryPath;
        Muzzle.Theme.Controls.MuzzleFolderDialog dialog = new() { Title = "Novel Forge Folder", InitialDirectory = Directory.Exists(initial) ? initial : null };
        if (dialog.ShowDialog(this) != true) {
            return;
        }
        FolderBox.Text = dialog.FolderName;
        // Start from the form the folder already uses, so an export does not rearrange it unasked.
        _ready = false;
        BibleBox.SelectedIndex = HasFiles(dialog.FolderName, ForgeReader.BibleFolder) ? 1 : 0;
        RecapBox.SelectedIndex = HasFiles(dialog.FolderName, ForgeReader.RecapFolder) ? 1 : 0;
        StyleBox.SelectedIndex = HasFiles(dialog.FolderName, ForgeReader.StyleFolder) ? 1 : 0;
        _ready = true;
        Rebuild();
    }

    private static bool HasFiles(string root, string folder) {
        string path = Path.Combine(root, folder);
        return Directory.Exists(path) && Directory.EnumerateFiles(path, "*.md").Any();
    }

    private void OnOptionChanged(object sender, RoutedEventArgs e) {
        if (_ready) {
            Rebuild();
        }
    }

    private static ForgeStoreForm Form(System.Windows.Controls.ComboBox box) {
        return box.SelectedIndex == 1 ? ForgeStoreForm.Folder : ForgeStoreForm.SingleFile;
    }

    private void Rebuild() {
        Plan = null;
        List<string> lines = [];
        if (FolderBox.Text.Length > 0) {
            try {
                Plan = ForgeExporter.Plan(_project, FolderBox.Text, new ForgeExportOptions {
                    Bible = Form(BibleBox),
                    Recap = Form(RecapBox),
                    StyleGuide = Form(StyleBox),
                    Book = BookBox.SelectedItem as Book,
                    GetChapterText = _getChapterText,
                    AddSceneMarkers = MarkersCheck.IsChecked == true,
                    WriteSharedStyleGuide = SharedStyleCheck.IsChecked == true
                });
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                lines.Add($"The folder could not be read: {exception.Message}");
            }
        }
        FileGrid.ItemsSource = Plan?.Files;
        if (Plan is not null) {
            lines.AddRange(Plan.Stale.Select(static stale => $"{stale} is the other form of something this export writes. Novel Forge would read the wrong one, so it will be moved into .novel-forge/archive."));
            lines.AddRange(Plan.Warnings);
        }
        WarningBox.Text = string.Join(Environment.NewLine, lines);
        WarningBox.Visibility = WarningLabel.Visibility = lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        int added = Plan?.Files.Count(static file => file.State == ForgeFileState.New) ?? 0;
        int changed = Plan?.Files.Count(static file => file.State == ForgeFileState.Changed) ?? 0;
        ExportButton.IsEnabled = (Plan is not null) && ((added + changed + Plan.Stale.Count) > 0);
        StateText.Text = Plan is null ? "Choose a folder to see what would be written."
            : Plan.Files.Count == 0 ? "There is nothing to export yet."
            : (added + changed + Plan.Stale.Count) == 0 ? "The folder already matches the project. Nothing to write."
            : changed > 0 ? $"{added} new, {changed} replaced (each archived first), {Plan.Files.Count - added - changed} unchanged."
            : $"{added} new, {Plan.Files.Count - added} unchanged.";
    }

    private void OnExport(object sender, RoutedEventArgs e) {
        if (Plan is not null) {
            DialogResult = true;
        }
    }
}