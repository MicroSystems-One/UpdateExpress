using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using UpdateExpress.Services;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace UpdateExpress;

/// <summary>
/// Small numeric prompt used when Helsesjekk asks how many users share the network.
/// </summary>
internal sealed class AppNumberPrompt : Window
{
    private readonly WpfTextBox _input;
    private int? _value;

    private AppNumberPrompt(Window? owner, string title, string message, int defaultValue, int min, int max)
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

        _input = new WpfTextBox
        {
            Text = defaultValue.ToString(CultureInfo.InvariantCulture),
            FontSize = 14,
            FontFamily = ShellChrome.BodyFont,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 12, 0, 0),
            MaxLength = 4,
            HorizontalContentAlignment = WpfHorizontalAlignment.Left
        };
        _input.PreviewTextInput += (_, e) =>
        {
            e.Handled = e.Text.Any(c => !char.IsDigit(c));
        };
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
