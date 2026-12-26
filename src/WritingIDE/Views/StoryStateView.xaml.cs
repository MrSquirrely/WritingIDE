using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using WritingIDE.ViewModels;

namespace WritingIDE.Views;

public partial class StoryStateView : UserControl {
    public StoryStateView() {
        InitializeComponent();
        DataContextChanged += (_, _) => TrendColumn.ItemsSource = (DataContext as StoryStateDocumentViewModel)?.Trends;
    }

    private void OnEntryDoubleClick(object sender, MouseButtonEventArgs e) {
        if ((((DataGrid)sender).SelectedItem is EntryStateRow row) && (DataContext is StoryStateDocumentViewModel model)) {
            model.OpenEntryCommand.Execute(row);
        }
    }
}