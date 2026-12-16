using System.Text.Json;

namespace StajEvrakSistemi.Services.Ocr;

// OCR sonucunu diske yazıp okuyan yardımcı sınıf.
// Sonuç, evrak dosyasının yanına "<dosya>.ocr.json" olarak kaydedilir.
// (Veritabanı değiştirmeden başlamak için bu yolu seçtik; istenirse sonra tabloya taşınır.)
public static class OcrSonucDeposu
{
    private static readonly JsonSerializerOptions Ayarlar = new() { WriteIndented = true };

    // Evrak dosyasının yoluna göre sonuç dosyasının yolunu üretir.
    public static string SonucYolu(string evrakYolu) => evrakYolu + ".ocr.json";

    public static async Task KaydetAsync(
        string evrakYolu, OcrSonucu sonuc, CancellationToken iptal = default)
    {
        string json = JsonSerializer.Serialize(sonuc, Ayarlar);
        await File.WriteAllTextAsync(SonucYolu(evrakYolu), json, iptal);
    }

    // Sonuç henüz hazır değilse (OCR arka planda çalışıyor) null döner.
    public static async Task<OcrSonucu?> OkuAsync(
        string evrakYolu, CancellationToken iptal = default)
    {
        string yol = SonucYolu(evrakYolu);

        if (!File.Exists(yol))
        {
            return null;
        }

        await using var akim = File.OpenRead(yol);
        return await JsonSerializer.DeserializeAsync<OcrSonucu>(akim, cancellationToken: iptal);
    }
}
