using System.Text.Json;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Services.Ocr;

namespace StajEvrakSistemi.Services;

// Ek-17 listesinde ve Google Form'da kullanılan, Ek-16'da OLMAYAN ya da türetilen bilgilerin adları.
// (Ek-16'dan okunan alanların adları zaten Ek16AlanAdlari içinde.)
public static class BilgiAnahtarlari
{
    public const string Ad = "Adı";
    public const string Soyad = "Soyadı";
    public const string TcNo = "T.C. No";
    public const string Uyruk = "Uyruğu";
    public const string IsletmeAdiAdresi = "İşletme Adı-Adresi";
    public const string Telefon = "Telefon";
    public const string Eposta = "E-posta";
    public const string BasvuruNo = "Başvuru No";
}

// Bir başvurunun bilgilerini TEK yerde toplayan servis.
// Hem Google Form'a gönderim (şartname 4.6) hem de Ek-17 üretimi (şartname 4.7) aynı bilgileri
// kullanır; ikisi için ayrı ayrı kod yazmak yerine toplama işi burada yapılır (tekrarı önler).
//
// Kaynaklar ve öncelik:
//   1) Belgeden OCR'ın okuduğu Ek-16 alanları,
//   2) öğrenci kaydı (CSV): daha güvenilir olduğu için aynı bilgide OCR'ın ÜZERİNE yazar.
// Sonuç: "bilgi adı -> değer" sözlüğü.
public class BasvuruBilgiToplayici
{
    private readonly IWebHostEnvironment _ortam;
    private readonly ILogger<BasvuruBilgiToplayici> _log;

    public BasvuruBilgiToplayici(IWebHostEnvironment ortam, ILogger<BasvuruBilgiToplayici> log)
    {
        _ortam = ortam;
        _log = log;
    }

    // Çağıran, başvuruyu OgrenciKaydi ve Dosyalar ile birlikte yüklemiş olmalıdır (Include).
    public async Task<Dictionary<string, string>> ToplaAsync(
        Basvuru basvuru, CancellationToken iptal = default)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Yaz(string ad, string? deger)
        {
            if (!string.IsNullOrWhiteSpace(deger))
            {
                d[ad] = deger.Trim();
            }
        }

        void YazYoksa(string ad, string? deger)
        {
            if (!d.ContainsKey(ad))
            {
                Yaz(ad, deger);
            }
        }

        // --- 1) OCR alanları ---
        var dosya = basvuru.Dosyalar.OrderByDescending(x => x.Id).FirstOrDefault();
        if (dosya is not null)
        {
            try
            {
                string yol = Path.Combine(
                    _ortam.ContentRootPath, "App_Data", "Evraklar", dosya.DepolamaAnahtari);

                var ocr = await OcrSonucDeposu.OkuAsync(yol, iptal);

                if (ocr is not null)
                {
                    foreach (var alan in ocr.Alanlar.Where(a => a.Dolu))
                    {
                        Yaz(alan.Ad, alan.Deger);
                    }
                }
            }
            catch (Exception hata) when (
                hata is IOException or UnauthorizedAccessException or JsonException)
            {
                // OCR sonucu okunamazsa öğrenci kaydındaki bilgilerle devam ederiz.
                _log.LogWarning(hata, "Başvuru {BasvuruId} için OCR sonucu okunamadı.", basvuru.Id);
            }
        }

        // --- OCR'daki birleşik alanları ayır ---
        // Ek-16'da "Kimlik No / Uyruk" tek alan: "10000000146 / T.C."
        if (d.TryGetValue(Ek16AlanAdlari.KimlikUyruk, out var kimlikUyruk))
        {
            var parcalar = kimlikUyruk.Split('/', 2, StringSplitOptions.TrimEntries);
            string rakamlar = new string(parcalar[0].Where(char.IsDigit).ToArray());
            Yaz(BilgiAnahtarlari.TcNo, rakamlar);

            if (parcalar.Length == 2)
            {
                Yaz(BilgiAnahtarlari.Uyruk, parcalar[1]);
            }
        }

        // "E-posta / Telefon" da tek alan.
        if (d.TryGetValue(Ek16AlanAdlari.EpostaTelefon, out var epostaTelefon))
        {
            var parcalar = epostaTelefon.Split('/', 2, StringSplitOptions.TrimEntries);
            Yaz(BilgiAnahtarlari.Eposta, parcalar[0]);

            if (parcalar.Length == 2)
            {
                Yaz(BilgiAnahtarlari.Telefon, parcalar[1]);
            }
        }

        // --- 2) Öğrenci kaydı (CSV): güvenilir olduğu için OCR değerinin üzerine yazar ---
        var ogrenci = basvuru.OgrenciKaydi;

        Yaz(Ek16AlanAdlari.AdSoyad, ogrenci.AdSoyad);
        Yaz(Ek16AlanAdlari.OgrenciNo, ogrenci.OgrenciNo);
        Yaz(Ek16AlanAdlari.Bolum, ogrenci.Bolum);
        Yaz(BilgiAnahtarlari.Eposta, ogrenci.Eposta);
        Yaz(BilgiAnahtarlari.Telefon, ogrenci.Telefon);
        Yaz(BilgiAnahtarlari.TcNo, ogrenci.KimlikNo);
        Yaz(BilgiAnahtarlari.Uyruk, ogrenci.Uyruk);

        if (ogrenci.DogumTarihi is DateTime dogum)
        {
            Yaz(Ek16AlanAdlari.DogumTarihi, dogum.ToString("dd.MM.yyyy"));
        }

        // --- Türetilen bilgiler ---
        // Ek-17'de "Adı" ve "Soyadı" ayrı sütunlar: son kelime soyad, geri kalanı ad.
        if (d.TryGetValue(Ek16AlanAdlari.AdSoyad, out var adSoyad))
        {
            var kelimeler = adSoyad.Split(
                ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (kelimeler.Length >= 2)
            {
                Yaz(BilgiAnahtarlari.Soyad, kelimeler[^1]);
                Yaz(BilgiAnahtarlari.Ad, string.Join(' ', kelimeler[..^1]));
            }
            else
            {
                Yaz(BilgiAnahtarlari.Ad, adSoyad);
            }
        }

        // Ek-17'de işletme adı ve adresi tek sütunda.
        d.TryGetValue(Ek16AlanAdlari.IsyeriAdi, out var isyeriAdi);
        d.TryGetValue(Ek16AlanAdlari.IsyeriAdres, out var isyeriAdres);
        Yaz(
            BilgiAnahtarlari.IsletmeAdiAdresi,
            string.Join(" - ", new[] { isyeriAdi, isyeriAdres }.Where(s => !string.IsNullOrWhiteSpace(s))));

        YazYoksa(BilgiAnahtarlari.BasvuruNo, basvuru.Id.ToString());

        return d;
    }
}
