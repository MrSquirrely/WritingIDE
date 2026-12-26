using System.IO;
using System.Windows;
using System.Windows.Controls;

using WritingIDE.Core.Model;

namespace WritingIDE.Views;

/// <summary>What the Style step should do.</summary>
public enum StyleStepMode {
    Create,
    DraftWithAi,
    Import,
    Switch
}

/// <summary>The Style step's question: start a guide, draft one from the chapters, import one, or switch to a shared one. Changes nothing itself.</summary>
public partial class StyleStepDialog : Muzzle.Theme.Controls.MuzzleWindow {
    private readonly NovelProject _project;

    public StyleStepDialog(NovelProject project) {
        InitializeComponent();
        _project = project;
        StyleGuide? guide = project.StyleGuide;
        CurrentText.Text = guide is null
            ? "This project has no style guide yet."
            : $"Now: {(guide.Name.Length > 0 ? guide.Name : "an unnamed guide")}{(guide.Header.Get("Version").Length > 0 ? $", version {guide.Header.Get("Version")}" : "")}, {guide.Rules.Count()} rule(s)"
                + (guide.IsShared ? $", shared from {guide.ExternalPath}." : ", kept in this project.");
        KeepText.Visibility = guide is null ? Visibility.Collapsed : Visibility.Visible;
        NameBox.Text = project.Name;
        UpdateState();
    }

    public StyleStepMode Mode => AiRadio.IsChecked == true ? StyleStepMode.DraftWithAi
        : ImportRadio.IsChecked == true ? StyleStepMode.Import
        : SwitchRadio.IsChecked == true ? StyleStepMode.Switch
        : StyleStepMode.Create;

    public string GuideName => NameBox.Text.Trim();

    public string GuidePath => PathBox.Text.Trim().Trim('"');

    private void OnModeChanged(object sender, RoutedEventArgs e) {
        UpdateState();
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) {
        UpdateState();
    }

    private void UpdateState() {
        if (OkButton is null || NamePanel is null || PathPanel is null) {
            return;
        }
        bool needsPath = Mode is StyleStepMode.Import or StyleStepMode.Switch;
        NamePanel.IsEnabled = !needsPath;
        PathPanel.IsEnabled = needsPath;
        OkButton.IsEnabled = needsPath ? File.Exists(GuidePath) || Directory.Exists(GuidePath) : GuideName.Length > 0;
        OkButton.Content = Mode switch {
            StyleStepMode.DraftWithAi => "Draft with AI",
            StyleStepMode.Import => "Import",
            StyleStepMode.Switch => "Switch",
            _ => "Start the guide"
        };
    }

    private void OnChooseFile(object sender, RoutedEventArgs e) {
        Muzzle.Theme.Controls.MuzzleOpenFileDialog dialog = new() { Title = "Style Guide File", Filter = "Markdown (*.md)|*.md|All files (*.*)|*.*" };
        if (dialog.ShowDialog(this) == true) {
            PathBox.Text = dialog.FileName;
        }
    }

    private void OnChooseFolder(object sender, RoutedEventArgs e) {
        Muzzle.Theme.Controls.MuzzleFolderDialog dialog = new() { Title = "Style Guide Folder", InitialDirectory = Directory.Exists(_project.DirectoryPath) ? _project.DirectoryPath : null };
        if (dialog.ShowDialog(this) == true) {
            PathBox.Text = dialog.FolderName;
        }
    }

    private void OnOk(object sender, RoutedEventArgs e) {
        DialogResult = true;
    }
}