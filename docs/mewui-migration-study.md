# MewUI Migration Study

This document is the study supporting the migration of SimpleDatabaseReplicator's UI from
Windows Forms to [MewUI](https://github.com/aprillz/MewUI) (`Aprillz.MewUI` NuGet package).

Goal: **disconnect the application from Windows Forms and the Windows-only UI stack** and
gain a cross-platform, code-first, NativeAOT-ready GUI (Windows, Linux/X11, macOS, WASM).

## 1. What MewUI is

- MIT-licensed, code-first (fluent C# markup, no XAML) .NET GUI framework by Aprillz.
- Own windowing/rendering stack — **not** built on WinForms/WPF/Avalonia.
  - Platform hosts: Win32, X11, macOS, Browser(WASM).
  - Render backends: Direct2D (Windows), GDI (Windows), MewVG (NanoVG port: OpenGL/Metal/WebGL2).
- Targets `net8.0` and `net10.0`; consumed here from a `net11.0` project (forward-compatible TFM).
- No reflection-based binding; AOT friendly. Source generators emit the fluent extensions.
- Latest stable at study time: **0.22.1** (NuGet `Aprillz.MewUI` metapackage).
- Requires `.NET` SDK 9+ for the markup generator (we have .NET 11 SDK).
- Rich control set: Button/CheckBox/RadioButton/ToggleSwitch, TextBox/MultiLineTextBox/PasswordBox,
  ComboBox/ListBox/TreeView/**GridView**, TabControl, MenuBar/ToolBar, ContextMenu, SplitPanel,
  Grid/StackPanel/DockPanel, ProgressBar, MessageBox, FileDialog (native + managed fallback),
  DispatcherTimer, clipboard service, tooltips, window `Closing` events, `ShowDialog(Async)`.

## 2. Feasibility verdict

**Feasible.** Every WinForms primitive used by this app has a MewUI counterpart.
The two "hard" cases (per-cell colored DataGridView, checked ListView, PropertyGrid) are
addressed in section 4. No insurmountable blocker was found.

## 3. Current UI inventory (15 windows + 1 UserControl)

| Form | LOC (code) | Main controls |
|---|---|---|
| `Main` | 495 | ToolStrip, checked ListView (jobs), RichTextBox colored log, context menu, timer, SplitContainer |
| `ConnectionsManager` | 105 | ListBox + embedded `ConnectionStringSetup` editor |
| `ConnectionStringSetup` (UserControl) | 347 | saved-conn combo, provider combo, host/port/user/pass/db fields, conn string, Test/Manage |
| `ReplicationTaskEdit` | 453 | TabControl (5 tabs), checked ListView of tables, filter highlight, move up/down, lists, SQL textboxes |
| `ReplicationTableEdit` | 240 | **PropertyGrid** (TableInfo), checked ListView of columns, sync-mode combo |
| `DataPreview` | 340 | DataGridView (dynamic columns, red differing cells), filter fields, apply-to-DB |
| `SchemaCompare` | 209 | 2 combos + options checkboxes + RichTextBox results + Clipboard |
| `DdlExporter` | 171 | combo + checked ListView + RichTextBox results |
| `PgLogicalReplicationManager` | 740 | DataGridView with checkbox/link columns, row coloring, column sorting, context menu |
| `InputBox` | 57 | TextBox + OK/Cancel |
| `AboutBox` | 143 | labels, logo, link |
| `MasterPasswordWindow` | 96 | password box, remember checkbox, error label |
| `SettingsForm` | 69 | language combo (en/pt) |
| `SettingsExportImportDialog` | 115 | file path, include-secrets checkbox, file password, Save/Open dialogs |

## 4. Key challenges and chosen solutions

| Challenge | WinForms | MewUI solution |
|---|---|---|
| Colored append-only log (`RichTextBox`) | `SelectionColor` + `AppendText` | Custom `LogView` (virtualized `ItemsControl` of colored `TextBlock`s, capped lines, auto-scroll via `ScrollIntoView`) |
| Checked ListView (jobs, tables, columns, objects) | `ListView.CheckBoxes` | `GridView` + first column whose cell template is a bound `CheckBox` (mutates the row item) |
| Cell formatting (red differing cells) | `CellFormatting` | Per-cell `Label` template with `Bind` callback choosing `Foreground` |
| Row coloring (pglogical) | `DefaultCellStyle.BackColor` | Cell `Label.Background` set in bind callback per row item |
| Editable checkbox column + link column (pglogical) | `DataGridViewCheckBoxColumn`, link column | `CheckBox` template bound to row item; "Open..." template `Label` with click handler + `ContextMenu` |
| Column sorting | `ColumnHeaderMouseClick` | `GridViewColumn.SortBy(keySelector)` built-in |
| PropertyGrid (`ReplicationTableEdit`) | `PropertyGrid.SelectedObject` | Dropped; the form already exposes explicit editors for every `TableInfo` property it actually edits (TableName, SyncMode, BatchSize, Key, OrderBy, column checkboxes) |
| `MessageBox.Show` (static sync) | `System.Windows.Forms.MessageBox` | `MewUI.MessageBox.Notify/Confirm/AskYesNo*` (sync overloads block in a nested event loop); wrapped in `UI/Dialogs.cs` helpers |
| `OpenFileDialog/SaveFileDialog/FolderBrowser` | WinForms dialogs | `FileDialog.OpenFile/SaveFile/SelectFolder(Async)` with `FileDialogFilters` |
| `Form.ShowDialog(owner)` | `ShowDialog()` | `window.ShowDialog(owner)` (sync, nested loop) or `ShowDialogAsync(owner)` in async handlers |
| WinForms `Timer` | `Forms.Timer` | `DispatcherTimer` |
| `SynchronizationContext.Post` (MessageHandler) | WinForms context | MewUI `IDispatcher` (`Application.Current.Dispatcher.Invoke/BeginInvoke`); MessageHandler keeps a plain callback contract |
| `Clipboard.SetText` | `Forms.Clipboard` | `Application.Current.PlatformServices.Clipboard?.TrySetText(text)` |
| ToolTips | `ToolTip` component | `.ToolTip("...")` fluent extension |
| SplitContainer + persisted distance | `SplitContainer` | `SplitPanel`; persist `FirstLength` on close |
| Persisted ListView column widths | `ColumnWidthChanged` | persist on window close by reading `GridViewColumn.Width` (removes event dependency) |
| ComboBox DataSource/DisplayMember | `DataSource` + `ValueMember` | `.Items(list, item => item.Name)` + `SelectedItem`/`SelectedIndex` |
| LinkLabel | `LinkLabel` | `Label` with accent `Foreground` + `OnClick` → `Process.Start(ProcessStartInfo)` with `UseShellExecute = true` (cross-platform URL open) |
| Toolbar images (`Properties.Resources.*.png`) | WinForms resx | Text buttons with tooltips (no image assets in the current Resources.Designer for toolstrips beyond icons) |
| WinForms `.Designer.cs` + per-form `.resx` layout | designer-generated | Fluent markup in a single `.cs` per window (no designer files) |
| Localization runtime switching (`ComponentResourceManager.ApplyResources`) | per-form resx | English strings in code; `SettingsForm` keeps the culture selection (affects culture-dependent behavior); per-form resx removed. `Languages.resx` and `Properties/Resources.resx` remain untouched. |
| `System.Drawing.Color`/`System.Drawing.Point` in UI code | `System.Drawing` | `Aprillz.MewUI` `Color`/`Point` |
| Dead `using System.Windows.Forms` in `DbConnectionInfo.cs`, `TableRowComparator.cs` | — | Remove usings (no functional usage found) |

## 5. Migration milestones (this branch)

1. **M1 — Study & branch** (this document).
2. **M2 — Project retarget**: `net11.0-windows` → `net11.0`, drop `UseWindowsForms`/desktop targets,
   add `Aprillz.MewUI` package, new `Program.cs` on MewUI (`Application.Run`), strip manifest junk.
3. **M3 — Infrastructure**: `UI/Dialogs.cs` helpers, `UI/LogView.cs`, shared `Field`/layout helpers.
4. **M4 — `Main`** window (toolbar, jobs GridView with checkboxes, LogView, context menu, timer).
5. **M5 — Connections**: `ConnectionStringSetup` (as a MewUI control), `ConnectionsManager`.
6. **M6 — Task editing**: `ReplicationTaskEdit`, `ReplicationTableEdit`.
7. **M7 — Data tools**: `DataPreview`, `SchemaCompare`, `DdlExporter`.
8. **M8 — pglogical manager** (largest; grid with editable checkboxes, sorting, coloring).
9. **M9 — Small dialogs**: `InputBox`, `AboutBox`, `MasterPasswordWindow`, `SettingsForm`,
   `SettingsExportImportDialog`; delete `BaseForm`.
10. **M10 — Cleanup**: remove all `.Designer.cs`, per-form `.resx`, `UseWindowsForms` remnants;
    final build.

## 6. Known trade-offs

- The WinForms visual designer files are not ported; UI is defined in fluent C# code (project policy).
- Per-form `.resx` strings/layout are dropped; English text is in code. `Languages.resx` remains
  untouched (per repository policy). `Properties/Resources.*` (unused, WinForms-typed entries) were
  removed because they cannot compile without the Windows Desktop SDK.
- `ReplicationTableEdit` no longer shows a generic PropertyGrid; all edited properties have
  dedicated editors (same fields the form already had).
- Column-width persistence now happens at window close instead of on every width change.
- The jobs-list right-click menu is command-based (`CommandScope`); `Duplicate`/`Delete` operate on
  the row the menu opened over.
- MewUI 0.22.1 (shipped NuGet) has no delegate-based `ItemTemplate` for plain `ItemsControl`;
  the colored log view uses `ListBox` instead (an `ItemsControl` overload exists on the repo's
  main branch and can be adopted when a newer package is pinned).
- Windows-only **engine-layer** dependencies remain and now surface as CA1416 warnings on the
  cross-platform target: `System.Data.OleDb` (Access support) and DPAPI `ProtectedData`
  (master-password auto-unlock key storage). These are pre-existing engine behaviors, not UI
  concerns; replacing them (e.g. SQLite-backed key storage or OS keyrings) is future work.
- MewUI is pre-1.0; the exact package version is pinned in the `.csproj`.
