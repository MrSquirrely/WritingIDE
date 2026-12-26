using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

using WritingIDE.Core.Import;
using WritingIDE.Core.Model;

namespace WritingIDE.Views;

/// <summary>
/// Reads a Novel Forge folder or file and shows what importing it would do: counts by type, what is new, what updates
/// something in the project, what shares a name and needs a decision, and what could not be read. Nothing is changed
/// here; the caller applies <see cref="Plan"/> when the dialog is accepted.
/// </summary>
public partial class ForgeImportDialog : Muzzle.Theme.Controls.MuzzleWindow {
    private readonly NovelProject _project;
    private readonly Func<Chapter, string> _getChapterText;
    private readonly Action<Chapter, string> _setChapterText;
    private readonly bool _ready;
    private ForgeDocument? _document;

    public ForgeImportDialog(NovelProject project, Func<Chapter, string> getChapterText, Action<Chapter, string> setChapterText) {
        InitializeComponent();
        _project = project;
        _getChapterText = getChapterText;
        _setChapterText = setChapterText;
        if (project.IsSeries) {
            TargetBookPanel.Visibility = Visibility.Visible;
            TargetBookBox.ItemsSource = project.Books;
            TargetBookBox.SelectedIndex = project.Books.Count - 1;
        }
        _ready = true;
        UpdateState();
    }

    /// <summary>What the writer agreed to, or null until a source has been read.</summary>
    public ForgeImportPlan? Plan { get; private set; }

    /// <summary>Set when the chosen file is not Novel Forge and the writer asked for the ordinary importer instead.</summary>
    public bool UseOrdinaryImport { get; private set; }

    private void OnChooseFolder(object sender, RoutedEventArgs e) {
        Muzzle.Theme.Controls.MuzzleFolderDialog dialog = new() { Title = "Novel Forge Project Folder", InitialDirectory = InitialDirectory() };
        if (dialog.ShowDialog(this) == true) {
            Read(dialog.FolderName);
        }
    }

    private void OnChooseFile(object sender, RoutedEventArgs e) {
        Muzzle.Theme.Controls.MuzzleOpenFileDialog dialog = new() { Title = "Novel Forge File", Filter = ForgeReader.FileFilter, InitialDirectory = InitialDirectory() };
        if (dialog.ShowDialog(this) == true) {
            Read(dialog.FileName);
        }
    }

    private string? InitialDirectory() {
        string current = SourceBox.Text;
        string? folder = Directory.Exists(current) ? current : File.Exists(current) ? Path.GetDirectoryName(current) : _project.DirectoryPath;
        return Directory.Exists(folder) ? folder : null;
    }

    private void Read(string path) {
        SourceBox.Text = path;
        _document = ForgeReader.Read(path);
        if (!_document.IsNovelForge && File.Exists(path)) {
            MessageBoxResult answer = Muzzle.Theme.Controls.MessageBox.Show(this,
                $"\"{Path.GetFileName(path)}\" does not look like a Novel Forge file: it is not a story bible, style guide, story recap, outline, chapter or audit.\n\nOpen the ordinary importer for it instead?",
                "Not a Novel Forge file", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes) {
                UseOrdinaryImport = true;
                DialogResult = false;
                return;
            }
        }
        Rebuild();
    }

    private void OnBookChanged(object sender, SelectionChangedEventArgs e) {
        if (_ready) {
            // Chapters are matched inside one book, so another book means another plan.
            Rebuild();
        }
    }

    private void Rebuild() {
        foreach (ForgePlanItem item in Plan?.Items ?? []) {
            item.PropertyChanged -= OnItemChanged;
        }
        Plan = _document is null ? null : ForgeImporter.Plan(_project, _document, new ForgeImportOptions {
            Book = TargetBookBox.SelectedItem as Book,
            GetChapterText = _getChapterText,
            SetChapterText = _setChapterText
        });
        foreach (ForgePlanItem item in Plan?.Items ?? []) {
            item.PropertyChanged += OnItemChanged;
        }
        ItemGrid.ItemsSource = Plan?.Items;
        CountGrid.ItemsSource = Plan?.Counts;
        FilesText.Text = _document is null ? "" : _document.Files.Count == 1 ? "1 file read." : $"{_document.Files.Count} files read.";
        LinkStyleCheck.Visibility = _document?.StyleGuide is null ? Visibility.Collapsed : Visibility.Visible;
        LinkStyleCheck.IsChecked = (_document?.StyleGuidePath.Length ?? 0) > 0;

        List<string> lines = [];
        if (Plan is not null) {
            lines.AddRange(Plan.Unreadable.Select(static problem => $"Could not be read: {problem}"));
            lines.AddRange(Plan.Problems.Where(static problem => !problem.IsUnreadable).Select(static problem => $"Note: {problem}"));
            lines.AddRange(Plan.BrokenReferences.Select(static reference => $"Broken reference: {reference}. No entry, thread, arc or style rule has this ID."));
        }
        ProblemBox.Text = string.Join(Environment.NewLine, lines);
        ProblemBox.Visibility = ProblemLabel.Visibility = lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateState();
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e) {
        if (e.PropertyName == nameof(ForgePlanItem.Choice)) {
            UpdateState();
        }
    }

    private void UpdateState() {
        int undecided = Plan?.Items.Count(static item => item.Choice is null) ?? 0;
        int chosen = Plan?.Items.Count(static item => item.Choice is ForgeChoice choice && (choice != ForgeChoice.Skip)) ?? 0;
        ImportButton.IsEnabled = (Plan is not null) && (undecided == 0) && (chosen > 0);
        StateText.Text = Plan is null ? "Choose a folder or a file to see what it holds."
            : Plan.Items.Count == 0 ? "Nothing to import was found there."
            : undecided == 1 ? "1 item has the same name as something in your project but a different ID. Choose Merge, Keep both or Skip for it."
            : undecided > 1 ? $"{undecided} items have the same name as something in your project but a different ID. Choose Merge, Keep both or Skip for each."
            : chosen == 0 ? "Everything is set to Skip."
            : $"{chosen} of {Plan.Items.Count} items will be imported.";
    }

    private void OnImport(object sender, RoutedEventArgs e) {
        if (Plan is null || !Plan.IsReady) {
            return;
        }
        Plan.Options = Plan.Options with { LinkStyleGuide = LinkStyleCheck.IsChecked == true };
        DialogResult = true;
    }
}