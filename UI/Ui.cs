using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Design-system layer shared by every window: theme-aware colors, spacing conventions
    /// and reusable layout pieces (form rows, section headers, cards, dialog footers).
    /// Colors always come from the active theme palette so the UI stays legible in light
    /// and dark mode.
    /// </summary>
    internal static class Ui
    {
        /// <summary>Base spacing unit used by paddings and gaps (8pt grid).</summary>
        public const double Space = 8;

        /// <summary>Width shared by dialog buttons so stacked buttons align.</summary>
        public const double ButtonWidth = 88;

        /// <summary>Muted green that reads on both light and dark backgrounds.</summary>
        public static readonly Color SuccessColor = Color.FromRgb(0x2e, 0x8b, 0x4a);

        /// <summary>Muted amber that reads on both light and dark backgrounds.</summary>
        public static readonly Color WarningColor = Color.FromRgb(0xb0, 0x6c, 0x00);

        /// <summary>Palette of the active theme, with a safe fallback before the app starts.</summary>
        public static Palette Palette
        {
            get
            {
                var palette = Current?.Theme?.Palette;
                if (palette != null)
                    return palette;

                return new Palette(ThemeSeed.DefaultLight, Color.FromRgb(0x30, 0x70, 0xc0));
            }
        }

        /// <summary>
        /// The running application, or null while windows are still being built.
        /// <see cref="Application.Current"/> throws before the application starts, and every
        /// window is constructed before that point.
        /// </summary>
        public static Application Current => Application.IsRunning ? Application.Current : null;

        public static Color TextColor => Palette.WindowText;
        public static Color DimColor => Palette.DisabledText;
        public static Color AccentColor => Palette.Accent;
        public static Color ErrorColor => Palette.Error;

        /// <summary>Secondary explanatory text in the muted theme color.</summary>
        public static TextBlock Hint(string text)
        {
            var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
            block.WithTheme((theme, element) => ((TextBlock)element).Foreground(theme.Palette.DisabledText), true);
            return block;
        }

        public static TextBlock Heading(string text, double size = 16)
        {
            return new TextBlock { Text = text, FontSize = size }.Bold();
        }

        /// <summary>Small muted label placed above a field.</summary>
        public static TextBlock Caption(string text)
        {
            var block = new TextBlock { Text = text };
            block.WithTheme((theme, element) => ((TextBlock)element).Foreground(theme.Palette.DisabledText), true);
            return block;
        }

        /// <summary>Accent-colored clickable text used for secondary actions and URLs.</summary>
        public static Label Link(string text, Action action)
        {
            var link = new Label { Text = text, Cursor = CursorType.Hand, Tag = action };
            link.WithTheme((theme, element) => ((Label)element).Foreground(theme.Palette.Accent), true);
            link.OnMouseUp(_ => action());
            return link;
        }

        /// <summary>Opens a URL with the operating system default handler.</summary>
        public static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception)
            {
                // No default handler registered: nothing useful to show.
            }
        }

        /// <summary>Reveals a file or folder in the system file manager.</summary>
        public static void RevealInFileExplorer(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            string folder = File.Exists(path) ? Path.GetDirectoryName(path) : path;
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return;

            if (OperatingSystem.IsWindows())
            {
                // explorer.exe takes the folder as a quoted argument, paths with spaces included.
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });
                return;
            }

            OpenUrl(folder);
        }

        /// <summary>
        /// Title row for a screen region, with optional trailing controls docked on the right.
        /// </summary>
        public static Element SectionHeader(string title, params UIElement[] trailing)
        {
            var header = new DockPanel().Spacing(Space).Padding(0, 4, 0, 6);
            if (trailing.Length > 0)
                header.Children(new StackPanel().Horizontal().Spacing(6).Children(trailing).DockRight());
            header.Children(new Label().Text(title).SemiBold());
            return header;
        }

        /// <summary>Bordered, lightly filled container used to group related content.</summary>
        public static Border Card(UIElement content, double padding = 12)
        {
            var card = new Border { Child = content, CornerRadius = 6, BorderThickness = 1, Padding = new Thickness(padding) };
            card.WithTheme((theme, element) =>
            {
                var border = (Border)element;
                border.Background = theme.Palette.ContainerBackground;
                border.BorderBrush = theme.Palette.ControlBorder;
            }, true);
            return card;
        }

        /// <summary>Thin horizontal rule that follows the theme border color.</summary>
        public static Element Divider()
        {
            var divider = new Border { Height = 1, NonUniformBorderThickness = new Thickness(0, 1, 0, 0) };
            divider.WithTheme((theme, element) => ((Border)element).BorderBrush = theme.Palette.ControlBorder, true);
            return divider;
        }

        /// <summary>Thin vertical rule that follows the theme border color.</summary>
        public static Element VerticalRule()
        {
            var rule = new Border { Width = 1, NonUniformBorderThickness = new Thickness(0, 0, 1, 0) };
            rule.WithTheme((theme, element) => ((Border)element).BorderBrush = theme.Palette.ControlBorder, true);
            return rule;
        }

        /// <summary>
        /// Centered message shown in an otherwise empty area, explaining the next step.
        /// </summary>
        public static Element EmptyState(string text)
        {
            return new StackPanel()
                .Horizontal()
                .CenterHorizontal()
                .Padding(24)
                .Children(Hint(text).CenterVertical());
        }

        /// <summary>
        /// Standard dialog footer: a divider and right-aligned buttons above the window edge.
        /// </summary>
        public static Element DialogFooter(params UIElement[] buttons)
        {
            // A star grid cell with a right-aligned child: dock panels do not reliably
            // stretch inside a vertical stack, which pushed the buttons past the window edge.
            var buttonRow = new StackPanel();
            buttonRow.HorizontalAlignment = HorizontalAlignment.Right;
            buttonRow.Spacing(Space);
            buttonRow.Horizontal();
            buttonRow.Children(buttons);

            var footer = new Grid();
            footer.Children(buttonRow.GridPosition(0, 0));

            return new StackPanel()
                .Vertical()
                .Children(Divider(), footer.Padding(16, 12, 16, 14));
        }

        /// <summary>Marks a button as the dialog's default (accent) action.</summary>
        public static T Primary<T>(this T button) where T : Control
        {
            button.StyleName = BuiltInStyles.AccentButton;
            return button;
        }

        /// <summary>Standard sized dialog button with an optional icon and a label.</summary>
        public static Button DialogButton(string text, Action onClick, IconTemplate icon = null, double width = ButtonWidth)
        {
            var button = new Button { Content = WithIcon(icon, text), Width = width };
            button.OnClick(onClick);
            return button;
        }

        /// <summary>Horizontal icon + label pair, or the plain label when there is no icon.</summary>
        public static Element WithIcon(IconTemplate icon, string text)
        {
            if (icon == null)
                return new Label().Text(text);

            return new StackPanel()
                .Horizontal()
                .Spacing(6)
                .Children(IconElement(icon), new Label().Text(text));
        }

        /// <summary>Element that renders an <see cref="IconTemplate"/> at a fixed size.</summary>
        public static FrameworkElement IconElement(IconTemplate icon, double size = 16)
        {
            return icon.Build(new IconTemplateSize(size, (int)Math.Round(size)));
        }

        /// <summary>
        /// Two column form (label, control) with optional dim hint lines under a control.
        /// Labels share a minimum width so the controls align vertically.
        /// </summary>
        internal sealed class Form
        {
            private const double LabelWidth = 120;

            private readonly Grid grid = new Grid().Columns("Auto,*").Spacing(10);
            private int rows;

            public Form Add(string label, UIElement control)
            {
                grid.Children(
                    new Label().Text(label).MinWidth(LabelWidth).CenterVertical().GridPosition(rows, 0),
                    control.GridPosition(rows, 1));
                rows++;
                return this;
            }

            public Form AddHint(string text)
            {
                grid.Children(Hint(text).GridPosition(rows, 1));
                rows++;
                return this;
            }

            public Grid Build()
            {
                grid.Rows(string.Join(",", Enumerable.Repeat("Auto", Math.Max(rows, 1))));
                return grid;
            }
        }

        /// <summary>
        /// Wires the conventional dialog keys: Escape closes the window and Enter runs
        /// <paramref name="onAccept"/>. Only use it on dialogs without multi-line editors.
        /// </summary>
        public static void UseDialogKeys(Window window, Action onAccept)
        {
            window.PreviewKeyDown += e =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    window.Close();
                }
                else if (e.Key == Key.Enter && onAccept != null)
                {
                    e.Handled = true;
                    onAccept();
                }
            };
        }

        /// <summary>Runs a handler and reports failures through the standard error dialog.</summary>
        public static void Guard(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Dialogs.ShowError(ex.Message);
            }
        }
    }
}
