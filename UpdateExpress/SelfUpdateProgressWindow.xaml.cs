using System.Windows;

namespace UpdateExpress;

public partial class SelfUpdateProgressWindow : Window
{
    public SelfUpdateProgressWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        ApplyLanguage();
    }

    private void ApplyLanguage()
    {
        Title = UpdateExpress.Services.AppLanguage.T("Updating Update Express");
        if (Content is System.Windows.Controls.Border border
            && border.Child is System.Windows.Controls.StackPanel panel)
        {
            if (panel.Children[0] is System.Windows.Controls.TextBlock heading)
                heading.Text = UpdateExpress.Services.AppLanguage.T("Installing Update Express update…");
            if (panel.Children.Count > 1 && panel.Children[1] is System.Windows.Controls.TextBlock stage
                && stage.Text == "Preparing…")
                stage.Text = UpdateExpress.Services.AppLanguage.T("Preparing…");
            if (panel.Children.Count > 3 && panel.Children[3] is System.Windows.Controls.TextBlock note)
                note.Text = UpdateExpress.Services.AppLanguage.T("Do not close this window. The app will restart when the package is verified.");
        }
    }

    public void SetStage(string text)
    {
        StageText.Text = text;
    }
}
