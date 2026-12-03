using Sensei.Mobile.Core;
using Sensei.Mobile.Pages;
namespace Sensei.Mobile;
public partial class AppShell : Shell
{
    public AppShell(LearnPage learn, PracticePage practice, AccountPage account)
    {
        InitializeComponent();
        var tabs = new TabBar();
        tabs.Items.Add(new ShellContent { Title = "Learn", Icon = "learn.svg", Route = "learn", Content = learn });
        tabs.Items.Add(new ShellContent { Title = "Practice", Icon = "practice.svg", Route = "practice", Content = practice });
        tabs.Items.Add(new ShellContent { Title = "Account", Icon = "account.svg", Route = "account", Content = account });
        Items.Add(tabs);
    }
}
