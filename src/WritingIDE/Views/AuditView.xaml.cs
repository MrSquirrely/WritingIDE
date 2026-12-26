using System.Windows.Controls;
using System.Windows.Input;

using WritingIDE.Core.Model;
using WritingIDE.ViewModels;

namespace WritingIDE.Views;

public partial class AuditView : UserControl {
    public AuditView() {
        InitializeComponent();
    }

    private void OnFindingDoubleClick(object sender, MouseButtonEventArgs e) {
        if (sender is DataGrid { SelectedItem: AuditFinding finding } && DataContext is AuditDocumentViewModel model) {
            model.GoTo(finding);
        }
    }
}