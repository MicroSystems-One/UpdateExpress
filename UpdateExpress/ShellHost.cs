using System.Windows;

namespace UpdateExpress;

/// <summary>Owner window for dialogs opened from a page hosted in the main shell.</summary>
internal static class ShellHost
{
    internal static Window? OwnerOf(DependencyObject? element) =>
        element is null
            ? Application.Current?.MainWindow as Window
            : Window.GetWindow(element) ?? Application.Current?.MainWindow as Window;
}
