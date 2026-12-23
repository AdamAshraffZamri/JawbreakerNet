using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;
using NexScholar.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<NexScholarOptions>(builder.Configuration.GetSection("NexScholar"));

// In-memory data (replace with a DbContext later) and module services.
builder.Services.AddSingleton<MockDataStore>();
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<DemoSeeder>();
builder.Services.AddSingleton<NotificationService>();   // M1
builder.Services.AddSingleton<AccountService>();        // M1
builder.Services.AddSingleton<SeatService>();           // M3 core rules
builder.Services.AddSingleton<EventService>();          // M2
builder.Services.AddSingleton<BookingService>();        // M3
builder.Services.AddSingleton<MockGatewayService>();    // M4
builder.Services.AddSingleton<WebhookService>();        // M5
builder.Services.AddSingleton<RefundService>();         // M5
builder.Services.AddSingleton<ReportService>();         // M5
builder.Services.AddSingleton<EngagementService>();     // M6
builder.Services.AddSingleton<SweepService>();
builder.Services.AddSingleton<DemoService>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.AccessDeniedPath = "/Account/AccessDenied";
        o.SlidingExpiration = true;
        // A deactivated account (or one whose role changed) loses its session on the next request.
        o.Events.OnValidatePrincipal = ctx =>
        {
            var store = ctx.HttpContext.RequestServices.GetRequiredService<MockDataStore>();
            var id = ctx.Principal!.UserId();
            User? user;
            lock (store.Gate) user = store.User(id);
            if (user == null || user.Status != UserStatus.Active || !ctx.Principal!.IsInRole(store.RoleOf(user)))
            {
                ctx.RejectPrincipal();
                return ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddScoped<SweepFilter>();
builder.Services.AddControllersWithViews(o => o.Filters.AddService<SweepFilter>());

var app = builder.Build();

app.Services.GetRequiredService<DemoSeeder>().Seed();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/Status/{0}");
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
