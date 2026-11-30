# TODO

## Muzzle UI follow-ups

WritingIDE uses the [Muzzle UI](https://github.com/MrSquirrely/MuzzleUI) look (`Muzzle.Theme` 1.2.1): rounded cards, pill tabs, the pastel palettes and accents, and jelly motion. A few things are still done by hand in WritingIDE. Drop each one when Muzzle covers it.

- [ ] **[MuzzleUI#87](https://github.com/MrSquirrely/MuzzleUI/issues/87): compact density for DataGrid, TreeView and tabs.**
  - `MainWindow` sets `mz:MuzzleAssist.Density="Compact"`. Once the DataGrid honours it, replace the row height, row margin and cell template in the `IdeDataGrid` style (`Themes/Theme.xaml`) with Muzzle's compact DataGrid. The code marks them with `TODO(MuzzleUI#87)`.
  - Remove the `Padding` setter on the Solution Explorer `TreeViewItem` style (`Views/MainWindow.xaml`) if compact tree items fit.
- [ ] **[MuzzleUI#88](https://github.com/MrSquirrely/MuzzleUI/issues/88): `Muzzle.TabItem` and `Muzzle.TreeViewItem` do not set `Foreground`.** Windows' own styles for those two set black, so text inside a tab page or a tree row stays black in the dark theme. `Themes/Theme.xaml` sets it in two implicit styles, in `ToolTabItem` and on the Solution Explorer `TreeViewItem` style (`Views/MainWindow.xaml`); remove those setters once Muzzle sets the foreground itself. The code marks them with `TODO(MuzzleUI#88)`.
- [ ] **[MuzzleUI#97](https://github.com/MrSquirrely/MuzzleUI/issues/97): a movable, custom layout on `MuzzleDock`.** The shell is a fixed grid, and the document well is a `TabControl` with its own pill tab style, because `mz:MuzzleDock` takes `DockTabItem`s declared in XAML and the documents come from `ItemsSource`. The tracking issue lists what the dock needs first:
  - Before the shell can move to the dock: tabs from `ItemsSource` ([#90](https://github.com/MrSquirrely/MuzzleUI/issues/90)), save and restore the layout ([#91](https://github.com/MrSquirrely/MuzzleUI/issues/91)), hide and show tool tabs for the View menu ([#92](https://github.com/MrSquirrely/MuzzleUI/issues/92)), and active document tracking with a document host pane ([#94](https://github.com/MrSquirrely/MuzzleUI/issues/94)).
  - For arranging it comfortably: drag tabs to reorder ([#89](https://github.com/MrSquirrely/MuzzleUI/issues/89)), move whole panes and dock to the outer edges ([#93](https://github.com/MrSquirrely/MuzzleUI/issues/93)), and tab overflow, size limits and a locked layout ([#95](https://github.com/MrSquirrely/MuzzleUI/issues/95)).
  - Later: auto-hide panes ([#96](https://github.com/MrSquirrely/MuzzleUI/issues/96)).
  - Then: replace `MainGrid` and the three tab controls in `Views/MainWindow.xaml` with one `MuzzleDock`, and drop the split-pane code and the fixed sizes that distraction-free mode saves and restores.
- [ ] **Icons.** Tool bar, tree and tab icons are Segoe Fluent Icons glyphs. Muzzle's own `mz:MuzzleIcon` set (166 icons) would match the rest of the look, where it has an equivalent.