using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

var b = WebApplication.CreateBuilder(args);
b.Services.AddDbContext<Db>(o => o.UseSqlServer(b.Configuration.GetConnectionString("Db")));
b.Services.AddSignalR();
var app = b.Build();
using (var s = app.Services.CreateScope()) s.ServiceProvider.GetRequiredService<Db>().Database.EnsureCreated();
var hasher = new PasswordHasher<User>();
string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
static User U(HttpContext c) => (User)c.Items["me"]!;

app.MapPost("/register", async (Login x, Db db) =>
{
    var name = x.Name.Trim().ToLowerInvariant();
    if (name.Length is < 3 or > 30 || !name.All(char.IsLetterOrDigit) || x.Password.Length < 8 || await db.Users.AnyAsync(u => u.Name == name))
        return Results.BadRequest();
    var user = new User { Name = name, Balance = 1000, Token = NewToken() };   // demo money
    user.Hash = hasher.HashPassword(user, x.Password);
    db.Add(user); await db.SaveChangesAsync();
    return Results.Ok(new { user.Token });
});
app.MapPost("/login", async (Login x, Db db) =>
{
    var user = await db.Users.FindAsync(x.Name.Trim().ToLowerInvariant());
    if (user == null || hasher.VerifyHashedPassword(user, user.Hash, x.Password) == PasswordVerificationResult.Failed)
        return Results.Unauthorized();
    user.Token = NewToken(); await db.SaveChangesAsync();
    return Results.Ok(new { user.Token });
});

var api = app.MapGroup("/api");
api.AddEndpointFilter(async (ctx, next) =>
{
    var c = ctx.HttpContext;
    var me = await Auth.Find(c, c.RequestServices.GetRequiredService<Db>());
    if (me == null) return Results.Unauthorized();
    c.Items["me"] = me;
    return await next(ctx);
});
api.MapGet("/me", (HttpContext c) => new { U(c).Name, U(c).Balance });
api.MapGet("/tx", (HttpContext c, Db db) => { var n = U(c).Name; return db.Txs.Where(t => t.From == n || t.To == n).OrderByDescending(t => t.Id).Take(50).ToListAsync(); });

static async Task<bool> Move(Db db, string from, string to, decimal amt) =>
    await db.Users.Where(u => u.Name == from && u.Balance >= amt).ExecuteUpdateAsync(s => s.SetProperty(u => u.Balance, u => u.Balance - amt)) == 1 &&
    await db.Users.Where(u => u.Name == to).ExecuteUpdateAsync(s => s.SetProperty(u => u.Balance, u => u.Balance + amt)) == 1;
static async Task<bool> Valid(Db db, string me, Pay p) =>
    p.Amount > 0 && p.Amount <= 100000 && decimal.Round(p.Amount, 2) == p.Amount && p.To != me && await db.Users.AnyAsync(u => u.Name == p.To);

api.MapPost("/send", async (Pay p, HttpContext c, Db db) =>
{
    var me = U(c).Name;
    if (!await Valid(db, me, p)) return Results.BadRequest();
    await using var t = await db.Database.BeginTransactionAsync();
    if (!await Move(db, me, p.To, p.Amount)) return Results.BadRequest();
    db.Add(new Tx { From = me, To = p.To, Amount = p.Amount, Status = "Paid" });
    await db.SaveChangesAsync(); await t.CommitAsync();
    return Results.Ok();
});
api.MapPost("/request", async (Pay p, HttpContext c, Db db) =>
{
    var me = U(c).Name;
    if (!await Valid(db, me, p)) return Results.BadRequest();
    db.Add(new Tx { From = p.To, To = me, Amount = p.Amount, Status = "Requested" });
    await db.SaveChangesAsync(); return Results.Ok();
});
api.MapPost("/pay/{id:int}", async (int id, HttpContext c, Db db) =>
{
    var me = U(c).Name;
    await using var t = await db.Database.BeginTransactionAsync();
    if (await db.Txs.Where(x => x.Id == id && x.From == me && x.Status == "Requested")
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Paid")) != 1) return Results.BadRequest();
    var tx = await db.Txs.AsNoTracking().FirstAsync(x => x.Id == id);
    if (!await Move(db, me, tx.To, tx.Amount)) return Results.BadRequest();
    await t.CommitAsync(); return Results.Ok();
});

api.MapGet("/posts", (HttpContext c, Db db) =>
{
    var me = U(c).Name; var day = DateTime.UtcNow.AddDays(-1);
    return db.Posts.Where(p => (p.Author == me || db.Follows.Any(f => f.User == me && f.Target == p.Author)) && (!p.IsStory || p.At > day))
        .OrderByDescending(p => p.Id).Take(50)
        .Select(p => new { p.Id, p.Author, p.Text, p.IsStory, Likes = db.Likes.Count(l => l.PostId == p.Id), Comments = db.Comments.Count(x => x.PostId == p.Id) })
        .ToListAsync();
});
api.MapPost("/posts", async (NewPost p, HttpContext c, Db db) =>
{
    db.Add(new Post { Author = U(c).Name, Text = p.Text, IsStory = p.IsStory, At = DateTime.UtcNow });
    await db.SaveChangesAsync();
});
api.MapPost("/like/{id:int}", async (int id, HttpContext c, Db db) =>
{
    var like = await db.Likes.FindAsync(id, U(c).Name);
    if (like == null) db.Add(new Like { PostId = id, User = U(c).Name }); else db.Remove(like);
    await db.SaveChangesAsync();
});
api.MapGet("/comments/{id:int}", (int id, Db db) => db.Comments.Where(x => x.PostId == id).OrderBy(x => x.Id).ToListAsync());
api.MapPost("/comment/{id:int}", async (int id, NewText x, HttpContext c, Db db) =>
{
    db.Add(new Comment { PostId = id, Author = U(c).Name, Text = x.Text });
    await db.SaveChangesAsync();
});
api.MapPost("/follow/{name}", async (string name, HttpContext c, Db db) =>
{
    var me = U(c).Name; name = name.ToLowerInvariant();
    if (!await db.Users.AnyAsync(u => u.Name == name)) return Results.NotFound();
    if (await db.Follows.FindAsync(me, name) == null) { db.Add(new Follow { User = me, Target = name }); await db.SaveChangesAsync(); }
    return Results.Ok();
});
api.MapGet("/chat/{name}", (string name, HttpContext c, Db db) =>
{
    var me = U(c).Name;
    return db.Messages.Where(m => (m.From == me && m.To == name) || (m.From == name && m.To == me)).OrderBy(m => m.Id).ToListAsync();
});
app.MapHub<ChatHub>("/chat");
app.Run();

static class Auth
{
    public static async Task<User?> Find(HttpContext c, Db db)
    {
        var t = c.Request.Headers.Authorization.ToString().Replace("Bearer ", "");
        if (t == "") t = c.Request.Query["access_token"].ToString();
        return t == "" ? null : await db.Users.FirstOrDefaultAsync(u => u.Token == t);
    }
}
class ChatHub(Db db) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var me = await Auth.Find(Context.GetHttpContext()!, db);
        if (me == null) { Context.Abort(); return; }
        Context.Items["name"] = me.Name;
        await Groups.AddToGroupAsync(Context.ConnectionId, me.Name);
    }
    public async Task Send(string to, string text)
    {
        if (Context.Items["name"] is not string me || !await db.Users.AnyAsync(u => u.Name == to)) return;
        var m = new Message { From = me, To = to, Text = text };
        db.Add(m); await db.SaveChangesAsync();
        await Clients.Groups(me, to).SendAsync("message", m);
    }
}
record Login(string Name, string Password);
record Pay(string To, decimal Amount);
record NewPost(string Text, bool IsStory);
record NewText(string Text);
class User { [System.ComponentModel.DataAnnotations.Key] public string Name { get; set; } = ""; public string Hash { get; set; } = ""; public string Token { get; set; } = ""; public decimal Balance { get; set; } }
class Tx { public int Id { get; set; } public string From { get; set; } = ""; public string To { get; set; } = ""; public decimal Amount { get; set; } public string Status { get; set; } = ""; }
class Post { public int Id { get; set; } public string Author { get; set; } = ""; public string Text { get; set; } = ""; public bool IsStory { get; set; } public DateTime At { get; set; } }
class Comment { public int Id { get; set; } public int PostId { get; set; } public string Author { get; set; } = ""; public string Text { get; set; } = ""; }
class Like { public int PostId { get; set; } public string User { get; set; } = ""; }
class Follow { public string User { get; set; } = ""; public string Target { get; set; } = ""; }
class Message { public int Id { get; set; } public string From { get; set; } = ""; public string To { get; set; } = ""; public string Text { get; set; } = ""; }
class Db(DbContextOptions<Db> o) : DbContext(o)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Tx> Txs => Set<Tx>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Like> Likes => Set<Like>();
    public DbSet<Follow> Follows => Set<Follow>();
    public DbSet<Message> Messages => Set<Message>();
    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<User>().Property(u => u.Balance).HasPrecision(18, 2);
        m.Entity<Tx>().Property(t => t.Amount).HasPrecision(18, 2);
        m.Entity<Like>().HasKey(l => new { l.PostId, l.User });
        m.Entity<Follow>().HasKey(f => new { f.User, f.Target });
    }
}
