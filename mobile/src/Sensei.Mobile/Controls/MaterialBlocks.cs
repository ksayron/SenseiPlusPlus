using Sensei.Mobile.Core.Contracts;
namespace Sensei.Mobile.Controls;

public static class MaterialBlocks
{
    public static Label Text(string text, string? style = null)
    {
        var label = new Label { Text = text, LineBreakMode = LineBreakMode.WordWrap };
        if (style is not null) label.Style = (Style)Application.Current!.Resources[style];
        return label;
    }
    public static Button Action(string text, Func<Task> action, bool secondary = false)
    {
        var button = new Button { Text = text };
        if (secondary) button.Style = (Style)Application.Current!.Resources["SecondaryButton"];
        button.Clicked += async (_, _) => await action();
        return button;
    }
    private static bool SafeUrl(string? value, out Uri uri) => Uri.TryCreate(value, UriKind.Absolute, out uri!) && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0;
    public static View Build(ContentBlock[] blocks)
    {
        var layout = new VerticalStackLayout { Spacing = 16 };
        foreach (var block in blocks)
        {
            switch (block.Kind)
            {
                case "heading": layout.Add(Text(block.Text, "Subheading")); break;
                case "paragraph": layout.Add(Text(block.Text)); break;
                case "list": foreach (var item in block.Items ?? []) layout.Add(Text("•  " + item)); break;
                case "code":
                    var code = Text(block.Text); code.FontFamily = "DMMono"; code.FontSize = 14;
                    var scroll = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = code };
                    SemanticProperties.SetDescription(scroll, (block.Language ?? "Source") + " code");
                    var panel = new Border { Padding = 14, Content = scroll }; panel.SetDynamicResource(VisualElement.BackgroundColorProperty, "Soft");
                    layout.Add(panel);
                    layout.Add(Action("Copy code", async () => await Clipboard.Default.SetTextAsync(block.Text), true)); break;
                case "link":
                    if (SafeUrl(block.Url, out var target)) layout.Add(Action("Open reference: " + block.Text, async () =>
                    {
                        try { await Browser.Default.OpenAsync(target, BrowserLaunchMode.SystemPreferred); }
                        catch { await Shell.Current.DisplayAlertAsync("Reference unavailable", "Could not open this reference. Check your connection.", "OK"); }
                    }, true));
                    else layout.Add(Text("Reference unavailable.", "Muted"));
                    break;
                case "image":
                    if (SafeUrl(block.Url, out var imageUrl))
                    {
                        var image = new Image { Source = imageUrl, Aspect = Aspect.AspectFit, HeightRequest = 200 };
                        SemanticProperties.SetDescription(image, block.Alt ?? "Learning illustration"); layout.Add(image);
                    }
                    layout.Add(Text("Illustration: " + (block.Alt ?? "No description supplied. Image requires a connection."), "Muted")); break;
                default: layout.Add(Text("This content block needs a newer client.", "Muted")); break;
            }
        }
        return layout;
    }
}
