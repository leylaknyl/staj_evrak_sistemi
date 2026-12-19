
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Services;
using StajEvrakSistemi.Services.Ocr;
using StajEvrakSistemi.Services.GoogleForm;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddScoped<Ek16DogrulamaServisi>();

// OCR: hangi servisin kullanılacağı appsettings'teki "Ocr:Saglayici" ayarından gelir.
// Anahtarımız yokken varsayılan "Sahte"; gerçek servis için "Azure" yazılır.
if (builder.Configuration["Ocr:Saglayici"] == "Azure")
{
    builder.Services.AddHttpClient<IOcrServisi, AzureOcrServisi>();
}
else
{
    builder.Services.AddScoped<IOcrServisi, SahteOcrServisi>();
}

builder.Services.AddSingleton<OcrIslemKuyrugu>();
builder.Services.AddHostedService<OcrArkaPlanServisi>();

// Google Form adresini kontrol eden servis (şartname 4.6).
// AddHttpClient: HttpClient'ı doğru yönetir; zaman aşımı ve başlıkları burada bir kez ayarlıyoruz.
builder.Services.AddHttpClient<GoogleFormUrlDogrulayici>(istemci =>
{
    istemci.Timeout = TimeSpan.FromSeconds(10);
    istemci.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36");
    istemci.DefaultRequestHeaders.AcceptLanguage.ParseAdd("tr-TR,tr;q=0.9");
});

// Tamamlandı olunca bilgileri Google Form'a gönderen servisler (şartname 4.6).
// GoogleFormGonderici: form sayfasını okuyup yanıtı POST eder (HttpClient ister).
builder.Services.AddHttpClient<GoogleFormGonderici>(istemci =>
{
    istemci.Timeout = TimeSpan.FromSeconds(15);
    istemci.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36");
    istemci.DefaultRequestHeaders.AcceptLanguage.ParseAdd("tr-TR,tr;q=0.9");
});
// GoogleFormAktarimServisi: veritabanı + OCR sonucunu toplayıp göndericiye verir. Scoped: her istekte yeni.
builder.Services.AddScoped<GoogleFormAktarimServisi>();
// BasvuruBilgiToplayici: OCR alanları + öğrenci kaydından bilgileri toplar (Google Form ve Ek-17 ortak kullanır).
builder.Services.AddScoped<BasvuruBilgiToplayici>();

var authDbPath = Path.Combine(
    builder.Environment.ContentRootPath, "auth.db");

builder.Services.AddDbContext<AuthDbContext>(options =>
    options.UseSqlite($"Data Source={authDbPath}"));


var stajDbPath = Path.Combine(
    builder.Environment.ContentRootPath, "staj.db");

builder.Services.AddDbContext<StajDbContext>(options =>
    options.UseSqlite($"Data Source={stajDbPath}"));



builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;

    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;

    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan =
        TimeSpan.FromMinutes(15);
    options.Lockout.AllowedForNewUsers = true;
})
.AddEntityFrameworkStores<AuthDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();

    await AuthSeed.InitializeAsync(
        scope.ServiceProvider,
        app.Configuration);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
