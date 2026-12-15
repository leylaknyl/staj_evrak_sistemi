using System.Text;
using System.Text.Json;

namespace StajEvrakSistemi.Services.Ocr;

// Azure AI Document Intelligence (prebuilt-layout) ile el yazısı dahil metin okur.
// Ayarlar (appsettings'e DEĞİL, user-secrets'a yazın - anahtar repoya girmemeli):
//   dotnet user-secrets set "Ocr:Azure:Endpoint" "https://<kaynak>.cognitiveservices.azure.com"
//   dotnet user-secrets set "Ocr:Azure:Anahtar"  "<anahtar>"
// ve appsettings.json'da "Ocr:Saglayici": "Azure" yapın.
//
// NOT: Bu sınıf henüz gerçek bir anahtarla denenmedi.
public class AzureOcrServisi : IOcrServisi
{
    private const string ApiSurumu = "2024-11-30";

    private readonly HttpClient http;
    private readonly IConfiguration ayarlar;
    private readonly ILogger<AzureOcrServisi> logger;

    public AzureOcrServisi(
        HttpClient http, IConfiguration ayarlar, ILogger<AzureOcrServisi> logger)
    {
        this.http = http;
        this.ayarlar = ayarlar;
        this.logger = logger;
    }

    public async Task<OcrSonucu> OkuAsync(string dosyaYolu, CancellationToken iptal = default)
    {
        string? endpoint = ayarlar["Ocr:Azure:Endpoint"];
        string? anahtar = ayarlar["Ocr:Azure:Anahtar"];

        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(anahtar))
        {
            return Hatali("Azure endpoint/anahtar ayarlanmamış.");
        }

        // Azure .doc dosyasını okuyamaz (pdf, resim ve docx okunur).
        if (Path.GetExtension(dosyaYolu).Equals(".doc", StringComparison.OrdinalIgnoreCase))
        {
            return Hatali(".doc dosyası OCR ile okunamaz. PDF, DOCX veya resim yükleyin.");
        }

        try
        {
            // 1) Dosyayı analiz için gönder. Azure işi başlatır ve hemen "202" döner.
            byte[] icerik = await File.ReadAllBytesAsync(dosyaYolu, iptal);
            string govde = JsonSerializer.Serialize(new { base64Source = Convert.ToBase64String(icerik) });

            string adres = $"{endpoint.TrimEnd('/')}/documentintelligence/documentModels/" +
                           $"prebuilt-layout:analyze?api-version={ApiSurumu}&locale=tr";

            using var istek = new HttpRequestMessage(HttpMethod.Post, adres)
            {
                Content = new StringContent(govde, Encoding.UTF8, "application/json")
            };
            istek.Headers.Add("Ocp-Apim-Subscription-Key", anahtar);

            using var yanit = await http.SendAsync(istek, iptal);

            if (!yanit.IsSuccessStatusCode)
            {
                return Hatali($"Azure isteği reddetti ({(int)yanit.StatusCode}).");
            }

            // 2) Sonucun nereden alınacağını söyleyen adres.
            string? sonucAdresi = yanit.Headers.TryGetValues("Operation-Location", out var degerler)
                ? degerler.FirstOrDefault()
                : null;

            if (sonucAdresi is null)
            {
                return Hatali("Azure sonuç adresi döndürmedi.");
            }

            // 3) İş bitene kadar 2 sn arayla sor (en fazla ~1 dakika).
            for (int deneme = 0; deneme < 30; deneme++)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), iptal);

                using var sorgu = new HttpRequestMessage(HttpMethod.Get, sonucAdresi);
                sorgu.Headers.Add("Ocp-Apim-Subscription-Key", anahtar);

                using var cevap = await http.SendAsync(sorgu, iptal);
                string json = await cevap.Content.ReadAsStringAsync(iptal);
                using var belge = JsonDocument.Parse(json);

                string durum = belge.RootElement.GetProperty("status").GetString() ?? "";

                if (durum == "succeeded")
                {
                    // Hata ayıklama için Azure'un ham cevabını da kaydediyoruz
                    // (etiket eşleşmeyen bir alan olursa buradan bakıp düzeltiriz).
                    await File.WriteAllTextAsync(dosyaYolu + ".azure-ham.json", json, iptal);

                    return SonucuCevir(belge.RootElement.GetProperty("analyzeResult"));
                }

                if (durum == "failed")
                {
                    return Hatali("Azure belgeyi analiz edemedi.");
                }
                // "running" / "notStarted": döngü tekrar sorar.
            }

            return Hatali("Azure zaman aşımına uğradı.");
        }
        catch (Exception hata) when (
            hata is HttpRequestException or JsonException or IOException)
        {
            logger.LogError(hata, "Azure OCR hatası.");
            return Hatali("Azure OCR çağrısı başarısız oldu.");
        }
    }

    // Azure'un döndürdüğü JSON'dan okunan metni ve tabloları alıp Ek-16 alanlarına çevirir.
    private static OcrSonucu SonucuCevir(JsonElement analiz)
    {
        string metin = analiz.TryGetProperty("content", out var icerik)
            ? icerik.GetString() ?? ""
            : "";

        // Ek-16 bir tablo formu: alanları tablo hücrelerinden çıkarıyoruz.
        var tablo = Ek16TabloAyirici.Ayir(analiz);

        return new OcrSonucu
        {
            Basarili = true,
            Saglayici = "Azure",
            HamMetin = metin,
            Alanlar = tablo.Alanlar,
            OgrenciOnayiDolu = tablo.OgrenciOnayiDolu,
            DanismanOnayiDolu = tablo.DanismanOnayiDolu,
            // Formda tek bir "İmza / Kaşe" alanı var; ikisi ayrı ayrı ayırt edilemiyor.
            IsverenImzasiVar = tablo.IsverenImzaKaseDolu,
            IsverenKasesiVar = tablo.IsverenImzaKaseDolu,
            IsverenBilgileriDolu = tablo.IsverenBilgileriDolu
        };
    }

    private static OcrSonucu Hatali(string mesaj) => new()
    {
        Basarili = false,
        Saglayici = "Azure",
        Hata = mesaj
    };
}
