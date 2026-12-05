using System;
using System.Collections.Generic;
using System.Linq;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Combo box with a search box: the list shows every item when opened, and typing in the
    /// box filters it as you type. MewUI has no editable or filterable combo box, so this is
    /// a text box plus a popup list that mimics the ComboBox members the screens use.
    /// </summary>
    public class SearchableComboBox : UserControl
    {
        private const double MaxListHeight = 320;

        private readonly TextBox search = new();
        private readonly Button toggle = new();
        private readonly ListBox list = new();
        private readonly Popup popup = new Popup();
        private readonly Border popupHost;
        private readonly TextBlock noMatches = Ui.Hint("No matches");
        private readonly Border noMatchesHost = new();

        /// <summary>Full item list and its display texts; <see cref="visible"/> indexes into them.</summary>
        private readonly List<object> items = new();
        private readonly List<string> texts = new();
        private readonly List<int> visible = new();

        private Action<object> selectionChanged;
        private int selectedIndex = -1;
        private bool isSyncing;
        private bool isOpen;

        /// <summary>Highlighted index last set by the control itself; its change event is not a pick.</summary>
        private int highlight = -2;

        /// <summary>Counts popup openings, so a deferred close never closes a popup reopened since.</summary>
        private long openGeneration;
        private Rect anchor;
        private Window window;


        public SearchableComboBox()
        {
            search.StretchHorizontal();
            toggle.Content(Ui.IconElement(Icons.ArrowDown, 14));
            toggle.Width(28);
            toggle.ToolTip("Show all items");

            list.VariableHeightPresenter();
            list.HorizontalScroll = ScrollMode.Disabled;
            noMatchesHost.Child = noMatches;
            noMatchesHost.Padding = new Thickness(6, 4);
            var popupContent = new Grid();
            popupContent.Children(list, noMatchesHost);
            popupHost = new Border
            {
                Child = popupContent,
                MaxHeight = MaxListHeight,
                CornerRadius = 4,
                BorderThickness = 1,
                Padding = new Thickness(4)
            };
            popupHost.WithTheme((theme, element) =>
            {
                var border = (Border)element;
                border.Background = theme.Palette.WindowBackground;
                border.BorderBrush = theme.Palette.ControlBorder;
            }, true);
            popup.Content = popupHost;
            popup.StaysOpen();

            var layout = new Grid();
            layout.Columns("*,Auto");
            layout.Children(search.GridPosition(0, 0), toggle.GridPosition(0, 1));
            Content = layout;

            search.OnTextChanged(_ => OnSearchChanged());
            search.OnGotFocus(() =>
            {
                search.SelectAll();
            });
            // A click in the box starts picking: the box goes blank and the list shows everything.
            search.OnMouseDown(_ => Open());
            // Deferred, so a click on a list item is handled before the popup goes away.
            search.OnLostFocus(() =>
            {
                long generation = openGeneration;
                DispatcherBeginInvoke(() =>
                {
                    if (generation == openGeneration)
                        Close();
                });
            });
            search.OnKeyDown(OnSearchKeyDown);
            toggle.OnClick(() =>
            {
                if (isOpen) Close(); else Open();
                search.Focus();
            });
            list.OnSelectionChanged(_ =>
            {
                CommitListSelection();
            });
            list.OnMouseDown(e =>
            {
                // Clicking the already highlighted item raises no selection change.
                if (list.TryGetItemIndexAt(e, out int index))
                {
                    DispatcherBeginInvoke(() => Commit(index));
                }
            });
            popup.OnClosed((_, _) =>
            {
                isOpen = false;
                openGeneration++;
                ShowSelectedText();
            });
        }

        /// <summary>Selection index in the full item list, or -1 when nothing is selected.</summary>
        public int SelectedIndex
        {
            get => selectedIndex;
            set => Select(value);
        }

        public object SelectedItem =>
            selectedIndex >= 0 && selectedIndex < items.Count ? items[selectedIndex] : null;

        public string SelectedText =>
            selectedIndex >= 0 && selectedIndex < texts.Count ? texts[selectedIndex] : null;

        /// <summary>Handler invoked with the selected item whenever the selection changes.</summary>
        public SearchableComboBox OnSelectionChanged(Action<object> handler)
        {
            selectionChanged = handler;
            return this;
        }

        public SearchableComboBox Placeholder(string text)
        {
            search.Placeholder(text);
            return this;
        }

        /// <summary>Replaces the items, keeping the selection when it still exists.</summary>
        public SearchableComboBox Items(ISelectableItemsView source)
        {
            var keep = SelectedItem;
            isSyncing = true;
            try
            {
                items.Clear();
                texts.Clear();
                if (source != null)
                {
                    for (int i = 0; i < source.Count; i++)
                    {
                        items.Add(source.GetItem(i));
                        texts.Add(source.GetText(i) ?? "");
                    }
                }
                selectedIndex = keep != null ? items.IndexOf(keep) : -1;
                ShowSelectedText();
                if (isOpen)
                    ApplyFilter(CurrentFilter());
            }
            finally
            {
                isSyncing = false;
            }
            return this;
        }

        public SearchableComboBox Items(IReadOnlyList<string> source) => Items(ItemsView.Create(source));

        /// <summary>Makes <paramref name="index"/> the selection (-1 clears it) and notifies the handler.</summary>
        public SearchableComboBox Select(int index)
        {
            index = index >= 0 && index < items.Count ? index : -1;
            if (index == selectedIndex)
                return this;

            selectedIndex = index;
            isSyncing = true;
            try
            {
                ShowSelectedText();
                if (isOpen)
                    ApplyFilter(CurrentFilter());
            }
            finally
            {
                isSyncing = false;
            }
            selectionChanged?.Invoke(SelectedItem);
            return this;
        }

        /// <summary>Shows the selection's text; never treated as typing, so it never filters the list.</summary>
        private void ShowSelectedText()
        {
            isSyncing = true;
            try
            {
                search.Text(SelectedText ?? "");
            }
            finally
            {
                isSyncing = false;
            }
        }

        private Window FindWindow()
        {
            for (Element element = this; element != null; element = element.Parent)
            {
                if (element is Window owner)
                    return owner;
            }
            return null;
        }

        /// <summary>
        /// Opens the list for picking: the box is blanked so typing filters from scratch, and the
        /// whole list is shown with the current selection highlighted.
        /// </summary>
        private void Open()
        {
            window ??= FindWindow();
            if (window == null)
                return;

            if (items.Count == 0)
                return;

            // Blank only when picking starts; a click in the box while typing keeps the filter.
            if (!isOpen)
                SetSearchText("");

            ApplyFilter("");
            if (!isOpen)
                ShowPopup();
        }

        private void ShowPopup()
        {
            // The window's popup manager hosts the popup. Never add it to the overlay layer
            // as well: rooting it twice hangs the UI thread.
            var origin = TranslatePoint(new Point(0, 0), window);
            popupHost.Width = Math.Max(ActualWidth, 160);
            isOpen = true;
            popup.ShowAt(this, anchor = new Rect(origin.X, origin.Y, ActualWidth, ActualHeight));
        }

        private void Close()
        {
            if (isOpen)
                popup.Close();
        }

        private void OnSearchChanged()
        {
            if (isSyncing)
                return;

            window ??= FindWindow();
            ApplyFilter(search.Text ?? "");
            // The first typed character opens the list with the filter already applied.
            if (!isOpen && window != null && items.Count > 0)
                ShowPopup();
        }

        private void SetSearchText(string text)
        {
            isSyncing = true;
            try
            {
                search.Text(text);
            }
            finally
            {
                isSyncing = false;
            }
        }

        /// <summary>The search text; empty while it is the selected item's own text.</summary>
        private string CurrentFilter() => search.Text == SelectedText ? "" : search.Text;

        private void ApplyFilter(string filter)
        {
            filter = (filter ?? "").Trim();
            visible.Clear();
            for (int i = 0; i < texts.Count; i++)
            {
                if (filter.Length == 0 || texts[i].IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                    visible.Add(i);
            }

            isSyncing = true;
            try
            {
                list.ItemsSource = ItemsView.Create(visible.Select(i => texts[i]).ToList());
                // The selection is only highlighted; Enter or a click picks an item.
                list.SelectedIndex = highlight = visible.IndexOf(selectedIndex);
                list.ScrollIntoView(Math.Max(0, list.SelectedIndex));
            }
            finally
            {
                isSyncing = false;
            }

            // The list asks for all the height it is given, so size the popup to its rows.
            noMatchesHost.IsVisible = visible.Count == 0;
            list.IsVisible = visible.Count > 0;
            double rowHeight = list.ItemHeight > 0 ? list.ItemHeight : 20;
            popupHost.Height = visible.Count == 0
                ? 30
                : Math.Min(MaxListHeight, visible.Count * (rowHeight + 1) + 14);
            if (isOpen)
                popup.MoveTo(anchor);
        }

        private void OnSearchKeyDown(KeyEventArgs e)
        {
            if (HandleKey(e.Key))
                e.Handled = true;
        }

        /// <summary>Handles a key pressed in the search box; true when the key was used.</summary>
        private bool HandleKey(Key key)
        {
            if (key == Key.Down || key == Key.Up)
            {
                if (!isOpen)
                {
                    Open();
                    return true;
                }
                if (visible.Count > 0)
                    MoveHighlight(key == Key.Down ? 1 : -1);
            }
            else if (key == Key.Enter)
            {
                if (!isOpen)
                    return false;
                if (list.SelectedIndex >= 0)
                    Commit(list.SelectedIndex);
                else if (visible.Count > 0)
                    Commit(0);
            }
            else if (key == Key.Escape)
            {
                Close();
                // Closing the popup drops the focus, and the user is still on the box.
                DispatcherBeginInvoke(() => search.Focus());
            }
            else
            {
                return false;
            }

            return true;
        }

        private void MoveHighlight(int step)
        {
            isSyncing = true;
            try
            {
                int current = list.SelectedIndex;
                list.SelectedIndex = highlight = Math.Max(0, Math.Min(visible.Count - 1, current + step));
                list.ScrollIntoView(list.SelectedIndex);
            }
            finally
            {
                isSyncing = false;
            }
        }

        /// <summary>Queues <paramref name="action"/> on the UI thread, after the current input event.</summary>
        private static void DispatcherBeginInvoke(Action action) =>
            Application.Current?.Dispatcher?.BeginInvoke(action);

        private void CommitListSelection()
        {
            // The list raises SelectionChanged a moment later, also for indexes set here.
            if (!isSyncing && isOpen && list.SelectedIndex >= 0 && list.SelectedIndex != highlight)
                Commit(list.SelectedIndex);
        }

        /// <summary>Makes the visible list item at <paramref name="visibleIndex"/> the selection.</summary>
        private void Commit(int visibleIndex)
        {
            if (visibleIndex < 0 || visibleIndex >= visible.Count)
                return;

            bool changed = selectedIndex != visible[visibleIndex];
            selectedIndex = visible[visibleIndex];
            // Closing inside the ListBox's own mouse handling disconnects it and its next
            // call throws, so the popup is closed and focus restored on the next pass.
            DispatcherBeginInvoke(() =>
            {
                Close();
                search.Focus();
            });
            if (changed)
                selectionChanged?.Invoke(SelectedItem);
        }
    }
}
