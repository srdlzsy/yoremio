using Application.DTOs;
using Application.Interfaces;
using Domain.Constants;
using Domain.Entities;
using Domain.Interfaces;
using Domain.Models;
using Infrastructure;
using Infrastructure.Persistence;
using Infrastructure.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class PostgresIntegrationTests
{
    private const string Password = "Integration123!";

    public static async Task RunAsync()
    {
        // This runner creates and drops only its own uniquely named database. It never loads .env.local.
        var server = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("YOREMIO_TEST_POSTGRES")
            ?? "Host=127.0.0.1;Port=55439;Username=postgres") { Database = "postgres" };
        var database = "yoremio_test_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(server.ConnectionString);
        await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin).ExecuteNonQueryAsync();
        var connection = new NpgsqlConnectionStringBuilder(server.ConnectionString) { Database = database }.ConnectionString;
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
            builder.Logging.ClearProviders();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connection, ["Cloudinary:Enabled"] = "false",
                ["Verification:RequireConfirmedEmailForSellerLogin"] = "true"
            });
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddSignalR();
            builder.Services.AddInfrastructure(builder.Configuration);
            var mail = new CapturingEmail();
            builder.Services.AddSingleton<IEmailSend>(mail);
            await using var app = builder.Build();

            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<YoremioContext>();
                await CheckLegacyUpgradeAsync(db, scope.ServiceProvider);
                Check(!db.Database.HasPendingModelChanges(), "Migration model uyumu");
                var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                foreach (var role in new[] { ApplicationRoles.Admin, ApplicationRoles.Alici, ApplicationRoles.Satici })
                    Check((await roles.CreateAsync(new IdentityRole(role))).Succeeded, "Rol olusturma");
                await SeedUserAsync(scope.ServiceProvider, "buyer", false);
                await SeedUserAsync(scope.ServiceProvider, "buyer2", false);
                await SeedUserAsync(scope.ServiceProvider, "seller", true);
                await SeedUserAsync(scope.ServiceProvider, "seller2", true);
                var category = new Kategori { Adi = "Integration" };
                db.Kategoriler.Add(category);
                await db.SaveChangesAsync();
                db.Urunler.Add(new Urun { Adi = "Göğermiş Köy Peyniri", Aciklama = "Çiftlik ürünü", SaticiId = "seller", KategoriId = category.Id, Fiyat = 100, StokMiktari = 10 });
                await db.SaveChangesAsync();
            }

            await WithScopeAsync(app, async sp =>
            {
                var service = sp.GetRequiredService<ITalepService>();
                var demand = await service.AcikTalepOlusturAsync("buyer", new AcikTalepOlusturDto
                    { ArananUrunAdi = "Peynir", TeslimatSehir = "Bursa", Miktar = 2 });
                var first = await service.TeklifVerAsync(demand.Id, "seller", new TalepTeklifOlusturDto { BirimFiyat = 90, Mesaj = "Birinci" });
                await service.TeklifVerAsync(demand.Id, "seller2", new TalepTeklifOlusturDto { BirimFiyat = 95, Mesaj = "Ikinci" });
                await WithScopeAsync(app, async fresh =>
                {
                    var accepted = await fresh.GetRequiredService<ITalepService>().TeklifKabulEtAsync(first.Id, "buyer");
                    Check(accepted.Teklifler.Count(t => t.Durum == TalepTeklifDurumlari.Kabul) == 1 &&
                        accepted.Teklifler.Count(t => t.Durum == TalepTeklifDurumlari.Red) == 1, "Yeni DbContext ile coklu teklif kabulu");
                });
            });

            await WithScopeAsync(app, async sp =>
            {
                var db = sp.GetRequiredService<YoremioContext>();
                var product = await db.Urunler.FirstAsync();
                db.Puanlar.Add(new Puan { UrunId = product.Id, KullaniciId = "buyer", PuanDegeri = 4 });
                db.Yorumlar.Add(new Yorum { UrunId = product.Id, YorumYapanKullaniciId = "buyer", Icerik = "Guzel", AktifMi = true });
                await db.SaveChangesAsync();
                var cards = await sp.GetRequiredService<IUrunService>().GetAllUrunlerAsync(new UrunQuery { Q = "gogermis koy peyniri" });
                Check(cards.TotalCount == 1 && cards.Items.Single().ToplamPuan == 1 && cards.Items.Single().ToplamYorum == 1,
                    "Turkce arama ve SQL kart ozetleri");
                var catalog = sp.GetRequiredService<IUrunService>();
                var details = await catalog.GetUrunByIdAsync(product.Id);
                Check(details?.Yorumlar.Single().KullaniciAdi == "Yöremio üyesi" &&
                    details.Puanlar.Single().KullaniciAdi == "Yöremio üyesi" &&
                    new ApplicationUser { UserName = "yerel_alici" }.PublicName() == "yerel_alici",
                    "Herkese açık yorum ve puanlarda e-posta adresi yerine takma ad döner");
                Check((await catalog.GetActiveOriginsAsync()).Single() == new AppOriginDto("Bursa", 1),
                    "Üretim şehri belirtilmezse mağaza şehri kullanılır");
                product.UretimSehir = " İZMİR ";
                await db.SaveChangesAsync();
                Check((await catalog.GetActiveOriginsAsync()).Single() == new AppOriginDto("İZMİR", 1) &&
                    (await catalog.GetAllUrunlerAsync(new UrunQuery { UretimSehir = "İzmir" })).Items.Single().UretimSehir == "İZMİR" &&
                    (await catalog.GetAllUrunlerAsync(new UrunQuery { UretimSehir = "Bursa" })).TotalCount == 0,
                    "Yöre seçimi üretim yerini esas alır");
                Urun Related(string name, int stock, bool active = true) => new()
                {
                    Adi = name, Aciklama = "Test", SaticiId = product.SaticiId, KategoriId = product.KategoriId,
                    StokMiktari = stock, Fiyat = 50, AktifMi = active
                };
                var others = new[] { Related("Taze", 1), Related("Tükendi", 0), Related("Gizli", 2, false) };
                db.Urunler.AddRange(others);
                await db.SaveChangesAsync();
                var showcase = await catalog.GetVitrinAsync(product.Id, default);
                Check(showcase != null && showcase.Urun.ToplamYorum == 1 && showcase.Urun.ToplamPuan == 1 &&
                    showcase.Urun.Yorumlar.Count == 0 && showcase.Urun.Puanlar.Count == 0 &&
                    showcase.BenzerUrunler.Single().Id == others[0].Id, "Vitrin yalnızca özetleri ve stoktaki görünür alternatifleri içerir");
                db.Urunler.RemoveRange(others);
                await db.SaveChangesAsync();
                await sp.GetRequiredService<IAdminService>().SetUrunDurumAsync(product.Id, new AdminDurumGuncelleDto { AktifMi = false });
                Check(await catalog.GetVitrinAsync(product.Id, default) == null, "Kapalı ürün vitrinde gizlenir");
                Check((await catalog.GetActiveOriginsAsync()).Count == 0, "Yayından kaldırılan ürünün yöresi gizlenir");
                Check(await sp.GetRequiredService<IUrunService>().GetUrunByIdAsync(product.Id) == null, "Pasif urun detayinin gizlenmesi");
                Check((await sp.GetRequiredService<IUrunService>().GetAllUrunlerAsync(new UrunQuery { SadeceAktif = false })).TotalCount == 0,
                    "Public filtreyle moderasyonun asilmamasi");
                await ThrowsAsync<UnauthorizedAccessException>(() => sp.GetRequiredService<IUrunService>().UrunDurumuGuncelleAsync(product.Id, "seller", true));
                await sp.GetRequiredService<IAdminService>().SetUrunDurumAsync(product.Id, new AdminDurumGuncelleDto { AktifMi = true });
            });

            await WithScopeAsync(app, async sp =>
            {
                var db = sp.GetRequiredService<YoremioContext>();
                var product = await db.Urunler.FirstAsync();
                var groups = sp.GetRequiredService<IOrtakAlimService>();
                await ThrowsAsync<ArgumentException>(() => groups.OlusturAsync("seller2", new[] { ApplicationRoles.Satici }, GroupDto(product.Id)));
                var group = await groups.OlusturAsync("seller", new[] { ApplicationRoles.Satici }, GroupDto(product.Id));
                await groups.KatilAsync(group.Id, "buyer");
                await groups.KatilAsync(group.Id, "buyer2");
                await groups.DurumGuncelleAsync(group.Id, "seller", OrtakAlimDurumlari.TeslimEdildi);
                await ThrowsAsync<ArgumentException>(() => groups.DurumGuncelleAsync(group.Id, "seller", OrtakAlimDurumlari.Acik));
                Check(true, "Ortak alim sahipligi ve durum gecisleri");
            });

            await WithScopeAsync(app, async sp =>
            {
                var support = sp.GetRequiredService<IDestekService>();
                await support.OlusturAsync("buyer", new DestekTalepDto { Konu = "Test destek", Mesaj = "Mesajin tamami saklanmali" });
                Check((await support.ListeleAsync("buyer", null, 1, 20)).Items.Single().Mesaj == "Mesajin tamami saklanmali", "Destek mesajinin kaliciligi");
                Check((await support.ListeleAsync("buyer2", null, 1, 20)).TotalCount == 0, "Destek kullanici izolasyonu");
                var accounts = sp.GetRequiredService<IAccountService>();
                await accounts.ForgotPasswordAsync(new ForgotPasswordDto { Email = "buyer@yoremio.test" });
                var code = Regex.Match(mail.Body, "<strong>([0-9]{6})</strong>").Groups[1].Value;
                Check(code.Length == 6, "Identity kurtarma kodu");
                Check(await accounts.ResetPasswordAsync(new ResetPasswordDto { Email = "buyer@yoremio.test", Code = code, NewPassword = "NewPassword123!" }), "Sifre kurtarma");
                Check(!await accounts.ResetPasswordAsync(new ResetPasswordDto { Email = "buyer@yoremio.test", Code = code, NewPassword = Password }), "Kurtarma kodunun tekrar kullanilmamasi");
                Check(await accounts.ChangePasswordAsync("buyer", new ChangePasswordDto { CurrentPassword = "NewPassword123!", NewPassword = Password }), "Sifre degistirme");
            });

            await WithScopeAsync(app, async sp =>
            {
                var db = sp.GetRequiredService<YoremioContext>();
                db.ChatMessages.AddRange(new ChatMessage { SenderId = "buyer", ReceiverId = "seller", Message = "Eski konusma", SentAt = DateTime.UtcNow.AddDays(-1) },
                    new ChatMessage { SenderId = "buyer", ReceiverId = "seller2", Message = "Yeni konusma" });
                await db.SaveChangesAsync();
                var conversations = await sp.GetRequiredService<IChatService>().GetConversationsAsync("buyer");
                Check(conversations.All(c => c.Email == null && c.UserName == "Yöremio üyesi"),
                    "Sohbet listesi diğer hesabın e-postasını paylaşmaz");
                Check(conversations.Count == 2, "PostgreSQL konusma basina son mesaj sorgusu");
                var product = await db.Urunler.FirstAsync();
                await ThrowsAsync<UnauthorizedAccessException>(() => sp.GetRequiredService<IChatService>().SendMessageAsync("buyer", "seller2", "Yanlis baglam", product.Id));
            });

            await WithScopeAsync(app, async sp =>
            {
                var db = sp.GetRequiredService<YoremioContext>();
                var product = await db.Urunler.FirstAsync();
                await using var other = app.Services.CreateAsyncScope();
                var db2 = other.ServiceProvider.GetRequiredService<YoremioContext>();
                var stale = await db2.Urunler.SingleAsync(p => p.Id == product.Id);
                product.Fiyat += 1; await db.SaveChangesAsync();
                stale.Fiyat += 5;
                await ThrowsAsync<DbUpdateConcurrencyException>(() => db2.SaveChangesAsync());
                Check(true, "Eszamanli urun guncelleme korumasi");
            });

            await WithScopeAsync(app, async sp =>
            {
                var dashboard = await sp.GetRequiredService<IDashboardService>().GetAdminDashboardAsync();
                Check(dashboard.TotalDemands == 1 && dashboard.AgreedDemands == 1 && dashboard.VerifiedCompletedDeals == 0,
                    "PostgreSQL dashboard SQL toplam ve donusum metrikleri");
                var sellerDashboard = await sp.GetRequiredService<IDashboardService>().GetSaticiDashboardAsync("seller");
                Check(sellerDashboard.VerifiedCompletedDeals == 0, "Tek tarafli teyidin tamamlanmis sayilmamasi");
                await sp.GetRequiredService<IAdminService>().SetSaticiDurumAsync("seller", new AdminDurumGuncelleDto { AktifMi = false });
                var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
                var user = (await users.FindByIdAsync("seller"))!;
                var verifyToken = await users.GenerateEmailConfirmationTokenAsync(user);
                var encoded = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(verifyToken));
                Check(await sp.GetRequiredService<IAuthService>().ConfirmEmailAsync("seller", encoded), "Onayli e-posta tekrar teyidi");
                var seller = await sp.GetRequiredService<ISaticiProfiliService>().GetSaticiWithUserByIdAsync("seller");
                Check(seller is { AskiyaAlindiMi: true, AktifMi: false }, "E-posta teyidi magazayi askidan cikarmamali");
                await sp.GetRequiredService<IAdminService>().SetSaticiDurumAsync("seller", new AdminDurumGuncelleDto { AktifMi = true });
            });
            await HttpChecksAsync(connection);
            Console.WriteLine("[POSTGRES] Tum entegrasyon kontrolleri gecti.");
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            if (!Regex.IsMatch(database, "^yoremio_test_[a-f0-9]{32}$")) throw new InvalidOperationException("Unsafe test database name.");
            await new NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }

    private static OrtakAlimOlusturDto GroupDto(int productId) => new()
    {
        UrunId = productId, Baslik = "Peynir ortak alimi", MenseiSehir = "Ardahan", HedefSehir = "Bursa",
        BirimFiyat = 80, MinimumKatilimci = 2, SonKatilimTarihi = DateTime.UtcNow.AddDays(1)
    };

    private static async Task CheckLegacyUpgradeAsync(YoremioContext db, IServiceProvider sp)
    {
        await db.GetService<IMigrator>().MigrateAsync("20261112063215_AuditHardeningChatContextAndPlanliGonderim");
        var user = new ApplicationUser { Id = "legacy", UserName = "legacy", Email = "legacy@yoremio.test", EmailConfirmed = true };
        var created = await sp.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user, Password);
        Check(created.Succeeded, "Eski semada test kullanicisi");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "Kategoriler" ("Id", "Adi", "Aciklama") VALUES (900001, 'Legacy', 'Migration test');
            INSERT INTO "SaticiProfilleri" ("KullaniciId", "MagazaAdi", "VergiNo", "KayitTarihi", "AktifMi", "IsletmeDogrulandiMi", "UreticiDogrulandiMi", "PaketTuru")
                VALUES ('legacy', 'Çiftçi Göğermiş', 'legacy-tax', NOW(), FALSE, FALSE, FALSE, 'UCRETSIZ');
            INSERT INTO "Urunler" ("Id", "Adi", "Aciklama", "Fiyat", "StokMiktari", "OlusturmaTarihi", "AktifMi", "KategoriId", "SaticiId", "YeniHasatMi", "EldenTeslimVarMi", "KargoVarMi", "GoruntulenmeSayisi")
                VALUES (900001, 'Göğermiş Köy Peyniri', 'Çiftlik', 100, 1, NOW(), TRUE, 900001, 'legacy', FALSE, TRUE, TRUE, 0);
            INSERT INTO "Bildirimler" ("KullaniciId", "Tur", "Baslik", "Mesaj", "OlusturmaTarihi", "IlgiliVarlikTuru", "IlgiliVarlikId")
                VALUES ('legacy', 'SISTEM', 'Ürününüz moderasyonla pasife alındı', 'Migration test', NOW(), 'Urun', '900001');
            """);
        await db.Database.MigrateAsync();
        var product = await db.Urunler.AsNoTracking().SingleAsync(p => p.Id == 900001);
        Check(product.AramaMetni.Contains("gogermis koy peyniri") && product.ModerasyonEngelliMi && !product.AktifMi,
            "Eski urunun arama metni ve moderasyon kararinin tasinmasi");
        Check((await db.SaticiProfilleri.AsNoTracking().SingleAsync(p => p.KullaniciId == "legacy")).AskiyaAlindiMi,
            "Eski pasif magazanin aski durumunun korunmasi");
        await db.Bildirimler.Where(p => p.KullaniciId == "legacy").ExecuteDeleteAsync();
        await db.Urunler.Where(p => p.Id == 900001).ExecuteDeleteAsync();
        await db.SaticiProfilleri.Where(p => p.KullaniciId == "legacy").ExecuteDeleteAsync();
        await db.Users.Where(p => p.Id == "legacy").ExecuteDeleteAsync();
        await db.Kategoriler.Where(p => p.Id == 900001).ExecuteDeleteAsync();
        db.ChangeTracker.Clear();
    }

    private static async Task SeedUserAsync(IServiceProvider sp, string id, bool seller)
    {
        var user = new ApplicationUser { Id = id, UserName = id == "buyer2" ? id : id + "@yoremio.test", Email = id + "@yoremio.test", EmailConfirmed = true,
            AliciProfili = new AliciProfili { AktifMi = true } };
        if (seller) user.SaticiProfili = new SaticiProfili { MagazaAdi = id, VergiNo = id, AktifMi = true, Sehir = "Bursa" };
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var result = await users.CreateAsync(user, Password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(",", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, ApplicationRoles.Alici);
        if (seller) await users.AddToRoleAsync(user, ApplicationRoles.Satici);
    }

    private static async Task WithScopeAsync(WebApplication app, Func<IServiceProvider, Task> action)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    private static async Task HttpChecksAsync(string connection)
    {
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo != null && !File.Exists(Path.Combine(repo.FullName, "yoremio.sln"))) repo = repo.Parent;
        if (repo == null) throw new InvalidOperationException("Repository root not found.");
        var configuration = AppContext.BaseDirectory.Contains("Release") ? "Release" : "Debug";
        var api = Path.Combine(repo.FullName, "artifacts", "api-build", "bin", configuration, "net10.0", "API.dll");
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        var url = $"http://127.0.0.1:{port}";
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = Path.Combine(repo.FullName, "API"), UseShellExecute = false,
            CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(api); start.ArgumentList.Add("--urls"); start.ArgumentList.Add(url);
        foreach (var pair in new Dictionary<string, string>
        {
            ["YOREMIO_SKIP_LOCAL_ENV"] = "true", ["ASPNETCORE_ENVIRONMENT"] = "Development", ["DOTNET_ENVIRONMENT"] = "Development",
            ["ConnectionStrings__DefaultConnection"] = connection, ["Startup__ApplyMigrations"] = "false", ["Startup__SeedSampleData"] = "false",
            ["Jwt__Key"] = "integration-only-long-signing-key-123456789012345678901234567890", ["Jwt__Issuer"] = "integration",
            ["Jwt__Audience"] = "integration", ["Cloudinary__Enabled"] = "false", ["Email__Smtp__UseMockSender"] = "true"
        }) start.Environment[pair.Key] = pair.Value;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("API process failed.");
        var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(10) };
            var ready = false;
            for (var i = 0; i < 60; i++)
            {
                if (process.HasExited) throw new InvalidOperationException("Test API exited: " + await errors);
                try { ready = (await client.GetAsync("/health/ready")).IsSuccessStatusCode; } catch (HttpRequestException) { }
                if (ready) break;
                await Task.Delay(500);
            }
            Check(ready, "HTTP readiness");
            Check((await client.GetAsync("/swagger/v1/swagger.json")).IsSuccessStatusCode, "OpenAPI dokumani");
            var registration = await client.PostAsJsonAsync("/api/Auth/register/alici",
                new { email = "newbuyer@yoremio.test", password = Password });
            registration.EnsureSuccessStatusCode();
            var newLogin = await client.PostAsJsonAsync("/api/Auth/login",
                new { email = "newbuyer@yoremio.test", password = Password });
            newLogin.EnsureSuccessStatusCode();
            using var newSession = JsonDocument.Parse(await newLogin.Content.ReadAsStringAsync());
            Check(newSession.RootElement.GetProperty("data").GetProperty("role").GetString() == ApplicationRoles.Alici,
                "Alıcı kaydı sonrası doğrulama kodu beklemeden giriş");
            var login = await client.PostAsJsonAsync("/api/Auth/login", new { email = "buyer@yoremio.test", password = Password });
            login.EnsureSuccessStatusCode();
            using var body = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
            var token = body.RootElement.GetProperty("data").GetProperty("token").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            Check((await client.GetAsync("/api/Auth/me")).IsSuccessStatusCode, "HTTP JWT kimlik dogrulama");
            Check((await client.GetAsync("/api/Destek/yonetim")).StatusCode == HttpStatusCode.Forbidden, "HTTP yonetici yetkisi");
            Check((await client.GetAsync("/api/Destek/benim")).IsSuccessStatusCode, "HTTP destek gecmisi");
            await using var hub = new HubConnectionBuilder().WithUrl(url + "/chathub", o => o.AccessTokenProvider = () => Task.FromResult<string?>(token)).Build();
            await hub.StartAsync();
            await hub.InvokeAsync("SendMessage", "seller", "HTTP entegrasyon mesaji");
            var logout = await client.PostAsync("/api/Auth/logout-all", null); logout.EnsureSuccessStatusCode();
            Check((await client.GetAsync("/api/Auth/me")).StatusCode == HttpStatusCode.Unauthorized, "Cikis sonrasi JWT iptali");
            await ThrowsAsync<Microsoft.AspNetCore.SignalR.HubException>(() => hub.InvokeAsync("SendMessage", "seller", "Iptal edilen oturum"));
            Check(true, "Acik SignalR baglantisinda oturum iptali");
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            await Task.WhenAll(output, errors);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("[POSTGRES][OK] " + message);
    }

    private static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); } catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private sealed class CapturingEmail : IEmailSend
    {
        public string Body { get; private set; } = string.Empty;
        public Task SendEmailAsync(string to, string subject, string htmlMessage) { Body = htmlMessage; return Task.CompletedTask; }
    }
}
