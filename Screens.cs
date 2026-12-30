using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Maui.Controls.Shapes;
namespace PayX;

public abstract class Screen : BasePage
{
    protected static readonly Color Purple = Color.FromArgb("#B14CFF"), Green = Color.FromArgb("#2EE67A");

    protected static Border Avatar(string name, double size = 46) => new()
    {
        WidthRequest = size, HeightRequest = size, Stroke = Pink, StrokeThickness = 2, BackgroundColor = Color.FromArgb("#3A0B2E"),
        StrokeShape = new RoundRectangle { CornerRadius = size / 2 }, VerticalOptions = LayoutOptions.Center,
        Content = new Label { Text = name[..1].ToUpper(), FontSize = size / 2.5, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }
    };
    protected static Grid Line(View left, View middle, View right)
    {
        var g = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        g.Add(left, 0); g.Add(middle, 1); g.Add(right, 2);
        return g;
    }
    protected static VerticalStackLayout Two(string top, string bottom)
    {
        var small = Text(bottom, 12); small.TextColor = Colors.Gray;
        return new() { VerticalOptions = LayoutOptions.Center, Children = { Text(top, 16), small } };
    }
    protected static Task Go(string tab) => Shell.Current.GoToAsync("//" + tab);

    protected async Task Money(string kind)
    {
        var to = (await Ask("Username"))?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(to)) await Navigation.PushModalAsync(new PayPage(to, kind));
    }
    public static List<string> People => Preferences.Get("people_" + Api.User, "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
    public static void Remember(string n) => Preferences.Set("people_" + Api.User, string.Join(",", People.Where(x => x != n).Prepend(n).Take(20)));
    protected static (ImageSource? Photo, string Caption) Parse(string text)
    {
        if (!text.StartsWith("img:")) return (null, text);
        var parts = text[4..].Split('|', 2);
        var bytes = Convert.FromBase64String(parts[0]);
        return (ImageSource.FromStream(() => new MemoryStream(bytes)), parts.Length > 1 ? parts[1] : "");
    }
    protected async Task PhotoPost(bool story)
    {
        var file = await MediaPicker.Default.PickPhotoAsync(new MediaPickerOptions { MaximumWidth = 720, MaximumHeight = 720, CompressionQuality = 60 });
        if (file == null) return;
        using var input = await file.OpenReadAsync();
        var copy = new MemoryStream();
        await input.CopyToAsync(copy);
        if (copy.Length > 300_000) throw new Exception("Photo is too large. Choose a smaller one.");
        var caption = story ? "" : await Ask("Write a caption") ?? "";
        await Api.Post("/api/posts", new { text = $"img:{Convert.ToBase64String(copy.ToArray())}|{caption}", isStory = story });
        await Go("home"); await Load();
    }
    protected async Task Split()
    {
        var names = (await Ask("Friends' usernames, separated by commas"))?.ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Where(n => n != Api.User).ToList();
        if (names == null || names.Count == 0) return;
        if (!decimal.TryParse(await Ask("Total bill (₹), shared with you"), out var total)) return;
        var share = Math.Floor(total / (names.Count + 1) * 100) / 100;
        if (!await DisplayAlertAsync("Split bill", $"Request ₹{share:N2} from each of {names.Count}?", "Send", "Cancel")) return;
        foreach (var to in names) await Api.Post("/api/request", new { to, amount = share });
        await Load();
    }
    protected async Task Follow()
    {
        var n = (await Ask("Username to follow"))?.Trim();
        if (string.IsNullOrEmpty(n)) return;
        await Api.Post($"/api/follow/{Uri.EscapeDataString(n)}");
        await Load();
    }
    protected async Task NewPost(bool story)
    {
        var t = await Ask(story ? "Your story" : "What's on your mind?");
        if (string.IsNullOrWhiteSpace(t)) return;
        await Api.Post("/api/posts", new { text = t, isStory = story });
        await Go("home"); await Load();
    }
}

public class HomePage : Screen
{
    protected override async Task Load()
    {
        var posts = await Api.Get<List<Post>>("/api/posts");
        var txs = await Api.Get<List<Tx>>("/api/tx");
        var due = txs.Count(t => t.From == Api.User && t.Status == "Requested");
        Body.Clear();
        Body.Add(Line(Text("PayX", 30), Text(""), Row(Small($"♡ {due}", () => Go("wallet")), Small("✉", () => Go("chat")))));

        var stories = new HorizontalStackLayout { Spacing = 12, Children = { Tile("+", "Your story", () => PhotoPost(true), 31) } };
        foreach (var p in posts.Where(p => p.IsStory))
            stories.Add(Tile(p.Author[..1].ToUpper(), p.Author, () => Story(p), 31));
        Body.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = stories });

        Body.Add(Card(Text("Money Transfer", 18), Row(Tile("➤", "Pay Anyone", () => Money("send")), Tile("↓", "Request", () => Money("request")),
            Tile("▦", "Split Bill", Split), Tile("₹", "Balance", () => Go("wallet")))));

        var recent = txs.Select(t => t.From == Api.User ? t.To : t.From).Distinct().Take(8).ToList();
        if (recent.Count > 0)
        {
            var row = new HorizontalStackLayout { Spacing = 12 };
            foreach (var n in recent) row.Add(Tile(n[..1].ToUpper(), n, () => Navigation.PushModalAsync(new PayPage(n, "send")), 31));
            Body.Add(Text("Recent Payments", 18));
            Body.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row });
        }

        var feed = posts.Where(p => !p.IsStory).ToList();
        if (feed.Count == 0) Body.Add(Card(Text("No posts yet. Tap Create, or follow a friend.")));
        foreach (var p in feed)
        {
            var (photo, caption) = Parse(p.Text);
            Body.Add(Line(Avatar(p.Author, 36), Text(p.Author), Text("•••")));
            if (photo != null) Body.Add(new Image { Source = photo, HeightRequest = 360, Aspect = Aspect.AspectFill });
            Body.Add(Row(Small($"♡ {p.Likes}", async () => { await Api.Post($"/api/like/{p.Id}"); await Load(); }),
                Small($"💬 {p.Comments}", () => Comments(p.Id)),
                Small("➤", () => Share.Default.RequestAsync($"{p.Author} on PayX: {caption}")),
                Small("₹ Tip", () => p.Author == Api.User ? Task.CompletedTask : Navigation.PushModalAsync(new PayPage(p.Author, "send")))));
            if (caption != "") Body.Add(Text($"{p.Author}  {caption}"));
        }
    }
    Task Story(Post p)
    {
        var (photo, caption) = Parse(p.Text);
        if (photo == null) return DisplayAlertAsync(p.Author, caption, "Close");
        var page = new ContentPage { BackgroundColor = Colors.Black, Content = new Image { Source = photo } };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await page.Navigation.PopModalAsync();
        page.Content.GestureRecognizers.Add(tap);
        return Navigation.PushModalAsync(page);
    }
    Button Small(string t, Func<Task> f) { var b = Btn(t, f); b.BackgroundColor = Colors.Transparent; b.TextColor = Colors.Black; b.Padding = 4; return b; }
    async Task Comments(int id)
    {
        var list = await Api.Get<List<Comment>>($"/api/comments/{id}");
        var t = await Ask(string.Join("\n", list.Select(c => $"{c.Author}: {c.Text}")) + "\nAdd a comment:");
        if (!string.IsNullOrWhiteSpace(t)) { await Api.Post($"/api/comment/{id}", new { text = t }); await Load(); }
    }
}

public class PayPage : Screen
{
    public PayPage(string to, string kind)
    {
        var typed = "";
        var shown = Text("₹0", 46); shown.HorizontalOptions = LayoutOptions.Center;
        void Set(string v) { typed = v; shown.Text = "₹" + (v == "" ? "0" : v); }
        var face = Avatar(to, 72); face.HorizontalOptions = LayoutOptions.Center;
        Body.Add(Btn("‹ Back", () => Navigation.PopModalAsync()));
        Body.Add(face);
        Body.Add(Text($"{(kind == "send" ? "Paying" : "Requesting from")} {to}", 18));
        Body.Add(shown);
        Body.Add(Row(new[] { "100", "500", "1000" }.Select(v => (View)Btn("₹" + v, () => { Set(v); return Task.CompletedTask; })).ToArray()));
        foreach (var keys in new[] { "123", "456", "789", ".0⌫" })
            Body.Add(Row(keys.Select(k => (View)Btn(k.ToString(), () =>
            {
                if (k == '⌫') Set(typed.Length > 0 ? typed[..^1] : "");
                else if (typed.Length < 8 && (k != '.' || !typed.Contains('.'))) Set(typed + k);
                return Task.CompletedTask;
            })).ToArray()));
        Body.Add(Btn(kind == "send" ? "Proceed to Pay" : "Send Request", async () =>
        {
            if (!decimal.TryParse(typed, System.Globalization.CultureInfo.InvariantCulture, out var amount) || amount <= 0) return;
            if (!await DisplayAlertAsync("Confirm", $"{kind} ₹{amount:N2}: {to}?", "Yes", "Cancel")) return;
            await Api.Post($"/api/{kind}", new { to, amount });
            Remember(to);
            await DisplayAlertAsync("PayX", "Done", "OK");
            await Navigation.PopModalAsync();
        }));
    }
}

public class ChatPage : Screen
{
    readonly VerticalStackLayout list = new() { Spacing = 14 };
    readonly SearchBar search = new() { Placeholder = "Search chats" };
    List<string> names = new();
    public ChatPage() => search.TextChanged += (_, _) => Fill();
    protected override async Task Load()
    {
        var txs = await Api.Get<List<Tx>>("/api/tx");
        names = People.Concat(txs.Select(t => t.From == Api.User ? t.To : t.From)).Distinct().ToList();
        Body.Clear();
        Body.Add(Line(Text(Api.User, 24), Text(""), Btn("✎", async () =>
        {
            var n = (await Ask("Username"))?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(n)) await Open(n);
        })));
        Body.Add(search);
        Body.Add(Text("Messages", 18));
        Body.Add(list);
        Fill();
    }
    void Fill()
    {
        list.Clear();
        foreach (var n in names.Where(n => n.Contains((search.Text ?? "").ToLowerInvariant())))
        {
            var row = Line(Avatar(n, 56), Two(n, "Tap to chat"), Text("📷", 20));
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await Safe(() => Open(n));
            row.GestureRecognizers.Add(tap);
            list.Add(row);
        }
    }
    Task Open(string n) { Remember(n); return Navigation.PushModalAsync(new ChatRoom(n)); }
}

public class ChatRoom : Screen
{
    readonly string peer;
    readonly VerticalStackLayout log = new() { Spacing = 6, Padding = 12 };
    readonly ScrollView scroll;
    readonly Entry box = new() { Placeholder = "Message..." };
    Microsoft.AspNetCore.SignalR.Client.HubConnection? hub;
    public ChatRoom(string to)
    {
        peer = to;
        scroll = new ScrollView { Content = log };
        var top = Line(Btn("‹", () => Navigation.PopModalAsync()), Line(Avatar(to, 38), Text(to, 18), Text("")), Btn("₹ Pay", () => Navigation.PushModalAsync(new PayPage(to, "send"))));
        var bottom = Line(Btn("📷", SendPhoto), box, Btn("➤", async () => { if (!string.IsNullOrWhiteSpace(box.Text)) { await Push(box.Text); box.Text = ""; } }));
        top.Padding = bottom.Padding = 8;
        var page = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        page.Add(top, 0, 0); page.Add(scroll, 0, 1); page.Add(bottom, 0, 2);
        Content = page;
    }
    void Bubble(Msg m)
    {
        var mine = m.From == Api.User;
        var (photo, _) = Parse(m.Text);
        View content = photo != null ? new Image { Source = photo, WidthRequest = 220, HeightRequest = 220, Aspect = Aspect.AspectFit }
            : new Label { Text = m.Text, TextColor = mine ? Colors.White : Colors.Black };
        log.Add(new Border { Padding = 10, Stroke = Colors.Transparent, BackgroundColor = mine ? Purple : Dark, MaximumWidthRequest = 280,
            HorizontalOptions = mine ? LayoutOptions.End : LayoutOptions.Start, StrokeShape = new RoundRectangle { CornerRadius = 18 }, Content = content });
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(150), () => _ = scroll.ScrollToAsync(log, ScrollToPosition.End, false));
    }
    protected override async Task Load()
    {
        if (hub != null) return;
        var old = await Api.Get<List<Msg>>($"/api/chat/{Uri.EscapeDataString(peer)}");
        log.Clear();
        foreach (var m in old) Bubble(m);
        hub = new Microsoft.AspNetCore.SignalR.Client.HubConnectionBuilder()
            .WithUrl(new Uri(Api.Http.BaseAddress!, "/chat"), o => o.AccessTokenProvider = () => Task.FromResult<string?>(Api.Token))
            .Build();
        Microsoft.AspNetCore.SignalR.Client.HubConnectionExtensions.On<Msg>(hub, "message", m => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (m.From == peer || m.To == peer) Bubble(m);
        }));
        await hub.StartAsync();
    }
    async Task Push(string text)
    {
        if (hub == null) throw new Exception("Not connected. Reopen the chat.");
        await Microsoft.AspNetCore.SignalR.Client.HubConnectionExtensions.InvokeAsync(hub, "Send", peer, text);
    }
    async Task SendPhoto()
    {
        var file = await MediaPicker.Default.PickPhotoAsync(new MediaPickerOptions { MaximumWidth = 320, MaximumHeight = 320, CompressionQuality = 35 });
        if (file == null) return;
        using var input = await file.OpenReadAsync();
        var copy = new MemoryStream();
        await input.CopyToAsync(copy);
        if (copy.Length > 22_000) throw new Exception("This photo is too detailed to send. Try another or crop it.");
        await Push("img:" + Convert.ToBase64String(copy.ToArray()));
    }
}

public class CreatePage : Screen
{
    public CreatePage()
    {
        Body.Add(Text("Create", 26));
        Body.Add(Btn("Photo post", () => PhotoPost(false)));
        Body.Add(Btn("Photo story", () => PhotoPost(true)));
        Body.Add(Btn("Text post", () => NewPost(false)));
    }
}

public class ProfilePage : Screen
{
    bool textTab;
    protected override async Task Load()
    {
        var me = await Api.Get<Me>("/api/me");
        var mine = (await Api.Get<List<Post>>("/api/posts")).Where(p => p.Author == Api.User && !p.IsStory).ToList();
        var picture = Preferences.Get("pic_" + Api.User, "");
        Body.Clear();
        Body.Add(Text(me.Name, 24));
        var face = Avatar(me.Name, 90);
        if (File.Exists(picture)) face.Content = new Image { Source = ImageSource.FromFile(picture), Aspect = Aspect.AspectFill };
        Body.Add(Line(face, Row(Stat(mine.Count, "posts"), Stat(mine.Sum(p => p.Likes), "likes"), Stat(People.Count, "contacts")), Text("")));
        Body.Add(Text(Preferences.Get("bio_" + Api.User, "Add your bio")));
        Body.Add(Row(Btn("Edit profile", Edit), Btn("Share profile", () => Share.Default.RequestAsync($"Follow me on PayX: {me.Name}"))));
        Body.Add(Hero("PayX Balance", me.Balance));
        Body.Add(Row(Btn("▦ Photos", () => { textTab = false; return Load(); }), Btn("☰ Text", () => { textTab = true; return Load(); })));
        var grid = new Grid { ColumnSpacing = 2, RowSpacing = 2, ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) } };
        var i = 0;
        foreach (var p in mine)
        {
            var (photo, caption) = Parse(p.Text);
            if (textTab && photo == null) Body.Add(Card(Text(caption)));
            if (textTab || photo == null) continue;
            if (i % 3 == 0) grid.RowDefinitions.Add(new(GridLength.Auto));
            grid.Add(new Image { Source = photo, HeightRequest = 120, Aspect = Aspect.AspectFill }, i % 3, i / 3);
            i++;
        }
        Body.Add(grid);
        Body.Add(Btn("Follow friend", Follow));
        Body.Add(Btn("Log out", () => { Api.Token = ""; Application.Current!.Windows[0].Page = new LoginPage(); return Task.CompletedTask; }));
    }
    static VerticalStackLayout Stat(int n, string label) => Two(n.ToString(), label);
    async Task Edit()
    {
        var choice = await DisplayActionSheetAsync("Edit profile", "Cancel", null, "Change photo", "Change bio");
        if (choice == "Change bio")
        {
            var bio = await Ask("Your bio");
            if (bio != null) Preferences.Set("bio_" + Api.User, bio);
        }
        if (choice == "Change photo" && await MediaPicker.Default.PickPhotoAsync(new MediaPickerOptions { MaximumWidth = 400, MaximumHeight = 400 }) is { } file)
        {
            var path = System.IO.Path.Combine(FileSystem.AppDataDirectory, $"pic_{Api.User}_{DateTime.Now.Ticks}.jpg");
            using (var input = await file.OpenReadAsync())
            using (var output = File.Create(path)) await input.CopyToAsync(output);
            Preferences.Set("pic_" + Api.User, path);
        }
        await Load();
    }
}

public class Chart(List<float> v) : IDrawable
{
    public void Draw(ICanvas c, RectF r)
    {
        float min = v.Min(), range = Math.Max(v.Max() - min, 1), step = (r.Width - 16) / Math.Max(v.Count - 1, 1);
        PointF At(int i) => new(8 + i * step, r.Height - 8 - (v[i] - min) / range * (r.Height - 16));
        c.StrokeColor = c.FillColor = Color.FromArgb("#FF2D78");
        c.StrokeSize = 3;
        for (int i = 0; i < v.Count; i++)
        {
            if (i > 0) c.DrawLine(At(i - 1), At(i));
            c.FillCircle(At(i), 4);
        }
    }
}

public class WalletPage : Screen
{
    protected override async Task Load()
    {
        var me = await Api.Get<Me>("/api/me");
        var txs = await Api.Get<List<Tx>>("/api/tx");
        var history = new List<float> { (float)me.Balance };
        var running = me.Balance;
        foreach (var t in txs.Where(t => t.Status == "Paid").Take(10))
        {
            running += t.From == Api.User ? t.Amount : -t.Amount;
            history.Insert(0, (float)running);
        }
        Body.Clear();
        Body.Add(Text("My Wallet", 24));
        Body.Add(Hero("Total Balance", me.Balance));
        Body.Add(new GraphicsView { Drawable = new Chart(history), HeightRequest = 90 });
        Body.Add(Text("Quick Actions", 20));
        Body.Add(Row(Tile("➤", "Send", () => Money("send")), Tile("↓", "Request", () => Money("request")),
            Tile("▦", "Split Bill", Split), Tile("👥", "Follow", Follow)));
        Body.Add(Text("Recent Transactions", 20));
        foreach (var t in txs)
        {
            var outgoing = t.From == Api.User;
            var other = outgoing ? t.To : t.From;
            var asked = t.Status == "Requested";
            var amount = Text($"{(outgoing ? "-" : "+")} ₹{t.Amount:N2}", 16);
            amount.TextColor = asked ? Colors.Orange : outgoing ? Pink : Green;
            var item = Card(Line(Avatar(other), Two(other, asked ? "Requested" : outgoing ? "Sent money" : "Received money"), amount));
            if (outgoing && asked)
                ((VerticalStackLayout)item.Content!).Add(Btn("Pay request", async () =>
                {
                    if (!await DisplayAlertAsync("Confirm", $"Pay ₹{t.Amount:N2} to {t.To}?", "Pay", "Cancel")) return;
                    await Api.Post($"/api/pay/{t.Id}");
                    await Load();
                }));
            Body.Add(item);
        }
    }
}
