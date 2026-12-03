using Daybook.Controls;
using Daybook.Core.Services;
using Daybook.Theme;

namespace Daybook.Views;

internal sealed class NoteSearchView : UserControl
{
    private readonly GlobalNoteSearchService _searchService;
    private readonly Func<string> _getNotesDir;
    private readonly Action<DateOnly, int> _jumpToDateAndLine;

    private readonly EInkInputFrame _searchInput;
    private readonly Label _summaryLabel;
    private readonly FlowLayoutPanel _tagsFlow;
    private readonly ListBox _resultsList;

    private string? _activeTag;
    private List<NoteSearchHit> _hits = new();

    public NoteSearchView(
        GlobalNoteSearchService searchService,
        Func<string> getNotesDir,
        Action<DateOnly, int> jumpToDateAndLine)
    {
        _searchService = searchService;
        _getNotesDir = getNotesDir;
        _jumpToDateAndLine = jumpToDateAndLine;

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Dock = DockStyle.Fill;
        BackColor = EditorialTheme.Paper;
        DoubleBuffered = true;
        Padding = new Padding(16, 12, 16, 12);

        var title = new Label
        {
            Text = "GLOBAL NOTE SEARCH & #TAGS  (CTRL+SHIFT+F)",
            Dock = DockStyle.Top,
            Height = 26,
            Font = EditorialTheme.Serif(10.5f, FontStyle.Bold),
            ForeColor = EditorialTheme.Ink,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var searchBar = new EInkPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(0, 4, 0, 4)
        };

        var clearBtn = new EInkButton("CLEAR")
        {
            Dock = DockStyle.Right,
            Width = 74,
            Height = 28
        };

        _summaryLabel = new Label
        {
            Dock = DockStyle.Right,
            Width = 140,
            Font = EditorialTheme.Mono(8f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(0, 0, 10, 0)
        };

        _searchInput = new EInkInputFrame("Search across all YYYY-MM-DD.md notes (or type #tag)...")
        {
            Dock = DockStyle.Fill,
            Height = 28
        };

        searchBar.Controls.Add(_searchInput);
        searchBar.Controls.Add(_summaryLabel);
        searchBar.Controls.Add(clearBtn);

        _tagsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            AutoScroll = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(0, 4, 0, 4)
        };

        var listFrame = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(1)
        };
        listFrame.Paint += (_, e) =>
        {
            using var pen = new Pen(EditorialTheme.Hairline, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, listFrame.Width - 1, listFrame.Height - 1);
        };

        _resultsList = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 40,
            IntegralHeight = false
        };
        _resultsList.DrawItem += OnDrawHitItem;
        _resultsList.MouseDoubleClick += (_, _) => JumpToSelected();
        _resultsList.MouseClick += (_, e) =>
        {
            int idx = _resultsList.IndexFromPoint(e.Location);
            if (idx >= 0)
            {
                _resultsList.SelectedIndex = idx;
                JumpToSelected();
            }
        };
        listFrame.Controls.Add(_resultsList);

        clearBtn.Click += (_, _) =>
        {
            _activeTag = null;
            _searchInput.Input.Text = string.Empty;
            RefreshTagsAndResults();
        };

        _searchInput.Input.TextChanged += (_, _) => RunSearch();
        _searchInput.Input.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                JumpToSelected();
            }
            else if (e.KeyCode == Keys.Down && _resultsList.Items.Count > 0)
            {
                e.SuppressKeyPress = true;
                _resultsList.SelectedIndex = Math.Min(_resultsList.Items.Count - 1, _resultsList.SelectedIndex + 1);
            }
            else if (e.KeyCode == Keys.Up && _resultsList.Items.Count > 0)
            {
                e.SuppressKeyPress = true;
                _resultsList.SelectedIndex = Math.Max(0, _resultsList.SelectedIndex - 1);
            }
        };

        var hintFooter = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 22,
            Font = EditorialTheme.Mono(7.8f, FontStyle.Regular),
            ForeColor = EditorialTheme.Muted,
            Text = "CLICK ANY MATCH OR PRESS ENTER TO JUMP STRAIGHT TO THAT DATE & LINE",
            TextAlign = ContentAlignment.BottomLeft
        };

        Controls.Add(listFrame);
        Controls.Add(hintFooter);
        Controls.Add(_tagsFlow);
        Controls.Add(searchBar);
        Controls.Add(title);

        RefreshTagsAndResults();
    }

    public void FocusSearch(string? initialTag = null)
    {
        if (!string.IsNullOrWhiteSpace(initialTag))
        {
            _activeTag = initialTag.StartsWith('#') ? initialTag.ToLowerInvariant() : "#" + initialTag.ToLowerInvariant();
        }

        RefreshTagsAndResults();
        _searchInput.Input.Focus();
        _searchInput.Input.SelectAll();
    }

    public void RefreshTagsAndResults()
    {
        BuildTagChips();
        RunSearch();
    }

    private void BuildTagChips()
    {
        _tagsFlow.Controls.Clear();
        IReadOnlyList<TagSummary> tags = _searchService.ListAllTags(_getNotesDir());

        var allBtn = new EInkButton("ALL NOTES")
        {
            Width = 86,
            Height = 24,
            IsActive = _activeTag is null,
            Margin = new Padding(0, 0, 6, 0)
        };
        allBtn.Click += (_, _) =>
        {
            _activeTag = null;
            RefreshTagsAndResults();
        };
        _tagsFlow.Controls.Add(allBtn);

        if (tags.Count == 0)
        {
            _tagsFlow.Controls.Add(new Label
            {
                Text = "Tip: add #tags like #work or #ideas in any note to filter here.",
                Font = EditorialTheme.Mono(8f, FontStyle.Regular),
                ForeColor = EditorialTheme.Muted,
                AutoSize = true,
                Padding = new Padding(6, 5, 0, 0)
            });
            return;
        }

        foreach (TagSummary t in tags.Take(20))
        {
            string label = $"{t.Tag} ({t.Count})";
            Size measured = TextRenderer.MeasureText(label, EditorialTheme.Mono(8.2f, FontStyle.Bold));
            string captured = t.Tag;
            var chip = new EInkButton(label)
            {
                Width = Math.Max(64, measured.Width + 16),
                Height = 24,
                IsActive = string.Equals(_activeTag, captured, StringComparison.OrdinalIgnoreCase),
                Margin = new Padding(0, 0, 6, 0)
            };
            chip.Click += (_, _) =>
            {
                _activeTag = string.Equals(_activeTag, captured, StringComparison.OrdinalIgnoreCase) ? null : captured;
                RefreshTagsAndResults();
            };
            _tagsFlow.Controls.Add(chip);
        }
    }

    private void RunSearch()
    {
        _hits = _searchService.Search(_getNotesDir(), _searchInput.Input.Text, _activeTag, maxHits: 200).ToList();
        _summaryLabel.Text = $"{_hits.Count} MATCH{(_hits.Count == 1 ? "" : "ES")}";

        _resultsList.BeginUpdate();
        _resultsList.Items.Clear();
        foreach (NoteSearchHit hit in _hits)
        {
            _resultsList.Items.Add(hit);
        }

        if (_hits.Count > 0)
        {
            _resultsList.SelectedIndex = 0;
        }
        _resultsList.EndUpdate();
    }

    private void JumpToSelected()
    {
        if (_resultsList.SelectedIndex < 0 || _resultsList.SelectedIndex >= _hits.Count)
        {
            return;
        }

        NoteSearchHit hit = _hits[_resultsList.SelectedIndex];
        _jumpToDateAndLine(hit.Date, hit.LineNumber);
    }

    private void OnDrawHitItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _hits.Count)
        {
            return;
        }

        NoteSearchHit hit = _hits[e.Index];
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        using var bg = new SolidBrush(selected ? EditorialTheme.Surface : EditorialTheme.Paper);
        e.Graphics.FillRectangle(bg, e.Bounds);

        if (selected)
        {
            using var bar = new SolidBrush(EditorialTheme.Accent);
            e.Graphics.FillRectangle(bar, e.Bounds.Left, e.Bounds.Top, 3, e.Bounds.Height);
        }

        string dateStamp = $"[{hit.Date:yyyy-MM-dd} : L{hit.LineNumber}]";
        var stampRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 10, 142, 20);
        var textRect = new Rectangle(e.Bounds.Left + 158, e.Bounds.Top + 10, e.Bounds.Width - 170, 20);

        using var stampFont = EditorialTheme.Mono(8.2f, FontStyle.Bold);
        using var lineFont = EditorialTheme.Mono(8.8f, selected ? FontStyle.Bold : FontStyle.Regular);

        TextRenderer.DrawText(e.Graphics, dateStamp, stampFont, stampRect, EditorialTheme.Accent,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(e.Graphics, hit.LineText.Trim(), lineFont, textRect, EditorialTheme.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        using var rule = new Pen(EditorialTheme.Hairline, 1f);
        e.Graphics.DrawLine(rule, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }
}
