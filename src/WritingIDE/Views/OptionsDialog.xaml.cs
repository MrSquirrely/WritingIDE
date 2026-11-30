using System.Windows;
using System.Windows.Controls;

using Muzzle.Theme.Controls;

using WritingIDE.Core.Model;
using WritingIDE.ViewModels;

namespace WritingIDE.Views;

/// <summary>
/// Project properties, grammar rule configuration and the project dictionary: a navigation pane, and one property
/// grid for each page.
/// </summary>
public partial class OptionsDialog : MuzzleWindow {
    private readonly PropertyGrid[] _pages;

    public OptionsDialog(MainViewModel shell, NovelProject project) {
        InitializeComponent();
        _pages = [ProjectGrid, RulesGrid, DictionaryGrid];
        ProjectGrid.SelectedObject = new ProjectPropertiesPage(project);
        RulesGrid.SelectedObject = new GrammarRulesPage(shell.Grammar.Rules, project);
        DictionaryGrid.SelectedObject = new DictionaryPage(project);
        Navigation.SelectedIndex = 0;
    }

    private void OnPageChanged(object sender, SelectionChangedEventArgs e) {
        if (_pages is null) {
            return;
        }
        for (int index = 0; index < _pages.Length; index++) {
            _pages[index].Visibility = index == Navigation.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}