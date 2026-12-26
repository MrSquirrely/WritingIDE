using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

using WritingIDE.Core.Model;

namespace WritingIDE.Views;

/// <summary>
/// A list of labelled fields (<c>Role: Harbour master</c>) edited as a two-column grid, with a link to add a field and
/// one to remove the selected field. Used wherever a Novel Forge section is a list of fields.
/// </summary>
public sealed class FieldListEditor : UserControl {
    public static readonly DependencyProperty FieldsProperty = DependencyProperty.Register(
        nameof(Fields), typeof(IList), typeof(FieldListEditor), new PropertyMetadata(null, static (sender, e) => ((FieldListEditor)sender)._grid.ItemsSource = e.NewValue as IList));

    public static readonly DependencyProperty SuggestedProperty = DependencyProperty.Register(
        nameof(Suggested), typeof(IEnumerable<string>), typeof(FieldListEditor), new PropertyMetadata(null, static (sender, _) => ((FieldListEditor)sender).UpdateSuggest()));

    private readonly DataGrid _grid = new() { IsReadOnly = false, CanUserAddRows = false, CanUserDeleteRows = true, MinHeight = 34, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal };
    private readonly Button _suggest = new() { Content = "+ Add the standard fields", Margin = new Thickness(0, 0, 14, 0), Visibility = Visibility.Collapsed };

    public FieldListEditor() {
        _grid.SetResourceReference(StyleProperty, "IdeDataGrid");
        _grid.IsReadOnly = false;
        _grid.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty, "DividerBrush");
        Style wrap = new(typeof(TextBlock));
        wrap.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
        wrap.Setters.Add(new Setter(MarginProperty, new Thickness(4, 3, 4, 3)));
        Style edit = new(typeof(TextBox));
        edit.Setters.Add(new Setter(TextBox.TextWrappingProperty, TextWrapping.Wrap));
        edit.Setters.Add(new Setter(TextBox.AcceptsReturnProperty, true));
        _grid.Columns.Add(new DataGridTextColumn { Header = "Field", Width = new DataGridLength(170), ElementStyle = wrap, Binding = new Binding(nameof(EntityAttribute.Key)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged } });
        _grid.Columns.Add(new DataGridTextColumn {
            Header = "Value", Width = new DataGridLength(1, DataGridLengthUnitType.Star), ElementStyle = wrap, EditingElementStyle = edit,
            Binding = new Binding(nameof(EntityAttribute.Value)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }
        });

        Button add = new() { Content = "+ Add field", Margin = new Thickness(0, 0, 14, 0) };
        Button remove = new() { Content = "Remove selected" };
        foreach (Button button in new[] { _suggest, add, remove }) {
            button.SetResourceReference(StyleProperty, "LinkButton");
        }
        add.Click += (_, _) => {
            if (Fields is IList fields) {
                EntityAttribute field = new("New field", "");
                fields.Add(field);
                _grid.SelectedItem = field;
                _grid.ScrollIntoView(field);
            }
        };
        remove.Click += (_, _) => {
            if (_grid.SelectedItem is EntityAttribute field) {
                _grid.CommitEdit(DataGridEditingUnit.Row, exitEditingMode: true);
                Fields?.Remove(field);
            }
        };
        _suggest.Click += (_, _) => {
            if (Fields is IList fields && Suggested is IEnumerable<string> suggested) {
                foreach (string label in suggested.Where(label => !fields.OfType<EntityAttribute>().Any(field => ForgeFields.Matches(field.Key, label))).ToList()) {
                    fields.Add(new EntityAttribute(label, ""));
                }
            }
        };
        StackPanel links = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 3, 0, 0) };
        links.Children.Add(_suggest);
        links.Children.Add(add);
        links.Children.Add(remove);
        DockPanel panel = new();
        DockPanel.SetDock(links, Dock.Bottom);
        panel.Children.Add(links);
        panel.Children.Add(_grid);
        Content = panel;
    }

    /// <summary>The fields to edit: a list of <see cref="EntityAttribute"/>.</summary>
    public IList? Fields {
        get => (IList?)GetValue(FieldsProperty);
        set => SetValue(FieldsProperty, value);
    }

    /// <summary>The labels Novel Forge expects here. When set, a link adds the ones that are missing.</summary>
    public IEnumerable<string>? Suggested {
        get => (IEnumerable<string>?)GetValue(SuggestedProperty);
        set => SetValue(SuggestedProperty, value);
    }

    private void UpdateSuggest() {
        _suggest.Visibility = Suggested is null ? Visibility.Collapsed : Visibility.Visible;
    }
}