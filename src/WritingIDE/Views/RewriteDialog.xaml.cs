using System.Windows;

namespace WritingIDE.Views;

/// <summary>Shows an AI rewrite next to the original; the writer edits it and decides.</summary>
public partial class RewriteDialog : Muzzle.Theme.Controls.MuzzleWindow {
    public RewriteDialog(string original, string suggestion) {
        InitializeComponent();
        OriginalBox.Text = original;
        SuggestionBox.Text = suggestion;
    }

    /// <summary>The same side-by-side review for a workflow step, with its own title, hint and column labels.</summary>
    public RewriteDialog(string original, string suggestion, string title, string hint, string originalLabel, string suggestionLabel) : this(original, suggestion) {
        Title = title;
        HintText.Text = hint;
        OriginalLabel.Text = originalLabel;
        SuggestionLabel.Text = suggestionLabel;
    }

    public string Result => SuggestionBox.Text;

    private void OnReplace(object sender, RoutedEventArgs e) {
        DialogResult = true;
    }

    private void OnCopy(object sender, RoutedEventArgs e) {
        Clipboard.SetText(SuggestionBox.Text);
        WritingIDE.ViewModels.MainViewModel.Notify("Copied the suggestion.");
    }
}