using System.ComponentModel;
using System.Windows;

using WritingIDE.Core.Analysis;
using WritingIDE.Core.Model;
using WritingIDE.ViewModels;

namespace WritingIDE.Views;

/// <summary>
/// Lists every legacy Lore entry with a suggested Novel Forge kind. Nothing is changed here; the caller reclassifies
/// the rows whose kind is no longer Lore when the dialog is accepted.
/// </summary>
public partial class LoreReclassifyDialog : Muzzle.Theme.Controls.MuzzleWindow {
    public LoreReclassifyDialog(NovelProject project) {
        InitializeComponent();
        Rows = project.Entities.Where(static entity => entity.Kind == EntityKind.Lore).Select(static entity => new LoreRow(entity, ForgeLinks.SuggestKind(entity))).ToList();
        foreach (LoreRow row in Rows) {
            row.PropertyChanged += OnRowChanged;
        }
        Grid.ItemsSource = Rows;
        UpdateState();
    }

    public IReadOnlyList<LoreRow> Rows { get; }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e) {
        UpdateState();
    }

    private void UpdateState() {
        int moving = Rows.Count(static row => row.Kind.Kind != EntityKind.Lore);
        ApplyButton.IsEnabled = moving > 0;
        StateText.Text = moving == 0 ? "Nothing will change." : $"{moving} of {Rows.Count} will be reclassified.";
    }

    private void OnUseSuggestions(object sender, RoutedEventArgs e) {
        foreach (LoreRow row in Rows) {
            row.Kind = EntityKindInfo.Get(ForgeLinks.SuggestKind(row.Entity));
        }
    }

    private void OnKeepAll(object sender, RoutedEventArgs e) {
        foreach (LoreRow row in Rows) {
            row.Kind = EntityKindInfo.Get(EntityKind.Lore);
        }
    }

    private void OnApply(object sender, RoutedEventArgs e) {
        DialogResult = true;
    }
}