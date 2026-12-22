using System.Windows;
using System.Windows.Controls;
using Xunit;

namespace UpdateExpress.Tests;

public class AppNumberPromptTests
{
    [Theory]
    [InlineData("", 0, 0, "1", true)]
    [InlineData("1", 1, 0, "2", true)]
    [InlineData("12", 2, 0, "34", true)]
    [InlineData("1234", 4, 0, "5", false)]
    [InlineData("1234", 0, 4, "9", true)]
    [InlineData("12", 2, 0, "a", false)]
    [InlineData("12", 2, 0, " ", false)]
    [InlineData("12", 2, 0, "-", false)]
    [InlineData("12", 2, 0, ".", false)]
    [InlineData("1", 1, 0, "12a", false)]
    [InlineData("", 0, 0, "12345", false)]
    [InlineData("12", 1, 1, "34", true)]
    public void AllowsEdit_keeps_at_most_four_digits(
        string current,
        int selectionStart,
        int selectionLength,
        string incoming,
        bool allowed)
    {
        Assert.Equal(allowed, AppNumberPrompt.AllowsEdit(current, selectionStart, selectionLength, incoming));
    }

    [Fact]
    public void Count_field_is_centered_and_limited_to_four_digits()
    {
        WpfTestHost.Run(() =>
        {
            var prompt = new AppNumberPrompt(
                owner: null,
                title: "Users sharing this network",
                message: "How many users or employees share this network?",
                defaultValue: 1,
                min: 1,
                max: 500)
            {
                Left = -32000,
                Top = -32000,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual
            };

            prompt.Show();
            prompt.UpdateLayout();

            TextBox field = prompt.CountField;
            Assert.Equal("1", field.Text);
            Assert.Equal(AppNumberPrompt.MaxDigits, field.MaxLength);
            Assert.Equal(TextAlignment.Center, field.TextAlignment);
            Assert.Equal(HorizontalAlignment.Center, field.HorizontalContentAlignment);
            Assert.Equal(HorizontalAlignment.Left, field.HorizontalAlignment);
            Assert.Equal(AppNumberPrompt.FieldWidth(), field.Width);
            Assert.True(field.ActualWidth < prompt.ActualWidth / 2);
            Assert.InRange(field.ActualWidth, AppNumberPrompt.FieldWidth() - 1, AppNumberPrompt.FieldWidth() + 1);

            prompt.Close();
        });
    }
}
