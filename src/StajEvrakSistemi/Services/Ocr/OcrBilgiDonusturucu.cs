using System.Globalization;
using System.Text.RegularExpressions;
using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Services.Ocr;

// OCR'ın belgeden okuduğu alanları, doğrulama kurallarının anladığı
// Ek16BasvuruBilgileri nesnesine çevirir.
//
// NEDEN GEREKLİ?
// Vize döneminde yazdığımız kurallar (telefon, TC kimlik, staj günü, onay ...)
// öğrencinin web formundan gelen Ek16BasvuruBilgileri üzerinde çalışıyor.
// OCR ise belgeden "Ad Soyad -> Saadet Azra AYDIN" gibi alan listesi üretiyor.
// Bu sınıf iki dünya arasındaki köprü: OCR alanlarını Ek16BasvuruBilgileri'ne
// çevirdikten sonra AYNI kuralları belgenin kendisi için de çalıştırabiliriz.
public static class OcrBilgiDonusturucu
{
    // teslimTarihi: Gerçek Ek-16 formunda "Evrak Teslim Tarihi" alanı yok.
    // Bu yüzden belgenin sisteme yüklendiği günü teslim tarihi sayıyoruz.
    public static Ek16BasvuruBilgileri Donustur(OcrSonucu ocr, DateTime teslimTarihi)
    {
        // Verilen adlı alanın değerini getirir; alan yoksa boş döner.
        string Al(string ad) =>
            ocr.Alanlar.FirstOrDefault(a => a.Ad == ad)?.Deger?.Trim() ?? "";

        var bilgi = new Ek16BasvuruBilgileri();

        bilgi.AdSoyad = Al(Ek16AlanAdlari.AdSoyad);
        bilgi.Adres = Al(Ek16AlanAdlari.Adres);
        bilgi.OgretimYili = Al(Ek16AlanAdlari.OgretimYili);
        bilgi.Faks = Al(Ek16AlanAdlari.IsyeriFaks);
        bilgi.TeslimTarihi = teslimTarihi.Date;

        // Formda "T.C. Kimlik No / Uyruğu" tek hücre. Sadece numara yazılıyor,
        // uyruk ayrıca yazılmıyor: 99 ile başlıyorsa yabancı, değilse T.C. sayıyoruz.
        string kimlikHucresi = Al(Ek16AlanAdlari.KimlikUyruk);
        var kimlik = Regex.Match(kimlikHucresi, @"\d{11}");
        bilgi.KimlikNo = kimlik.Success ? kimlik.Value : kimlikHucresi;
        bilgi.Uyruk = bilgi.KimlikNo.StartsWith("99", StringComparison.Ordinal) ? "Yabanci" : "TC";

        // Formda "E-posta / Telefon" da tek hücre: ikisini ayırıyoruz.
        EpostaTelefonAyir(Al(Ek16AlanAdlari.EpostaTelefon), out string eposta, out string telefon);
        bilgi.Eposta = eposta;
        bilgi.Telefon = telefon;

        // Tarihler ve sayılar: OCR hepsini metin olarak okur, burada gerçek tipe çeviriyoruz.
        bilgi.StajBaslangicTarihi = TarihOku(Al(Ek16AlanAdlari.StajBaslama));
        bilgi.StajBitisTarihi = TarihOku(Al(Ek16AlanAdlari.StajBitis));
        bilgi.MuhendisSayisi = TamSayiOku(Al(Ek16AlanAdlari.MuhendisSayisi));
        bilgi.BelgedekiStajGunSayisi = OndalikOku(Al(Ek16AlanAdlari.StajGunSayisi));

        // Çalışma günleri: Formda sadece "Hafta sonu çalışılıyor mu? (E/H)" soruluyor.
        // Hafta içi (Pzt-Cuma) her zaman çalışılıyor sayıyoruz; "E" ise Cumartesi ve
        // Pazar'ı da ekliyoruz. Böylece StajGunuKurali günleri doğru sayabilir.
        bilgi.Pazartesi = true;
        bilgi.Sali = true;
        bilgi.Carsamba = true;
        bilgi.Persembe = true;
        bilgi.Cuma = true;

        bool haftaSonuCalisiliyor =
            Al(Ek16AlanAdlari.HaftaSonu).StartsWith("E", StringComparison.OrdinalIgnoreCase);
        bilgi.Cumartesi = haftaSonuCalisiliyor;
        bilgi.Pazar = haftaSonuCalisiliyor;

        // İmza / kaşe / onay bilgileri OCR'dan hazır geliyor.
        // "== true" kullanıyoruz: null (tespit edilemedi) false gibi davranır.
        bilgi.OgrenciOnayiVar = ocr.OgrenciOnayiDolu == true;
        bilgi.DanismanOnayiVar = ocr.DanismanOnayiDolu == true;
        bilgi.IsverenBilgileriDolu = ocr.IsverenBilgileriDolu == true;
        bilgi.IsverenImzasiVar = ocr.IsverenImzasiVar == true;
        bilgi.IsverenKasesiVar = ocr.IsverenKasesiVar == true;

        // MuhendisMezunBolumu formda yok; boş bırakıyoruz.
        // (Mühendis sayısı 5'ten azsa MuhendisKurali bu yüzden uyarı verir, şartnameye uygun.)

        return bilgi;
    }

    // "saadet@gmail.com 0 507 067 53 22" -> eposta + "+90 507 067 53 22"
    public static void EpostaTelefonAyir(string hucre, out string eposta, out string telefon)
    {
        eposta = "";
        string kalan = hucre;

        // E-posta, içinde @ olan boşluksuz parçadır.
        var epostaEslesmesi = Regex.Match(hucre, @"[^\s@]+@[^\s@]+\.[^\s@]+");
        if (epostaEslesmesi.Success)
        {
            eposta = epostaEslesmesi.Value;
            kalan = hucre.Replace(eposta, "");
        }

        // Kalan kısımdan sadece rakamları alıyoruz: "0 507 067 53 22" -> "05070675322"
        string rakamlar = Regex.Replace(kalan, @"\D", "");

        // Başındaki 0 ya da 90'ı atıp 10 haneli numaraya iniyoruz.
        if (rakamlar.Length == 11 && rakamlar.StartsWith('0'))
        {
            rakamlar = rakamlar[1..];
        }
        else if (rakamlar.Length == 12 && rakamlar.StartsWith("90", StringComparison.Ordinal))
        {
            rakamlar = rakamlar[2..];
        }

        // 10 haneye indiyse kuralın beklediği "+90 555 123 45 67" biçimine koyuyoruz.
        // (Belgeye "0 507 ..." diye yazılması hata sayılmıyor; asıl önemli olan numaranın
        // geçerli olması. Hane sayısı tutmuyorsa ham metni bırakıyoruz, kural hata verir.)
        telefon = rakamlar.Length == 10
            ? $"+90 {rakamlar[..3]} {rakamlar[3..6]} {rakamlar[6..8]} {rakamlar[8..10]}"
            : kalan.Trim();
    }

    // "01.07.2026" gibi bir metni tarihe çevirir; çeviremezse null.
    private static DateTime? TarihOku(string metin)
    {
        // Metnin içinden gün.ay.yıl kalıbını ayıklıyoruz (etrafta başka yazı olabilir).
        var eslesme = Regex.Match(metin, @"\d{1,2}[./-]\d{1,2}[./-]\d{4}");
        if (!eslesme.Success)
        {
            return null;
        }

        string[] bicimler = { "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy" };

        return DateTime.TryParseExact(
            eslesme.Value, bicimler, CultureInfo.InvariantCulture, DateTimeStyles.None, out var tarih)
            ? tarih
            : null;
    }

    // "53" -> 53. Okunamazsa 0 (MuhendisKurali "en az 1 mühendis" hatasını verir).
    private static int TamSayiOku(string metin)
    {
        var eslesme = Regex.Match(metin, @"\d+");
        return eslesme.Success && int.TryParse(eslesme.Value, out int sayi) ? sayi : 0;
    }

    // "25 İŞ GÜNÜ" -> 25 (ondalıklı yazılırsa "12,5" da çalışır). Okunamazsa null.
    private static decimal? OndalikOku(string metin)
    {
        var eslesme = Regex.Match(metin, @"\d+(?:[.,]\d+)?");
        if (!eslesme.Success)
        {
            return null;
        }

        string temiz = eslesme.Value.Replace(',', '.');

        return decimal.TryParse(temiz, NumberStyles.Number, CultureInfo.InvariantCulture, out var sayi)
            ? sayi
            : null;
    }
}
