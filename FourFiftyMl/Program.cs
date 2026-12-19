using System.Threading.RateLimiting;
using FourFiftyMl.Data;
using FourFiftyMl.Hubs;
using FourFiftyMl.Models;
using FourFiftyMl.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ---------- Database (Sqlite by default, SqlServer by setting "DatabaseProvider") ----------
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(config.GetConnectionString("SqlServer")));

// ---------- Identity: donors sign in with their mobile number ----------
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
    {
        o.User.RequireUniqueEmail = false;
        o.User.AllowedUserNameCharacters = "0123456789";
        o.Password.RequiredLength = 6;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireLowercase = false;
        o.Lockout.MaxFailedAccessAttempts = 6;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/AccessDenied";
    o.ExpireTimeSpan = TimeSpan.FromDays(30);
    o.SlidingExpiration = true;
});

// ---------- App services ----------
builder.Services.Configure<DonationRulesOptions>(config.GetSection("DonationRules"));
builder.Services.Configure<AlertingOptions>(config.GetSection("Alerting"));
builder.Services.Configure<SmsOptions>(config.GetSection("Sms"));
builder.Services.AddScoped<EligibilityService>();
builder.Services.AddScoped<ActivityService>();
builder.Services.AddHttpClient();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<I18n>();
builder.Services.AddScoped<PushService>();
builder.Services.AddScoped<MatchingService>();
builder.Services.AddScoped<RequestWorkflow>();
builder.Services.AddScoped<LookupService>();
builder.Services.AddHttpClient("sms", c => c.Timeout = TimeSpan.FromSeconds(15));
if (string.Equals(config["Sms:Provider"], "Http", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddScoped<ISmsSender, HttpSmsSender>();
else
    builder.Services.AddScoped<ISmsSender, LogOnlySmsSender>();
builder.Services.AddSingleton<EscalationService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<EscalationService>());
builder.Services.AddSignalR();

// Anyone can post a blood request, so limit posts per IP address to stop spam.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("post-request", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromHours(1) }));
});

builder.Services.AddControllersWithViews();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await DbSeeder.SeedAsync(scope.ServiceProvider, config);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute("areas", "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");
app.MapControllerRoute("track", "r/{code}", new { controller = "Requests", action = "Track" });
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.MapHub<NotificationHub>("/hubs/notifications");

app.Run();
