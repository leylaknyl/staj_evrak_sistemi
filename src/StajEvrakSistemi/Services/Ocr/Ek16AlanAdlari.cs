namespace StajEvrakSistemi.Services.Ocr;

// Gerçek Ek-16 formundaki alanların sistemdeki SABİT adları.
// Sahte servis de Azure servisi de bu adları kullanır; doğrulama kuralları
// (ör. "boş alan var mı?") OcrSonucu.Alanlar içinde bu adlarla arama yapar.
// Adı tek yerde tuttuğumuz için bir yazım hatası her yerde birden düzelir.
public static class Ek16AlanAdlari
{
    // ---- ÖĞRENCİNİN bölümü ----
    public const string KimlikUyruk = "Kimlik No / Uyruk";
    public const string AdSoyad = "Ad Soyad";
    public const string DogumTarihi = "Doğum Tarihi";
    public const string OgrenciNo = "Öğrenci No";
    public const string Adres = "İkametgâh Adresi";
    public const string Bolum = "Bölüm";
    public const string OncekiStajGunu = "Daha Önce Yapılan Staj Gün Sayısı";
    public const string OgretimYili = "Öğretim Yılı";
    public const string EpostaTelefon = "E-posta / Telefon";
    // Seçilen seçeneğin numarası ("1".."6"), hiçbiri işaretli değilse boş
    public const string SaglikYardimi = "Sağlık Yardım Statüsü";

    // ---- STAJ YAPILAN YERİN bölümü ----
    public const string IsyeriAdi = "İşyeri Adı";
    public const string HizmetAlani = "Hizmet Alanı";
    public const string IsyeriTelefon = "İşyeri Telefon";
    public const string IsyeriFaks = "İşyeri Faks";   // boş bırakılabilir
    public const string IsyeriEposta = "İşyeri E-posta";
    public const string IsyeriWeb = "İşyeri Web Adresi";
    public const string MuhendisSayisi = "Mühendis Sayısı";
    public const string IsyeriAdres = "İşyeri Adresi";
    public const string YurtdisiStaj = "Yurtdışı Staj (E/H)";
    public const string StajBaslama = "Staj Başlama Tarihi";
    public const string StajBitis = "Staj Bitiş Tarihi";
    public const string StajGunSayisi = "Staj Gün Sayısı";
    public const string HaftaSonu = "Hafta Sonu Çalışılıyor mu (E/H)";
    public const string CalisanSayisi = "Çalışan Sayısı";
    public const string UcretAliyor = "Ücret Alıyor mu (E/H)";

    // ---- İŞVEREN VEYA YETKİLİNİN bölümü ----
    public const string YetkiliAdSoyad = "Yetkili Ad Soyad";
    public const string YetkiliGorev = "Yetkili Görev / Unvan";
    public const string YetkiliEposta = "Yetkili E-posta";
    public const string YetkiliTelefon = "Yetkili Telefon";

    // İşveren kısmı "tamamen dolu" sayılması için dolu olması gereken alanlar.
    // Faks bilerek yok: şartnameye göre boş bırakılabilir (6.1).
    public static readonly string[] IsverenZorunlu =
    {
        IsyeriAdi, HizmetAlani, IsyeriTelefon, IsyeriEposta, IsyeriWeb,
        MuhendisSayisi, IsyeriAdres, YurtdisiStaj, StajBaslama, StajBitis,
        StajGunSayisi, HaftaSonu, CalisanSayisi, UcretAliyor,
        YetkiliAdSoyad, YetkiliGorev, YetkiliEposta, YetkiliTelefon
    };
}
