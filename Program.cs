using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;
using student_portal_api_cs.Services.BusinessCentral;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddMemoryCache(); // used to remember the nationality/county lists for an hour

// Read the "BusinessCentral" section of appsettings.json (and your user-secrets) into a
// BcOptions object. ValidateOnStart stops the app at start-up, with a clear message, if a
// setting is missing, instead of failing later in the middle of a request.
builder.Services
    .AddOptions<BcOptions>()
    .Bind(builder.Configuration.GetSection(BcOptions.SectionName))
    .ValidateDataAnnotations()
    .Validate(
        o => Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https",
        "BusinessCentral:BaseUrl must be a real address such as http://xxx.xxx.xxx.xxx:6047 (not a placeholder).")
    .ValidateOnStart();

// BcClient is the class that talks to Business Central. AddHttpClient gives it a managed
// HttpClient that already carries the Basic Auth header, so no controller ever sees the password.
builder.Services.AddHttpClient<BcClient>((services, http) =>
{
    var options = services.GetRequiredService<IOptions<BcOptions>>().Value;
    http.Timeout = TimeSpan.FromSeconds(60);
    var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.User}:{options.Password}"));
    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
});

var app = builder.Build();

// ---- The request pipeline: every request passes through these steps, in this order ----

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection(); // while developing on http://localhost this is switched off
}

app.UseRouting();
app.UseAuthorization();

app.UseStaticFiles();

// URL pattern: /Controller/Action/optional-id. With no URL at all we open Students > Index.
app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Students}/{action=Index}/{id?}");

app.Run();