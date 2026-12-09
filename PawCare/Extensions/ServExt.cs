using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.StaticFiles;
using PawCare.Services;
using Stripe;

namespace PawCare.Extensions;

public static class ServExt
{
    public static IServiceCollection AddPawCare(this IServiceCollection services, IConfiguration config, IWebHostEnvironment env)
    {
        StripeConfiguration.ApiKey = config["Stripe:SecretKey"];

        // LocalDB file inside App_Data (connection string is in appsettings.json)
        var dir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dir);
        services.AddSqlServer<Database>(config.GetConnectionString("Database")!.Replace("|DataDirectory|", dir));

        // Validate anti-forgery tokens on every POST.
        services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

        services.AddAuthentication().AddCookie(o => o.Events.OnRedirectToLogin = RedirectToLogin);

        services.AddHttpContextAccessor();
        services.AddSession();   // shopping cart
        services.AddScoped<Helper>();
        services.AddScoped<PaymentService>();
        services.AddScoped<OrderService>();
        services.AddSingleton<IEmailService, SmtpEmailService>();
        services.AddHostedService<ExpiredHoldsService>();

        return services;
    }

    public static WebApplication UsePawCare(this WebApplication app)
    {
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Database>();
            db.Database.Migrate();
            db.SeedCatalogue();         // sample products, only on an empty table
        }

        app.UseHttpsRedirection();

        // .glb needs a model/... content type, otherwise the 3D viewer gets a 404
        var types = new FileExtensionContentTypeProvider();
        types.Mappings[".glb"] = "model/gltf-binary";
        types.Mappings[".gltf"] = "model/gltf+json";
        app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = types });

        app.UseSession();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapDefaultControllerRoute();
        return app;
    }

    // Signed-out visitors hitting a protected page go to login with returnUrl.
    private static Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> ctx)
    {
        // Ajax calls (e.g. booking time slots) get a plain 401 instead of a login page.
        if (ctx.Request.Headers["X-Requested-With"] == "XMLHttpRequest")
        {
            ctx.Response.StatusCode = 401;
            return Task.CompletedTask;
        }

        var back = ctx.Request.PathBase + ctx.Request.Path + ctx.Request.QueryString;

        // A POST cannot be replayed after login, so go back to the page they came from.
        if (!HttpMethods.IsGet(ctx.Request.Method))
        {
            back = "/";
            if (Uri.TryCreate(ctx.Request.Headers.Referer.ToString(), UriKind.Absolute, out var r)
                && r.Host == ctx.Request.Host.Host)
                back = r.PathAndQuery;
        }

        ctx.Response.Redirect(ctx.Options.LoginPath + "?returnUrl=" + Uri.EscapeDataString(back));
        return Task.CompletedTask;
    }
}