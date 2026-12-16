using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace PetMaker;

public static class ConfirmDialog
{
    public static Task<bool> Ask(Window owner, string title, string message, string yes, string no)
    {
        var window = new Window
        {
            Title = title,
            Width = 360,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };

        var yesButton = new Button { Content = yes };
        var noButton = new Button { Content = no, IsCancel = true };
        yesButton.Click += (_, _) => window.Close(true);
        noButton.Click += (_, _) => window.Close(false);

        window.Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(16),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { noButton, yesButton },
                },
            },
        };

        return window.ShowDialog<bool>(owner);
    }
}
