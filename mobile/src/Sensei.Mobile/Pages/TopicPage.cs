using Sensei.Mobile.Controls;
using Sensei.Mobile.Core;
using Sensei.Mobile.Core.Contracts;
namespace Sensei.Mobile.Pages;

public sealed class TopicPage : ContentPage
{
    public TopicPage(WorkspaceViewModel vm, TopicResource topic)
    {
        Title = "Explore topic"; BindingContext = vm;
        var content = new VerticalStackLayout { Padding = 20, Spacing = 20 };
        content.Add(MaterialBlocks.Text("TOPIC LIBRARY", "Eyebrow"));
        content.Add(MaterialBlocks.Text(topic.Concept.Name, "Heading"));
        content.Add(MaterialBlocks.Text(topic.Concept.Description)); content.Add(new StatusView());
        content.Add(MaterialBlocks.Action("Practice this topic", async () =>
        {
            vm.SelectedConcept = topic.Concept.Id; vm.SelectedTopicName = topic.Concept.Name;
            await Shell.Current.GoToAsync("//practice");
        }));
        content.Add(MaterialBlocks.Text("Reading material", "Subheading"));
        if (topic.MaterialVersions.Length == 0) content.Add(MaterialBlocks.Text("No reading material is available for this topic yet.", "Muted"));
        for (var n = 0; n < topic.MaterialVersions.Length; n++)
        {
            var id = topic.MaterialVersions[n];
            content.Add(MaterialBlocks.Action($"Read material {n + 1}", async () =>
            {
                if (await vm.Run(() => vm.ReadMaterial(id)))
                {
                    var page = new ContentPage { Title = "Reading" };
                    page.Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Spacing = 20, Children =
                        { MaterialBlocks.Text(topic.Concept.Name, "Heading"), MaterialBlocks.Build(vm.Material!.Blocks) } } };
                    await Navigation.PushAsync(page);
                }
            }, true));
        }
        Content = new ScrollView { Content = content };
    }
}
