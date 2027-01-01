using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NexScholar.Web.Data;
using NexScholar.Web.Jobs;
using NexScholar.Web.Services;

var builder = WebApplication.CreateBuilder(args);
// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<EventService>();
builder.Services.TryAddScoped<IEventRefundHook, NullEventRefundHook>();
// Module 3: booking a seat and the paid queue
builder.Services.AddScoped<QueueService>();
builder.Services.AddScoped<SeatHoldService>();
builder.Services.AddScoped<RegistrationService>();

// Refunds only write to the log for now. Module 5 swaps in the real refund service here.
builder.Services.AddScoped<IRefundService, RefundServiceStub>();

// While testing (UseFake is true), payments go to our own test page.
// Once Module 4 is ready, set UseFake to false to use the real payment gateway.
if (builder.Configuration.GetValue<bool>("PaymentGateway:UseFake"))
{
    builder.Services.AddScoped<IPaymentGatewayClient, FakePaymentGatewayClient>();
}
else
{
    builder.Services.AddHttpClient<IPaymentGatewayClient, PaymentGatewayClient>(client =>
    {
        client.BaseAddress = new Uri(builder.Configuration["PaymentGateway:BaseUrl"]!);
        client.Timeout = TimeSpan.FromSeconds(10); // give up if the gateway takes longer than 10 seconds
    });
}

// Three jobs that run by themselves every 30 seconds:
// end unpaid holds, move the queue forward, and close registration at the deadline.
builder.Services.AddHostedService<SeatHoldExpiryJob>();
builder.Services.AddHostedService<QueueAdvanceJob>();
builder.Services.AddHostedService<RegistrationCloseJob>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(2);
    });

var app = builder.Build();
// Configure HTTP req
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

await DbInitializer.SeedAsync(app.Services);//seed database
await Module6SeedData.SeedAsync(app.Services);
await Module2SeedData.SeedAsync(app.Services);


app.Run();