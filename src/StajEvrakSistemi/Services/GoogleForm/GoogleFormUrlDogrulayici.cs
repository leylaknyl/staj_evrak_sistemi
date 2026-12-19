namespace StajEvrakSistemi.Services.GoogleForm;

// URL kontrolünün sonucu.
//   Gecerli : adres kullanılabilir mi?
//   Mesaj   : geçersizse öğrenciye gösterilecek açıklama (pop-up'ta çıkar)
//   FormUrl : geçerliyse formun GERÇEK adresi (kısa link "forms.gle/..." ise yönlendirilmiş hali)
public record UrlKontrolSonucu(bool Gecerli, string Mesaj, string? FormUrl);

// Öğrencinin girdiği Google Form adresinin geçerli olup olmadığını kontrol eder (şartname 4.6).
//
// İki aşamalı kontrol yapıyoruz:
//   1) Adres biçimi: https mi, Google Form adresi mi? (internete çıkmadan, hızlı)
//   2) Gerçekten açılıyor mu? Adrese bir istek atıp dönen sayfanın bir Google Form olduğuna
//      bakıyoruz. Sadece biçime bakmak yetmez, çünkü silinmiş ya da herkese açık olmayan
//      bir form da doğru biçimde görünür.
public class GoogleFormUrlDogrulayici
{
    // Google Form sayfalarının HTML'inde, soruların bulunduğu veri bu isimle durur.
    // Sayfada bu ifade varsa dönen şey gerçekten bir Google Form'dur.
    // (Parça 2'de soruları buradan okuyacağız.)
    private const string FormIsareti = "FB_PUBLIC_LOAD_DATA_";

    private readonly HttpClient _http;

    // HttpClient'ı Program.cs'teki AddHttpClient hazır ayarlarla bize verir (DI).
    public GoogleFormUrlDogrulayici(HttpClient http)
    {
        _http = http;
    }

    public async Task<UrlKontrolSonucu> KontrolEtAsync(
        string? girilenAdres, CancellationToken iptal = default)
    {
        string adres = (girilenAdres ?? "").Trim();

        // --- 1. aşama: biçim kontrolü ---
        if (adres.Length == 0)
        {
            return Hatali("Google Form adresi boş bırakılamaz.");
        }

        if (!Uri.TryCreate(adres, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            return Hatali("Geçerli bir adres girin. Adres https:// ile başlamalıdır.");
        }

        // İki biçim kabul ediyoruz:
        //   https://docs.google.com/forms/...   (uzun adres)
        //   https://forms.gle/...               (paylaşırken çıkan kısa adres)
        bool uzunAdres =
            uri.Host.Equals("docs.google.com", StringComparison.OrdinalIgnoreCase) &&
            uri.AbsolutePath.StartsWith("/forms/", StringComparison.OrdinalIgnoreCase);

        bool kisaAdres = uri.Host.Equals("forms.gle", StringComparison.OrdinalIgnoreCase);

        if (!uzunAdres && !kisaAdres)
        {
            return Hatali(
                "Bu adres bir Google Form adresi değil. " +
                "Adres docs.google.com/forms/... ya da forms.gle/... biçiminde olmalıdır.");
        }

        // --- 2. aşama: adres gerçekten açılıyor mu? ---
        try
        {
            // HttpClient yönlendirmeleri kendisi takip eder: kısa adres (forms.gle) uzun adrese gider.
            using var yanit = await _http.GetAsync(uri, iptal);

            if (!yanit.IsSuccessStatusCode)
            {
                return Hatali(
                    $"Forma ulaşılamadı (HTTP {(int)yanit.StatusCode}). " +
                    "Adresi ve formun paylaşım ayarını kontrol edin.");
            }

            string html = await yanit.Content.ReadAsStringAsync(iptal);

            if (!html.Contains(FormIsareti, StringComparison.Ordinal))
            {
                // Form silinmiş, kapatılmış ya da giriş (Google hesabı) isteyen bir form olabilir.
                return Hatali(
                    "Bu adres açılabilen bir Google Form'a benzemiyor. " +
                    "Form silinmiş, yanıtlara kapatılmış ya da giriş gerektiriyor olabilir.");
            }

            // Yönlendirme sonrası gerçek adres (kısa linkse uzun hali) bunun içinde.
            string gercekAdres = yanit.RequestMessage?.RequestUri?.ToString() ?? uri.ToString();

            return new UrlKontrolSonucu(true, "Adres geçerli.", gercekAdres);
        }
        catch (TaskCanceledException) when (!iptal.IsCancellationRequested)
        {
            // HttpClient zaman aşımında TaskCanceledException fırlatır.
            return Hatali("Forma zamanında ulaşılamadı. İnternet bağlantınızı kontrol edip tekrar deneyin.");
        }
        catch (HttpRequestException)
        {
            return Hatali("Forma ulaşılamadı. Adresi ve internet bağlantınızı kontrol edin.");
        }
    }

    private static UrlKontrolSonucu Hatali(string mesaj)
        => new(false, mesaj, null);
}
