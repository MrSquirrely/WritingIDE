# TODO

## Muzzle UI follow-ups

WritingIDE uses the [Muzzle UI](https://github.com/MrSquirrely/MuzzleUI) look (`Muzzle.Theme` 1.3.0): rounded cards, pill tabs, the pastel palettes and accents, and jelly motion. The shell is one `mz:MuzzleDock`, the tool bar and status bar are Muzzle's `ToolBar` and `StatusBar`, and the file and folder pickers are Muzzle's dialogs. A few things are still done by hand in WritingIDE.

- [ ] **Icons.** Tool bar, tree and tab icons are Segoe Fluent Icons glyphs. Muzzle's own `mz:MuzzleIcon` set would match the rest of the look, where it has an equivalent.
- [ ] **Path boxes.** The location box in `NewProjectDialog` and the path box in `PluginsDialog` are a `TextBox` with a browse button. `mz:PathPicker` with `UseMuzzleDialog="True"` could replace each pair.
- [ ] **`InputDialog`.** Only the rename prompt with the "also rename in the manuscript" check box still uses it; every other text prompt is `MessageBox.Prompt`. Drop the dialog if Muzzle's prompt gains an option box.
- [ ] **Tool strips inside views.** `ToolStrip`, `ToolButton` and `ToolToggleButton` (`Themes/Theme.xaml`) still style the small button rows inside the document views. Muzzle's `ToolBar` could replace them.
