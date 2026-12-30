using Microsoft.AspNetCore.SignalR.Client;
namespace PayX;

public class LoginPage : BasePage
{
    public LoginPage()
    {
        var url = new Entry { Text = Preferences.Get("url", "https://payx11.flyasp.net"), Placeholder = "Server URL" };
        var name = new Entry { Placeholder = "Username" };
        var pass = new Entry { Placeholder = "Password (8+ characters)", IsPassword = true };
        async Task Go(string path)
        {
            Api.Http = new() { BaseAddress = new Uri(url.Text) };
            var user = (name.Text ?? "").Trim().ToLowerInvariant();
            var r = await Api.Post(path, new { name = user, password = pass.Text ?? "" });
            var s = await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<Session>(r.Content);
            Api.Token = s!.Token; Api.User = user;
            Api.Http.DefaultRequestHeaders.Authorization = new("Bearer", Api.Token);
            Preferences.Set("url", url.Text);
            Application.Current!.Windows[0].Page = new MainShell();
        }
        foreach (var v in new View[] { Text("PayX", 40), Text("Pay • Post • Connect"), url, name, pass,
            Btn("Log in", () => Go("/login")), Btn("Create account", () => Go("/register")) }) Body.Add(v);
    }
}

public class MainShell : Shell
{
    public MainShell()
    {
        var tabs = new TabBar();
        foreach (var (title, type) in new[] { ("Home", typeof(HomePage)), ("Wallet", typeof(WalletPage)), ("Create", typeof(CreatePage)), ("Chat", typeof(ChatPage)), ("Profile", typeof(ProfilePage)) })
            tabs.Items.Add(new ShellContent { Title = title, ContentTemplate = new DataTemplate(type), Route = title.ToLower(), Icon = title.ToLower() + ".png" });
        Items.Add(tabs);
        SetNavBarIsVisible(this, false);
        SetTabBarBackgroundColor(this, Colors.White);
        SetTabBarTitleColor(this, Color.FromArgb("#FF0A54"));
        SetTabBarForegroundColor(this, Color.FromArgb("#FF0A54"));
        SetTabBarUnselectedColor(this, Colors.Gray);
    }
}

