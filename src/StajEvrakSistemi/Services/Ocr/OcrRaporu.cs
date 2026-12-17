using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Services.Ocr;

// Bir belgenin OCR + doğrulama raporu: "OCR ne okudu, hangi kurallar tuttu, hangileri tutmadı?"
// Rapor ekranı (OcrRapor/Goster) ve başvuru durumunu güncelleme bu sınıfı kullanır.
public class OcrRaporu
{
    // OCR çalışabildi mi? false ise OcrHatasi'na bakılır, kural sonucu üretilmemiştir.
    public bool OcrBasarili { get; init; }
    public string? OcrHatasi { get; init; }

    // Belgeyi okuyan servis ("Azure" veya "Sahte")
    public string Saglayici { get; init; } = string.Empty;

    // OCR'ın ham sonucu: ekranda okunan alanları ve imza/onay durumlarını göstermek için.
    public OcrSonucu? Ocr { get; init; }

    // Doğrulama kurallarının ürettiği hata ve uyarılar.
    public List<DogrulamaMesaji> Mesajlar { get; init; } = new();

    // Uyarı olmayanlar HATA'dır; belgeyi "Hatalı/Eksik" yapan şey budur.
    public int HataSayisi => Mesajlar.Count(m => !m.UyariMi);
    public int UyariSayisi => Mesajlar.Count(m => m.UyariMi);
    public bool HataVar => HataSayisi > 0;
}

// OCR sonucundan raporu üreten sınıf.
public static class OcrRaporOlusturucu
{
    // Öğrenci bölümünde dolu olması gereken alanlar.
    // "Daha önce yapılan staj gün sayısı" bilerek yok: staj yapmamış öğrenci boş bırakabilir.
    private static readonly string[] OgrenciZorunlu =
    {
        Ek16AlanAdlari.KimlikUyruk, Ek16AlanAdlari.AdSoyad, Ek16AlanAdlari.DogumTarihi,
        Ek16AlanAdlari.OgrenciNo, Ek16AlanAdlari.Adres, Ek16AlanAdlari.Bolum,
        Ek16AlanAdlari.OgretimYili, Ek16AlanAdlari.EpostaTelefon, Ek16AlanAdlari.SaglikYardimi
    };

    // Bu alanların boşluğunu mevcut kurallar (ZorunluAlanKurali, StajGunuKurali, MuhendisKurali ...)
    // zaten kendi mesajıyla bildiriyor. Aynı hatayı iki kez göstermemek için genel
    // "boş alan" kontrolünden çıkarıyoruz.
    private static readonly HashSet<string> KuralKapsamindakiler = new()
    {
        Ek16AlanAdlari.KimlikUyruk, Ek16AlanAdlari.AdSoyad, Ek16AlanAdlari.Adres,
        Ek16AlanAdlari.OgretimYili, Ek16AlanAdlari.EpostaTelefon,
        Ek16AlanAdlari.MuhendisSayisi, Ek16AlanAdlari.StajBaslama,
        Ek16AlanAdlari.StajBitis, Ek16AlanAdlari.StajGunSayisi
    };

    // ocr == null: OCR henüz bitmedi (arka planda çalışıyor) -> null döner.
    public static OcrRaporu? Olustur(OcrSonucu? ocr, DateTime teslimTarihi)
    {
        if (ocr is null)
        {
            return null;
        }

        if (!ocr.Basarili)
        {
            return new OcrRaporu
            {
                OcrBasarili = false,
                OcrHatasi = ocr.Hata,
                Saglayici = ocr.Saglayici,
                Ocr = ocr
            };
        }

        var mesajlar = new List<DogrulamaMesaji>();

        // 1) Boş alan kontrolü: belgede doldurulmamış zorunlu alan var mı?
        mesajlar.AddRange(BosAlanlariBul(ocr));

        // 2) OCR alanlarını Ek16BasvuruBilgileri'ne çevirip vize döneminde yazdığımız
        //    kuralların hepsini çalıştırıyoruz (telefon, kimlik, tarih, staj günü, onay ...).
        var bilgi = OcrBilgiDonusturucu.Donustur(ocr, teslimTarihi);
        mesajlar.AddRange(new Ek16DogrulamaServisi().Dogrula(bilgi));

        return new OcrRaporu
        {
            OcrBasarili = true,
            Saglayici = ocr.Saglayici,
            Ocr = ocr,
            Mesajlar = mesajlar
        };
    }

    // Zorunlu alanlardan boş olanları "hata" olarak listeler.
    private static IEnumerable<DogrulamaMesaji> BosAlanlariBul(OcrSonucu ocr)
    {
        // Hem öğrenci hem işveren/işyeri zorunlu alanlarını tek listede kontrol ediyoruz.
        // (Faks, IsverenZorunlu listesinde olmadığı için boş olması sorun değil.)
        var zorunlular = OgrenciZorunlu.Concat(Ek16AlanAdlari.IsverenZorunlu);

        foreach (string ad in zorunlular)
        {
            if (KuralKapsamindakiler.Contains(ad))
            {
                continue;
            }

            var alan = ocr.Alanlar.FirstOrDefault(a => a.Ad == ad);

            // Alan hiç bulunamadıysa (tablo okunamadı) ya da boşsa hata ver.
            if (alan is null || !alan.Dolu)
            {
                yield return new DogrulamaMesaji(ad, $"{ad} alanı boş bırakılmış ya da okunamadı.");
            }
        }
    }
}
