using System.Media;
using Daybook.Controls;
using Daybook.Theme;

namespace Daybook.Forms;

internal sealed class TimerAlertForm : Form
{
    public event Action<TimeSpan>? SnoozeRequested;

    public TimerAlertForm(string label)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Size = new Size(360, 168);
        BackColor = EditorialTheme.Paper;

        var header = new EInkPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            BackColor = EditorialTheme.Surface,
            Padding = new Padding(14, 0, 14, 0)
        };

        var titleLbl = new Label
        {
            Text = "DESK TIMER COMPLETE",
            Font = EditorialTheme.Serif(10.5f, FontStyle.Bold),
            ForeColor = EditorialTheme.Accent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        header.Controls.Add(titleLbl);

        var body = new Label
        {
            Text = string.IsNullOrWhiteSpace(label)
                ? "Your focus countdown has finished."
                : $"Finished: {label}",
            Font = EditorialTheme.Mono(9.5f, FontStyle.Regular),
            ForeColor = EditorialTheme.Ink,
            Location = new Point(16, 56),
            Size = new Size(328, 48),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var snoozeBtn = new EInkButton("+5 MIN")
        {
            Location = new Point(16, 120),
            Size = new Size(100, 30)
        };
        snoozeBtn.Click += (_, _) =>
        {
            SnoozeRequested?.Invoke(TimeSpan.FromMinutes(5));
            Close();
        };

        var dismissBtn = new EInkButton("DISMISS")
        {
            IsPrimary = true,
            Location = new Point(224, 120),
            Size = new Size(120, 30)
        };
        dismissBtn.Click += (_, _) => Close();

        Controls.Add(dismissBtn);
        Controls.Add(snoozeBtn);
        Controls.Add(body);
        Controls.Add(new EInkRule(color: EditorialTheme.Ink) { Dock = DockStyle.Top });
        Controls.Add(header);

        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Escape or Keys.Enter)
            {
                Close();
            }
        };
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            SystemSounds.Asterisk.Play();
        }
        catch
        {
            // Ignore audio device absence.
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(EditorialTheme.Ink, 1f);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}
