global using Microsoft.AspNetCore.Authorization;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.EntityFrameworkCore;
global using System.ComponentModel.DataAnnotations;
global using PawCare;
global using PawCare.Models;

using PawCare.Extensions;
using PawCare.Services;
using Stripe;

var builder = WebApplication.CreateBuilder(args);

// Loads PawCare/Secret.env (Smtp__Host=... becomes Smtp:Host)
// Added after the default sources, so it overrides appsettings.
builder.Configuration.AddSecretsEnv(builder.Environment.ContentRootPath);

StripeConfiguration.ApiKey = builder.Configuration["Stripe:SecretKey"];  //will change to the real secret key later

// Validate anti-forgery tokens on every POST.
builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

// LocalDB file inside App_Data (connection string is in appsettings.json)
var dataDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(dataDirectory);
builder.Services.AddSqlServer<Database>(
    builder.Configuration.GetConnectionString("Database")!.Replace("|DataDirectory|", dataDirectory));

builder.Services.AddSingleton<IEmailService, SmtpEmailService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<Helper>();

// Cookie login. The only customisation: when a signed-out visitor hits a protected page, they are
// sent to the login page with returnUrl, so Login POST (which checks Url.IsLocalUrl) brings them back.
builder.Services.AddAuthentication().AddCookie(o =>
{
    o.Events.OnRedirectToLogin = ctx =>
    {
        // Ajax calls (e.g. the booking time slots) get a plain 401 instead of a login page.
        if (ctx.Request.Headers["X-Requested-With"] == "XMLHttpRequest")
        {
            ctx.Response.StatusCode = 401;
            return Task.CompletedTask;
        }

        var back = ctx.Request.PathBase + ctx.Request.Path + ctx.Request.QueryString;

        // A POST cannot be replayed after login, so send them back to the page they came from instead.
        if (!HttpMethods.IsGet(ctx.Request.Method))
        {
            back = "/";
            if (Uri.TryCreate(ctx.Request.Headers.Referer.ToString(), UriKind.Absolute, out var r)
                && r.Host == ctx.Request.Host.Host)
                back = r.PathAndQuery;
        }

        ctx.Response.Redirect(ctx.Options.LoginPath + "?returnUrl=" + Uri.EscapeDataString(back));
        return Task.CompletedTask;
    };
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddSession();   // shopping cart (CartController and _Layout)

var app = builder.Build();
app.EnsureDatabaseCreated();
app.UseHttpsRedirection();

// Can add bundling/ minimisation here
app.UseStaticFiles();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();
app.MapDefaultControllerRoute();
app.Run();