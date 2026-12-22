using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using ComboBoxItem = System.Windows.Controls.ComboBoxItem;
using RadioButton = System.Windows.Controls.RadioButton;
using TextBox = System.Windows.Controls.TextBox;
using UserControl = System.Windows.Controls.UserControl;

namespace UpdateExpress;

/// <summary>
/// Shared look for the hosted Settings and Proxy pages: same card, type, choice chips,
/// switches, inputs, and 27px buttons as the other main-window pages.
/// </summary>
internal static class SettingsFormChrome
{
    private static readonly ControlTemplate ChoiceTemplate = ParseTemplate("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                         TargetType="RadioButton">
          <Border x:Name="Outer" Background="#FFFFFF" BorderBrush="#E5E5E5" BorderThickness="1"
                  CornerRadius="4" Padding="{TemplateBinding Padding}" SnapsToDevicePixels="True">
            <ContentPresenter x:Name="Label" HorizontalAlignment="Center" VerticalAlignment="Center"
                              RecognizesAccessKey="True"
                              TextElement.Foreground="{TemplateBinding Foreground}"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="Outer" Property="Background" Value="#F7F7F7"/>
            </Trigger>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="Outer" Property="Background" Value="#005FB8"/>
              <Setter TargetName="Outer" Property="BorderBrush" Value="#005FB8"/>
              <Setter TargetName="Label" Property="TextElement.Foreground" Value="#FFFFFF"/>
              <Setter Property="Foreground" Value="#FFFFFF"/>
              <Setter Property="FontWeight" Value="SemiBold"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private static readonly ControlTemplate SwitchTemplate = ParseTemplate("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                         TargetType="CheckBox">
          <StackPanel Orientation="Horizontal">
            <Border x:Name="Track" Width="36" Height="18" CornerRadius="9" Background="#C8C8C8" VerticalAlignment="Center">
              <Ellipse x:Name="Knob" Width="14" Height="14" Fill="White" HorizontalAlignment="Left" Margin="2,0,0,0"/>
            </Border>
            <ContentPresenter Margin="8,0,0,0" VerticalAlignment="Center" RecognizesAccessKey="True"
                              TextElement.Foreground="{TemplateBinding Foreground}"/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="Track" Property="Background" Value="#107C10"/>
              <Setter TargetName="Knob" Property="HorizontalAlignment" Value="Right"/>
              <Setter TargetName="Knob" Property="Margin" Value="0,0,2,0"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.55"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private static readonly ControlTemplate ComboTemplate = ParseTemplate("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                         TargetType="ComboBox">
          <Grid>
            <ToggleButton Focusable="False" ClickMode="Press" Background="{TemplateBinding Background}"
                          BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"
                          IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}">
              <ToggleButton.Template>
                <ControlTemplate TargetType="ToggleButton">
                  <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                          BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4" SnapsToDevicePixels="True">
                    <Path Data="M0,0 L4,4 L8,0" Stroke="#616161" StrokeThickness="1.4"
                          HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,10,0"
                          StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"/>
                  </Border>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter Margin="10,0,28,0" VerticalAlignment="Center" HorizontalAlignment="Left"
                              IsHitTestVisible="False"
                              Content="{TemplateBinding SelectionBoxItem}"
                              ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"
                              ContentTemplateSelector="{TemplateBinding ItemTemplateSelector}"
                              TextElement.Foreground="{TemplateBinding Foreground}"/>
            <Popup IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom" AllowsTransparency="True"
                   Focusable="False" PopupAnimation="Fade">
              <Border Background="#FFFFFF" BorderBrush="#E5E5E5" BorderThickness="1" CornerRadius="4"
                      MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}"
                      SnapsToDevicePixels="True">
                <ScrollViewer MaxHeight="{TemplateBinding MaxDropDownHeight}" CanContentScroll="True">
                  <ItemsPresenter/>
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.55"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private static readonly ControlTemplate TextBoxTemplate = ParseTemplate("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                         TargetType="TextBox">
          <Border x:Name="Outer" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4" SnapsToDevicePixels="True">
            <ScrollViewer x:Name="PART_ContentHost" Margin="{TemplateBinding Padding}"
                          VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="Outer" Property="Background" Value="#F3F3F3"/>
              <Setter Property="Foreground" Value="#616161"/>
            </Trigger>
            <Trigger Property="IsReadOnly" Value="True">
              <Setter TargetName="Outer" Property="Background" Value="#F9F9F9"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private static readonly Style ComboItemStyle = CreateComboItemStyle();

    internal static void ApplyPage(UserControl view)
    {
        view.FontFamily = ShellChrome.BodyFont;
        view.FontSize = ShellChrome.BodySize;
        view.Foreground = ShellChrome.TextPrimary;
        view.Background = ShellChrome.Canvas;
    }

    internal static Border PageCard(UIElement child) => new()
    {
        Margin = new Thickness(0),
        Background = ShellChrome.Card,
        BorderBrush = ShellChrome.CardBorder,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(16),
        Child = child
    };

    internal static void StyleCaption(TextBlock caption, Thickness margin)
    {
        caption.FontFamily = ShellChrome.BodyFont;
        caption.FontSize = ShellChrome.BodySize;
        caption.FontWeight = FontWeights.SemiBold;
        caption.Foreground = ShellChrome.TextPrimary;
        caption.Margin = margin;
    }

    internal static void StyleSecondary(TextBlock text)
    {
        text.FontFamily = ShellChrome.BodyFont;
        text.FontSize = ShellChrome.BodySize;
        text.Foreground = ShellChrome.TextSecondary;
        text.TextWrapping = TextWrapping.Wrap;
    }

    internal static void StyleChoice(RadioButton radio, Thickness margin)
    {
        radio.Template = ChoiceTemplate;
        radio.Height = 27;
        radio.MinHeight = 27;
        radio.MaxHeight = 27;
        radio.Padding = new Thickness(10, 0, 10, 0);
        radio.Margin = margin;
        radio.FontFamily = ShellChrome.BodyFont;
        radio.FontSize = ShellChrome.BodySize;
        radio.Background = ShellChrome.Card;
        radio.Cursor = System.Windows.Input.Cursors.Hand;
        radio.VerticalAlignment = VerticalAlignment.Center;
        radio.VerticalContentAlignment = VerticalAlignment.Center;
    }

    internal static void StyleSwitch(CheckBox box, Thickness margin)
    {
        box.Template = SwitchTemplate;
        box.Margin = margin;
        box.FontFamily = ShellChrome.BodyFont;
        box.FontSize = ShellChrome.BodySize;
        box.Foreground = ShellChrome.TextPrimary;
        box.Cursor = System.Windows.Input.Cursors.Hand;
        box.VerticalAlignment = VerticalAlignment.Center;
        box.VerticalContentAlignment = VerticalAlignment.Center;
    }

    internal static void StyleCombo(ComboBox box)
    {
        box.Template = ComboTemplate;
        box.ItemContainerStyle = ComboItemStyle;
        box.Height = 32;
        box.MinHeight = 32;
        box.FontFamily = ShellChrome.BodyFont;
        box.FontSize = ShellChrome.BodySize;
        box.Foreground = ShellChrome.TextPrimary;
        box.Background = ShellChrome.Card;
        box.BorderBrush = ShellChrome.ButtonBorder;
        box.BorderThickness = new Thickness(1);
        box.Padding = new Thickness(10, 0, 10, 0);
        box.VerticalContentAlignment = VerticalAlignment.Center;
        box.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        box.MaxDropDownHeight = 240;
    }

    internal static void StyleInput(TextBox box, bool multiline = false)
    {
        box.Template = TextBoxTemplate;
        box.FontFamily = ShellChrome.BodyFont;
        box.FontSize = ShellChrome.BodySize;
        box.Foreground = ShellChrome.TextPrimary;
        box.Background = ShellChrome.Card;
        box.BorderBrush = ShellChrome.ButtonBorder;
        box.BorderThickness = new Thickness(1);
        box.Padding = multiline ? new Thickness(10, 8, 10, 8) : new Thickness(10, 0, 10, 0);
        box.VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center;
        if (!multiline)
        {
            box.Height = 32;
            box.MinHeight = 32;
        }
    }

    internal static void StyleSecondaryButton(Button button, double marginRight = 8)
    {
        button.Height = 27;
        button.MinHeight = 27;
        button.MaxHeight = 27;
        button.Padding = new Thickness(10, 0, 10, 0);
        button.Margin = new Thickness(0, 0, marginRight, 0);
        button.FontFamily = ShellChrome.BodyFont;
        button.FontSize = ShellChrome.BodySize;
        button.Background = ShellChrome.Card;
        button.Foreground = ShellChrome.TextPrimary;
        button.BorderBrush = ShellChrome.ButtonBorder;
        button.BorderThickness = new Thickness(1);
        button.Cursor = System.Windows.Input.Cursors.Hand;
        button.VerticalAlignment = VerticalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
        button.HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center;
    }

    internal static void StylePrimaryButton(Button button)
    {
        StyleSecondaryButton(button, marginRight: 0);
        button.Background = ShellChrome.Accent;
        button.Foreground = Brushes.White;
        button.BorderBrush = ShellChrome.Accent;
        button.FontWeight = FontWeights.SemiBold;
        button.Padding = new Thickness(12, 0, 12, 0);
    }

    private static Style CreateComboItemStyle()
    {
        var style = new Style(typeof(ComboBoxItem));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.FontFamilyProperty, ShellChrome.BodyFont));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.FontSizeProperty, ShellChrome.BodySize));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, ShellChrome.TextPrimary));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.PaddingProperty, new Thickness(10, 6, 10, 6)));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, ShellChrome.Card));
        return style;
    }

    private static ControlTemplate ParseTemplate(string xaml) =>
        (ControlTemplate)XamlReader.Parse(xaml);
}
