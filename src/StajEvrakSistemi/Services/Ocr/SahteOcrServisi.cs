namespace StajEvrakSistemi.Services.Ocr;

// Gerçek OCR anahtarı yokken sistemi test etmek için sahte servis.
// IOcrServisi arayüzünü uygular (ÇOK BİÇİMLİLİK - Polymorphism): Azure yerine
// bu sınıf takılabilir ve sistem aynı şekilde çalışır.
//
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

        // Ek16BelgeOkuyucu'daki alan adlarıyla aynı olmalı.
        var alanlar = new (string Ad, string Deger)[]
        {
            ("Ad Soyad", "Test Öğrenci"),
            ("E-posta", "test@ogrenci.edu.tr"),
            ("Öğrenci No", "250229999"),
            ("Telefon", "+90 532 000 00 00"),
            ("Kimlik Numarası", "10000000146"),
            ("Evrak Teslim Tarihi", "01.02.2026"),
            ("Staj Başlangıç Tarihi", "15.03.2026"),
            ("Staj Bitiş Tarihi", "15.04.2026")
        };

        var sonuc = new OcrSonucu
        {
            Basarili = true,
            Saglayici = "Sahte",
            HamMetin = bosBelge ? "" : string.Join("\n", alanlar.Select(a => $"{a.Ad}: {a.Deger}")),
            Alanlar = alanlar.Select(a => new OcrAlani
            {
                Ad = a.Ad,
                Deger = bosBelge ? "" : a.Deger,
                Guven = bosBelge ? null : 0.99
            }).ToList(),

            // Öğrenci ve danışman onayı BOŞ olmalı (şartname 6.4), işveren kısmı dolu olmalı.
            OgrenciOnayiDolu = false,
            DanismanOnayiDolu = false,
            IsverenImzasiVar = !bosBelge,
            IsverenKasesiVar = !bosBelge
        };

        return Task.FromResult(sonuc);
    }
}
