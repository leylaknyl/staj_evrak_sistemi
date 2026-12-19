namespace StajEvrakSistemi.Services.Ocr;

// Gerçek OCR anahtarı yokken sistemi test etmek için sahte servis.
// IOcrServisi arayüzünü uygular (ÇOK BİÇİMLİLİK - Polymorphism): Azure yerine
// bu sınıf takılabilir ve sistem aynı şekilde çalışır.
//
// Gerçek Ek-16 formundaki TÜM alanları, Azure servisiyle AYNI adlarla (Ek16AlanAdlari) döner.
// Test için: appsettings'te "Ocr:Sahte:BosBelge": true yapılırsa alanlar boş döner
// (eksik belge senaryosu), false ise tüm alanlar dolu döner.
// (Dosyalar GUID adıyla saklandığı için dosya adından senaryo seçemiyoruz.)
public class SahteOcrServisi : IOcrServisi
{
    private readonly IConfiguration ayarlar;

    public SahteOcrServisi(IConfiguration ayarlar)
    {
        this.ayarlar = ayarlar;
    }

    public Task<OcrSonucu> OkuAsync(string dosyaYolu, CancellationToken iptal = default)
    {
        bool bosBelge = ayarlar.GetValue<bool>("Ocr:Sahte:BosBelge");

        // (alan adı, dolu belgedeki değer)
        var ornekler = new (string Ad, string Deger)[]
        {
            // ÖĞRENCİNİN bölümü
            (Ek16AlanAdlari.KimlikUyruk, "10000000146 / T.C."),
            (Ek16AlanAdlari.AdSoyad, "Test Öğrenci"),
            (Ek16AlanAdlari.DogumTarihi, "12.05.2004"),
            (Ek16AlanAdlari.OgrenciNo, "250229001"),
            // Adres kuralı "Cad." kısaltmasını değil "Cadde/Caddesi/Cd." yazımını arar; örnek veri buna uyduruldu.
            (Ek16AlanAdlari.Adres, "Yenimahalle Mah. Atatürk Caddesi No:12 Daire:3 İzmit/Kocaeli"),
            (Ek16AlanAdlari.Bolum, "Yazılım Mühendisliği"),
            (Ek16AlanAdlari.OncekiStajGunu, "0"),
            (Ek16AlanAdlari.OgretimYili, "2026-2027 Bahar"),
            (Ek16AlanAdlari.EpostaTelefon, "ogrenci@example.com / +90 532 000 00 01"),
            (Ek16AlanAdlari.SaglikYardimi, "1"),

            // STAJ YAPILAN YERİN bölümü
            (Ek16AlanAdlari.IsyeriAdi, "Örnek Yazılım A.Ş."),
            (Ek16AlanAdlari.HizmetAlani, "Yazılım geliştirme"),
            (Ek16AlanAdlari.IsyeriTelefon, "+90 262 000 00 00"),
            (Ek16AlanAdlari.IsyeriFaks, ""), // Faks boş bırakılabilir
            (Ek16AlanAdlari.IsyeriEposta, "info@ornek.com"),
            (Ek16AlanAdlari.IsyeriWeb, "www.ornek.com"),
            (Ek16AlanAdlari.MuhendisSayisi, "3"),
            (Ek16AlanAdlari.IsyeriAdres, "Alikahya Mah. Gül Sok. No:5 İzmit/Kocaeli"),
            (Ek16AlanAdlari.YurtdisiStaj, "H"),
            (Ek16AlanAdlari.StajBaslama, "15.03.2027"),
            (Ek16AlanAdlari.StajBitis, "15.04.2027"),
            // 15.03.2027 - 15.04.2027 arası hesaplanan iş günü 24; kural belgedeki sayıyla karşılaştırır.
            (Ek16AlanAdlari.StajGunSayisi, "24"),
            (Ek16AlanAdlari.HaftaSonu, "H"),
            (Ek16AlanAdlari.CalisanSayisi, "25"),
            (Ek16AlanAdlari.UcretAliyor, "H"),

            // İŞVEREN VEYA YETKİLİNİN bölümü
            (Ek16AlanAdlari.YetkiliAdSoyad, "Ali Veli"),
            (Ek16AlanAdlari.YetkiliGorev, "Genel Müdür"),
            (Ek16AlanAdlari.YetkiliEposta, "ali@ornek.com"),
            (Ek16AlanAdlari.YetkiliTelefon, "+90 532 111 11 11")
        };

        var alanlar = ornekler.Select(o => new OcrAlani
        {
            Ad = o.Ad,
            // Boş belge senaryosunda hepsi boş; faks her durumda boş.
            Deger = bosBelge ? "" : o.Deger,
            Guven = bosBelge || o.Deger == "" ? null : 0.99
        }).ToList();

        var sonuc = new OcrSonucu
        {
            Basarili = true,
            Saglayici = "Sahte",
            HamMetin = bosBelge
                ? ""
                : string.Join("\n", alanlar.Select(a => $"{a.Ad}: {a.Deger}")),
            Alanlar = alanlar,

            // Öğrenci ve danışman onayı BOŞ olmalı (şartname 6.4), işveren kısmı tamamen dolu olmalı.
            OgrenciOnayiDolu = false,
            DanismanOnayiDolu = false,
            IsverenImzasiVar = !bosBelge,
            IsverenKasesiVar = !bosBelge,
            IsverenBilgileriDolu = !bosBelge
        };

        return Task.FromResult(sonuc);
    }
}
