using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using UpdateExpress.Services;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace UpdateExpress;

/// <summary>
/// Small numeric prompt used when Helsesjekk asks how many users share the network.
/// </summary>
internal sealed class AppNumberPrompt : Window
{
    internal const int MaxDigits = 4;
    internal const int FrameDigits = 6;

    private readonly WpfTextBox _input;
    private int? _value;

    internal AppNumberPrompt(Window? owner, string title, string message, int defaultValue, int min, int max)
    {
        Title = title;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        MinHeight = 170;
        MinWidth = 420;
        MaxWidth = 560;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = owner is null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner;
        if (owner is not null) Owner = owner;
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        AppIcon.Apply(this);

        double fieldWidth = FieldWidth();
        _input = new WpfTextBox
        {
            Text = defaultValue.ToString(CultureInfo.InvariantCulture),
            FontSize = 14,
            FontFamily = ShellChrome.BodyFont,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 12, 0, 0),
            MaxLength = MaxDigits,
            TextAlignment = TextAlignment.Center,
            HorizontalContentAlignment = WpfHorizontalAlignment.Center,
            HorizontalAlignment = WpfHorizontalAlignment.Left,
            Width = fieldWidth,
            MinWidth = fieldWidth,
            MaxWidth = fieldWidth,
            AllowDrop = false
        };
        _input.PreviewTextInput += (_, e) =>
        {
            e.Handled = !AllowsEdit(_input.Text, _input.SelectionStart, _input.SelectionLength, e.Text);
        };
        System.Windows.DataObject.AddPastingHandler(_input, OnPaste);
        _input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                if (TryAccept(min, max))
                    DialogResult = true;
                e.Handled = true;
            }
        };

        var ok = AppDialog.CreateChromeButton(AppLanguage.Ok, primary: true, isDefault: true);
        ok.Click += (_, _) =>
        {
            if (TryAccept(min, max))
                DialogResult = true;
        };
        var cancel = AppDialog.CreateChromeButton(AppLanguage.Cancel, primary: false, isCancel: true);
        cancel.Click += (_, _) =>
        {
            DialogResult = false;
            Close();
        };

        var buttons = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            HorizontalAlignment = WpfHorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0),
            Children = { ok, cancel }
        };

        Content = new Border
        {
            Margin = new Thickness(16),
            Background = System.Windows.Media.Brushes.White,
            BorderBrush = Hex("#F0F0F0"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(18),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = title,
                        FontFamily = ShellChrome.BodyFont,
                        FontSize = 16,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Hex("#242424"),
                        Margin = new Thickness(0, 0, 0, 8),
                        TextWrapping = TextWrapping.Wrap
                    },
                    new TextBlock
                    {
                        Text = message,
                        FontSize = 14,
                        LineHeight = 20,
                        Foreground = Hex("#242424"),
                        TextWrapping = TextWrapping.Wrap
                    },
                    _input,
                    buttons
                }
            }
        };

        Loaded += (_, _) =>
        {
            _input.Focus();
            _input.SelectAll();
        };
    }

    internal int? Value => _value;

    internal WpfTextBox CountField => _input;

    /// <summary>Frame width for about six digits, plus the field padding and border.</summary>
    internal static double FieldWidth()
    {
        var typeface = new System.Windows.Media.Typeface(
            ShellChrome.BodyFont,
            FontStyles.Normal,
            FontWeights.Normal,
            FontStretches.Normal);
        var sample = new System.Windows.Media.FormattedText(
            new string('0', FrameDigits),
            CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            typeface,
            14,
            System.Windows.Media.Brushes.Black,
            1.0);
        return Math.Ceiling(sample.WidthIncludingTrailingWhitespace) + 16 + 4;
    }

    /// <summary>
    /// True when inserting <paramref name="incoming"/> keeps the field at most
    /// <see cref="MaxDigits"/> ASCII digits and nothing else.
    /// </summary>
    internal static bool AllowsEdit(string? current, int selectionStart, int selectionLength, string? incoming)
    {
        current ??= "";
        incoming ??= "";
        if (incoming.Length == 0)
            return current.Length - Math.Max(0, selectionLength) <= MaxDigits;

        if (incoming.Any(c => c is < '0' or > '9'))
            return false;

        if (selectionStart < 0) selectionStart = 0;
        if (selectionStart > current.Length) selectionStart = current.Length;
        if (selectionLength < 0) selectionLength = 0;
        if (selectionStart + selectionLength > current.Length)
            selectionLength = current.Length - selectionStart;

        int nextLength = current.Length - selectionLength + incoming.Length;
        return nextLength <= MaxDigits;
    }

    internal static int? Ask(
        Window? owner,
        string titleKey,
        string messageKey,
        int defaultValue = 1,
        int min = 1,
        int max = 500)
    {
        var dialog = new AppNumberPrompt(
            owner,
            AppLanguage.T(titleKey),
            AppLanguage.T(messageKey),
            defaultValue,
            min,
            max);
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    private void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (!TryGetClipboardText(e.SourceDataObject, out string paste)
            || !AllowsEdit(_input.Text, _input.SelectionStart, _input.SelectionLength, paste))
        {
            e.CancelCommand();
        }
    }

    private static bool TryGetClipboardText(System.Windows.IDataObject data, out string text)
    {
        text = "";
        if (data.GetDataPresent(System.Windows.DataFormats.UnicodeText, true))
        {
            text = data.GetData(System.Windows.DataFormats.UnicodeText, true) as string ?? "";
            return true;
        }

        if (data.GetDataPresent(System.Windows.DataFormats.Text, true))
        {
            text = data.GetData(System.Windows.DataFormats.Text, true) as string ?? "";
            return true;
        }

        return false;
    }

    private bool TryAccept(int min, int max)
    {
        if (!int.TryParse(_input.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            || value < min
            || value > max)
        {
            UiPrompt.Show(this,
                AppLanguage.Tf("Enter a whole number between {0} and {1}.", min, max),
                Title,
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            _input.Focus();
            _input.SelectAll();
            return false;
        }

        _value = value;
        return true;
    }

    private static System.Windows.Media.SolidColorBrush Hex(string hex) =>
        new((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)!);
}
