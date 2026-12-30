using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UpdateExpress.Services;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;

namespace UpdateExpress;

/// <summary>
/// Update Express–styled replacement for classic Win32 MessageBox chrome:
/// soft page background, white rounded card, flat primary/secondary buttons, app language captions.
/// </summary>
internal sealed class AppDialog : Window
{
    private MessageBoxResult _result = MessageBoxResult.None;

    private AppDialog(
        string message,
        string title,
        MessageBoxButton buttons,
        MessageBoxImage image,
        Window? owner,
        string? primaryLabel = null,
        string? secondaryLabel = null,
        string? cancelLabel = null)
    {
        Title = title;
        Width = 560;
        SizeToContent = SizeToContent.Height;
        MinHeight = 170;
        MinWidth = 460;
        MaxWidth = 680;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = owner is null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner;
        if (owner is not null) Owner = owner;
        ShellChrome.ApplyWindow(this);
        if (owner is not null && RoundedWindowChrome.IsApplied(owner))
            RoundedWindowChrome.Apply(this);
        ShellChrome.FitToWorkArea(this);
        // Always force blue U — never inherit owner.Icon (can be stale/orange EXE cache).
        AppIcon.Apply(this);

        var primary = CreateChromeButton(
            primaryLabel ?? PrimaryCaption(buttons),
            primary: true,
            isDefault: true);
        primary.Click += (_, _) => Finish(PrimaryResult(buttons));

        var secondary = CreateChromeButton(
            secondaryLabel ?? SecondaryCaption(buttons),
            primary: false,
            isCancel: buttons is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel or MessageBoxButton.OKCancel);
        secondary.Click += (_, _) => Finish(SecondaryResult(buttons));

        var buttonRow = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            HorizontalAlignment = WpfHorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0)
        };

        if (buttons == MessageBoxButton.YesNoCancel)
        {
            // Primary | secondary | cancel — e.g. Install now | Open download page | Later.
            var cancel = CreateChromeButton(cancelLabel ?? AppLanguage.Cancel, primary: false, isCancel: true);
            cancel.Click += (_, _) => Finish(MessageBoxResult.Cancel);
            buttonRow.Children.Add(primary);
            buttonRow.Children.Add(secondary);
            buttonRow.Children.Add(cancel);
        }
        else if (buttons == MessageBoxButton.OK)
        {
            buttonRow.Children.Add(primary);
        }
        else if (buttons == MessageBoxButton.YesNo)
        {
            // Yes | No — e.g. Restart computer affirmative action on the left.
            buttonRow.Children.Add(primary);
            buttonRow.Children.Add(secondary);
        }
        else
        {
            // OKCancel stays Cancel | OK.
            buttonRow.Children.Add(secondary);
            buttonRow.Children.Add(primary);
        }

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var badge = KindBadge(image);
        Grid.SetColumn(badge, 0);
        body.Children.Add(badge);
        var text = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
            LineHeight = 20,
            Foreground = Hex("#242424"),
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0)
        };
        Grid.SetColumn(text, 1);
        body.Children.Add(text);

        Content = new Border
        {
            Margin = new Thickness(16),
            Background = Brushes.White,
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
                        Margin = new Thickness(0, 0, 0, 12),
                        TextWrapping = TextWrapping.Wrap
                    },
                    body,
                    buttonRow
                }
            }
        };
    }

    public static MessageBoxResult Show(
        Window? owner,
        string message,
        string title,
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None,
        string? primaryLabel = null,
        string? secondaryLabel = null,
        string? cancelLabel = null)
    {
        var dialog = new AppDialog(
            AppLanguage.T(message),
            UiPrompt.NoticeCaption(AppLanguage.T(title)),
            buttons,
            image,
            owner,
            primaryLabel is null ? null : AppLanguage.T(primaryLabel),
            secondaryLabel is null ? null : AppLanguage.T(secondaryLabel),
            cancelLabel is null ? null : AppLanguage.T(cancelLabel));
        dialog.ShowDialog();
        return dialog._result == MessageBoxResult.None
            ? buttons switch
            {
                MessageBoxButton.YesNo => MessageBoxResult.No,
                MessageBoxButton.YesNoCancel => MessageBoxResult.Cancel,
                MessageBoxButton.OKCancel => MessageBoxResult.Cancel,
                _ => MessageBoxResult.OK
            }
            : dialog._result;
    }

    public static MessageBoxResult Show(
        string message,
        string title,
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None,
        string? primaryLabel = null,
        string? secondaryLabel = null,
        string? cancelLabel = null) =>
        Show(System.Windows.Application.Current?.MainWindow as Window, message, title, buttons, image, primaryLabel, secondaryLabel, cancelLabel);

    /// <summary>Flat rounded chrome button used by AppDialog and AutoCloseInfoDialog.</summary>
    internal static Button CreateChromeButton(string content, bool primary, bool isDefault = false, bool isCancel = false)
    {
        var button = new Button
        {
            Content = content,
            MinWidth = primary ? 96 : 92,
            MinHeight = 27,
            Height = 27,
            MaxHeight = 27,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 0, 12, 0),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            FontFamily = ShellChrome.BodyFont,
            Background = primary ? Hex("#005FB8") : Hex("#FFFFFF"),
            Foreground = primary ? Brushes.White : Hex("#242424"),
            BorderBrush = primary ? Hex("#005FB8") : Hex("#E5E5E5"),
            BorderThickness = new Thickness(1),
            IsDefault = isDefault,
            IsCancel = isCancel,
            Cursor = System.Windows.Input.Cursors.Hand,
            VerticalContentAlignment = WpfVerticalAlignment.Center,
            HorizontalContentAlignment = WpfHorizontalAlignment.Center,
            Style = FlatButtonStyle()
        };
        return button;
    }

    private void Finish(MessageBoxResult result)
    {
        _result = result;
        try { DialogResult = result is MessageBoxResult.Yes or MessageBoxResult.OK; }
        catch { /* dialog may already be closing */ }
        Close();
    }

    private static string PrimaryCaption(MessageBoxButton buttons) => buttons switch
    {
        MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel => AppLanguage.Yes,
        _ => AppLanguage.Ok
    };

    private static string SecondaryCaption(MessageBoxButton buttons) => buttons switch
    {
        MessageBoxButton.OKCancel => AppLanguage.Cancel,
        _ => AppLanguage.No
    };

    private static MessageBoxResult PrimaryResult(MessageBoxButton buttons) => buttons switch
    {
        MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel => MessageBoxResult.Yes,
        MessageBoxButton.OKCancel => MessageBoxResult.OK,
        _ => MessageBoxResult.OK
    };

    private static MessageBoxResult SecondaryResult(MessageBoxButton buttons) => buttons switch
    {
        MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel => MessageBoxResult.No,
        MessageBoxButton.OKCancel => MessageBoxResult.Cancel,
        _ => MessageBoxResult.OK
    };

    private static Style FlatButtonStyle()
    {
        var style = new Style(typeof(Button));
        var template = new ControlTemplate(typeof(Button));
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        borderFactory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
            Path = new PropertyPath(BackgroundProperty)
        });
        borderFactory.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
            Path = new PropertyPath(BorderBrushProperty)
        });
        borderFactory.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
            Path = new PropertyPath(BorderThicknessProperty)
        });
        borderFactory.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
            Path = new PropertyPath(PaddingProperty)
        });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, WpfHorizontalAlignment.Center);
        presenter.SetValue(VerticalAlignmentProperty, WpfVerticalAlignment.Center);
        borderFactory.AppendChild(presenter);
        template.VisualTree = borderFactory;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.9));
        template.Triggers.Add(hover);
        var pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.82));
        template.Triggers.Add(pressed);

        style.Setters.Add(new Setter(TemplateProperty, template));
        return style;
    }

    private static UIElement KindBadge(MessageBoxImage image)
    {
        var (fill, glyph) = image switch
        {
            MessageBoxImage.Warning or MessageBoxImage.Exclamation => ("#CA5010", "!"),
            MessageBoxImage.Error or MessageBoxImage.Hand or MessageBoxImage.Stop => ("#C42B1C", "!"),
            MessageBoxImage.Question => ("#005FB8", "?"),
            _ => ("#005FB8", "i")
        };

        return new Grid
        {
            Width = 36,
            Height = 36,
            VerticalAlignment = WpfVerticalAlignment.Top,
            Children =
            {
                new Ellipse { Width = 36, Height = 36, Fill = Hex(fill) },
                new TextBlock
                {
                    Text = glyph,
                    FontSize = 16,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = WpfHorizontalAlignment.Center,
                    VerticalAlignment = WpfVerticalAlignment.Center
                }
            }
        };
    }

    private static SolidColorBrush Hex(string hex) =>
        new((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)!);
}
