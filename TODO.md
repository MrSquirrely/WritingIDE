# TODO

## Muzzle UI follow-ups

WritingIDE uses the [Muzzle UI](https://github.com/MrSquirrely/MuzzleUI) look (`Muzzle.Theme` 1.2.1): rounded cards, pill tabs, the pastel palettes and accents, and jelly motion. A few things are still done by hand in WritingIDE. Drop each one when Muzzle covers it.

- [ ] **[MuzzleUI#87](https://github.com/MrSquirrely/MuzzleUI/issues/87): compact density for DataGrid, TreeView and tabs.**
  - `MainWindow` sets `mz:MuzzleAssist.Density="Compact"`. Once the DataGrid honours it, replace the row height, row margin and cell template in the `IdeDataGrid` style (`Themes/Theme.xaml`) with Muzzle's compact DataGrid. The code marks them with `TODO(MuzzleUI#87)`.
  - Remove the `Padding` setter on the Solution Explorer `TreeViewItem` style (`Views/MainWindow.xaml`) if compact tree items fit.
- [ ] **[MuzzleUI#88](https://github.com/MrSquirrely/MuzzleUI/issues/88): `Muzzle.TabItem` and `Muzzle.TreeViewItem` do not set `Foreground`.** Windows' own styles for those two set black, so text inside a tab page or a tree row stays black in the dark theme. `Themes/Theme.xaml` sets it in two implicit styles, in `ToolTabItem` and on the Solution Explorer `TreeViewItem` style (`Views/MainWindow.xaml`); remove those setters once Muzzle sets the foreground itself. The code marks them with `TODO(MuzzleUI#88)`.
- [ ] **Document tabs and the dock.** The document well is a `TabControl` with its own pill tab style, because `mz:MuzzleDock` takes `DockTabItem`s declared in XAML and the documents come from `ItemsSource`. Move to `MuzzleDock` if it gains an items source: that would bring drag-to-split and floating tabs.
- [ ] **Icons.** Tool bar, tree and tab icons are Segoe Fluent Icons glyphs. Muzzle's own `mz:MuzzleIcon` set (166 icons) would match the rest of the look, where it has an equivalent.