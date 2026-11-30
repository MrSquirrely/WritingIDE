# TODO

## Finish the Muzzle UI migration

WritingIDE moved from HandyControls to [Muzzle UI](https://github.com/MrSquirrely/MuzzleUI) (`Muzzle.Theme` 1.2.1). Two features it still lacks keep the Visual Studio look from being complete. When each lands in a Muzzle release, update the package and fix everything it covers. The code marks each workaround with `TODO(MuzzleUI#86)` or `TODO(MuzzleUI#87)`.

- [ ] **[MuzzleUI#86](https://github.com/MrSquirrely/MuzzleUI/issues/86): app-wide corner radius and elevation.**
  - Apply the square or subtle shape and flat elevation once in `AppTheme.ApplyMuzzle` (`src/WritingIDE/Infrastructure/AppTheme.cs`), next to the custom palette, and in `Themes/Theme.xaml`.
  - Drop the per-control radius overrides that this makes redundant, starting with `mz:MuzzleAssist.CornerRadius="0"` on the `IdeDataGrid` row style.
  - Check the dialogs, menus, popups, toasts, the About dialog, text boxes, buttons, combo boxes, the Solution Explorer search bar, tree selection and the toggle switches in the Plugins dialog. Each should be square or nearly square and flat.
- [ ] **[MuzzleUI#87](https://github.com/MrSquirrely/MuzzleUI/issues/87): compact density for DataGrid, TreeView, tabs, menus and toggles.**
  - `MainWindow` already sets `mz:MuzzleAssist.Density="Compact"`. Once the DataGrid honours it, replace the hand-made row, cell and height setters in the `IdeDataGrid` style (`Themes/Theme.xaml`) with Muzzle's compact DataGrid. Keep only what the Error List needs beyond that.
  - Remove the `MinHeight` setter on the Solution Explorer `TreeViewItem` style (`Views/MainWindow.xaml`) if compact tree items fit.
  - Check the Error List, Find Results, Git changes, Solution Explorer, context menus, the main menu and the option dialogs' check boxes and toggles at compact density.
