using System.Windows;
using System.Windows.Controls;

namespace UpdateExpress.Services;

/// <summary>
/// Equal-width hour + quarter-hour minute dropdowns for TT:MM entry.
/// Minutes are always 00 / 15 / 30 / 45.
/// </summary>
internal sealed class TimeClockCombos
{
    internal const double ComboWidth = 52;
    internal const double ComboHeight = 28;

    internal static readonly int[] QuarterMinutes = [0, 15, 30, 45];

    private bool _suppress;

    internal System.Windows.Controls.ComboBox Hour { get; }
    internal System.Windows.Controls.ComboBox Minute { get; }
    internal StackPanel Panel { get; }

    internal event Action? Changed;

    private TimeClockCombos(System.Windows.Controls.ComboBox hour, System.Windows.Controls.ComboBox minute, StackPanel panel)
    {
        Hour = hour;
        Minute = minute;
        Panel = panel;
        Hour.SelectionChanged += OnSelectionChanged;
        Minute.SelectionChanged += OnSelectionChanged;
    }

    /// <summary>Builds a short hour + minute pair matching maintenance ComboBox chrome.</summary>
    internal static TimeClockCombos Create(string? initialClock = null, Thickness? margin = null)
    {
        var hour = NewCombo();
        for (int h = 0; h < 24; h++)
            hour.Items.Add(new ComboBoxItem { Content = h.ToString("00"), Tag = h });

        var minute = NewCombo();
        foreach (int quarter in QuarterMinutes)
            minute.Items.Add(new ComboBoxItem { Content = quarter.ToString("00"), Tag = quarter });

        var panel = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (margin is Thickness outerMargin)
            panel.Margin = outerMargin;
        panel.Children.Add(hour);
        panel.Children.Add(new TextBlock
        {
            Text = ":",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(3, 0, 3, 0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold
        });
        panel.Children.Add(minute);

        var combos = new TimeClockCombos(hour, minute, panel);
        combos.SetClock(initialClock ?? "00:00");
        return combos;
    }

    /// <summary>Fills existing named ComboBoxes (MainWindow XAML) once.</summary>
    internal static TimeClockCombos Attach(
        System.Windows.Controls.ComboBox hour,
        System.Windows.Controls.ComboBox minute,
        string? initialClock = null)
    {
        if (hour.Items.Count == 0)
        {
            for (int h = 0; h < 24; h++)
                hour.Items.Add(new ComboBoxItem { Content = h.ToString("00"), Tag = h });
        }
        if (minute.Items.Count == 0)
        {
            foreach (int m in QuarterMinutes)
                minute.Items.Add(new ComboBoxItem { Content = m.ToString("00"), Tag = m });
        }
        hour.Width = ComboWidth;
        hour.Height = ComboHeight;
        minute.Width = ComboWidth;
        minute.Height = ComboHeight;
        var combos = new TimeClockCombos(hour, minute, new StackPanel());
        combos.SetClock(initialClock ?? "00:00");
        return combos;
    }

    internal string GetClock()
    {
        int hour = ReadTag(Hour, 0);
        int minute = ReadTag(Minute, 0);
        return MaintenancePresentation.FormatClock(hour, MaintenancePresentation.SnapQuarterMinute(minute));
    }

    internal void GetHourMinute(out int hour, out int minute)
    {
        hour = Math.Clamp(ReadTag(Hour, 0), 0, 23);
        minute = MaintenancePresentation.SnapQuarterMinute(ReadTag(Minute, 0));
    }

    internal void SetClock(string? hhmm)
    {
        if (!MaintenancePresentation.TryParseClock(hhmm, out int hour, out int minute))
        {
            hour = 0;
            minute = 0;
        }
        SetHourMinute(hour, minute);
    }

    internal void SetHourMinute(int hour, int minute)
    {
        hour = Math.Clamp(hour, 0, 23);
        minute = MaintenancePresentation.SnapQuarterMinute(minute);
        _suppress = true;
        try
        {
            SelectTag(Hour, hour);
            SelectTag(Minute, minute);
        }
        finally { _suppress = false; }
    }

    /// <summary>
    /// Active-hours policy storage: legacy 0–23 means hour:00;
    /// values ≥ 24 are minutes from midnight (quarter steps).
    /// </summary>
    internal void SetFromActiveStored(int stored)
    {
        MaintenancePresentation.SplitActiveStored(stored, out int hour, out int minute);
        SetHourMinute(hour, minute);
    }

    internal int GetActiveStored()
    {
        GetHourMinute(out int hour, out int minute);
        return MaintenancePresentation.PackActiveStored(hour, minute);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        Changed?.Invoke();
    }

    private static System.Windows.Controls.ComboBox NewCombo() => new()
    {
        Width = ComboWidth,
        Height = ComboHeight,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center
    };

    private static int ReadTag(System.Windows.Controls.ComboBox box, int fallback)
    {
        if (box.SelectedItem is ComboBoxItem item && item.Tag is int value)
            return value;
        return fallback;
    }

    private static void SelectTag(System.Windows.Controls.ComboBox box, int value)
    {
        foreach (var obj in box.Items)
        {
            if (obj is ComboBoxItem item && item.Tag is int tag && tag == value)
            {
                box.SelectedItem = item;
                return;
            }
        }
        if (box.Items.Count > 0)
            box.SelectedIndex = 0;
    }
}
