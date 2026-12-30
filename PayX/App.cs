using System.Net.Http.Json;
using Microsoft.Maui.Controls.Shapes;
namespace PayX;

public record Session(string Token);
public record Me(string Name, decimal Balance);
public record Tx(int Id, string From, string To, decimal Amount, string Status);
public record Post(int Id, string Author, string Text, bool IsStory, int Likes, int Comments);
public record Comment(string Author, string Text);
public record Msg(string From, string To, string Text);

public class App : Application
{
    protected override Window CreateWindow(IActivationState? s)
    {
        UserAppTheme = AppTheme.Light;
        return new Window(new LoginPage());
    }
}

public static class Api
{
    public static HttpClient Http = new();
    public static string Token = "", User = "";
    public static async Task<T> Get<T>(string url) => (await Http.GetFromJsonAsync<T>(url))!;
    public static async Task<HttpResponseMessage> Post(string url, object? body = null)
    {
        var r = await Http.PostAsJsonAsync(url, body ?? new { });
        if (!r.IsSuccessStatusCode) throw new Exception($"Request failed ({(int)r.StatusCode}). Check your input.");
        return r;
    }
}

public class BasePage : ContentPage
{
    protected static readonly Color Pink = Color.FromArgb("#FF0A54"), Dark = Color.FromArgb("#F2F4FA");
    protected readonly VerticalStackLayout Body = new() { Padding = 16, Spacing = 12 };
    public BasePage() { BackgroundColor = Colors.White; Content = new ScrollView { Content = Body }; }
    protected override async void OnAppearing() { base.OnAppearing(); await Safe(Load); }
    protected virtual Task Load() => Task.CompletedTask;
    protected async Task Safe(Func<Task> f)
    {
        try { await f(); } catch (Exception e) { await DisplayAlertAsync("PayX", e.Message, "OK"); }
    }
    protected Button Btn(string text, Func<Task> f)
    {
        var b = new Button { Text = text, BackgroundColor = Pink, TextColor = Colors.White, CornerRadius = 14 };
        b.Clicked += async (_, _) => await Safe(f);
        return b;
    }
    protected static Label Text(string t, double size = 15) => new() { Text = t, FontSize = size, TextColor = Color.FromArgb("#111111") };
    protected static Border Card(params View[] views)
    {
        var s = new VerticalStackLayout { Spacing = 8 };
        foreach (var v in views) s.Add(v);
        return new Border { Content = s, Padding = 14, BackgroundColor = Dark, Stroke = Colors.Transparent, StrokeShape = new RoundRectangle { CornerRadius = 18 } };
    }
    protected static Grid Row(params View[] views)
    {
        var g = new Grid { ColumnSpacing = 8 };
        for (int i = 0; i < views.Length; i++) { g.ColumnDefinitions.Add(new(GridLength.Star)); g.Add(views[i], i); }
        return g;
    }
    protected static Border Hero(string title, decimal balance) => new()
    {
        Padding = 20, Stroke = Pink, StrokeShape = new RoundRectangle { CornerRadius = 22 },
        Background = new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb("#C4003C"), 0), new(Color.FromArgb("#2A0014"), 1) }, new Point(0, 0), new Point(1, 1)),
        Content = new VerticalStackLayout { Spacing = 6, Children = { new Label { Text = title, TextColor = Colors.White }, new Label { Text = $"₹{balance:N2}", FontSize = 36, TextColor = Colors.White } } }
    };
    protected View Tile(string icon, string label, Func<Task> f, double radius = 16)
    {
        var box = new Border { HeightRequest = 62, WidthRequest = 62, HorizontalOptions = LayoutOptions.Center, BackgroundColor = Dark, Stroke = Pink, StrokeThickness = 2,
            StrokeShape = new RoundRectangle { CornerRadius = radius }, Content = new Label { Text = icon, FontSize = 24, TextColor = Pink, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center } };
        var name = Text(label, 12); name.HorizontalOptions = LayoutOptions.Center;
        var tile = new VerticalStackLayout { Spacing = 4, Children = { box, name } };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await Safe(f);
        tile.GestureRecognizers.Add(tap);
        return tile;
    }
    protected Task<string?> Ask(string q) => DisplayPromptAsync("PayX", q)!;
}
