using System;
using System.Collections.Generic;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Append-only colored log control, the MewUI replacement for the legacy RichTextBox log.
    /// Lines are virtualized as colored TextBlocks inside a scrolling host and the view follows
    /// the tail as lines arrive.
    /// </summary>
    public class LogView : UserControl
    {
        private const int MaxLines = 4000;

        private sealed class LogLine
        {
            public string Text;
            public Color Color;

            public LogLine(string text, Color color)
            {
                Text = text;
                Color = color;
            }
        }

        private readonly List<LogLine> lines = new();
        private readonly ListBox list;

        public LogView()
        {
            Build();

            list = new ListBox()
                .VariableHeightPresenter()
                .ItemTemplate<LogLine>(
                    (ctx) => new TextBlock().TextWrapping(TextWrapping.Wrap),
                    (FrameworkElement element, LogLine line, int index, TemplateContext tctx) =>
                    {
                        var block = (TextBlock)element;
                        block.Text(line.Text);
                        block.Foreground(line.Color);
                    });
        }

        protected override Element OnBuild()
        {
            return new ScrollViewer()
                .VerticalScroll(ScrollMode.Auto)
                .Content(list);
        }

        public Color StatusColor { get; set; } = Color.FromRgb(0x20, 0x60, 0xc0);

        public Color ErrorColor { get; set; } = Color.FromRgb(0xc0, 0x30, 0x30);

        public void Append(string text, Color color)
        {
            lines.Add(new LogLine(text, color));

            int maxLines = Settings.Default.LogMaxLines > 0 ? Settings.Default.LogMaxLines : MaxLines;
            if (lines.Count > maxLines)
            {
                // Drop half at a time so trimming does not run on every appended line.
                lines.RemoveRange(0, lines.Count - maxLines / 2);
            }

            Rebind();
            if (lines.Count > 0)
            {
                list.ScrollIntoView(lines.Count - 1);
            }
        }

        public void AppendStatus(string text)
        {
            Append(text, StatusColor);
        }

        public void AppendError(string text)
        {
            Append(text, ErrorColor);
        }

        public void Clear()
        {
            lines.Clear();
            Rebind();
        }

        private void Rebind()
        {
            list.ItemsSource = ItemsView.Create(lines.AsReadOnly(), l => l.Text);
        }
    }
}
