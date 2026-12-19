using StajEvrakSistemi.Services.Ocr;

namespace StajEvrakSistemi.Services.GoogleForm;

// Google Form'daki sütun (soru) başlıkları ile bizim bilgi adlarımız arasındaki eşleşme tablosu.
//
// Şartname 4.6'daki sütun listesi boştu; hocaların verdiği cevap şöyle:
//   "Google Form'da istenen bilgiler, Ek-17 formunda istenen bilgilere ek olarak
//    öğrenci numarası, öğrencinin iletişim numarası ve e-posta adresidir."
// Bu yüzden Ek-17'nin sütunları + öğrenci no + telefon + e-posta için olası başlık yazımlarını
// topluca tutuyoruz. Eşleştirmede harf büyüklüğü, Türkçe karakter ve noktalama önemsizdir
// ("Öğrenci No" = "ogrenci no").
// Yeni bir başlık yazımı çıkarsa yalnızca bu tabloya satır eklemek yeterlidir.
public static class FormSutunAdlari
{
    // anahtar: bizdeki bilgi adı, değer: formda bu bilgi için kullanılabilecek başlıklar
    public static readonly IReadOnlyDictionary<string, string[]> TakmaAdlar =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [Ek16AlanAdlari.AdSoyad] = new[] { "Adı Soyadı", "Adı ve Soyadı", "Ad Soyad", "İsim Soyisim", "Öğrencinin Adı Soyadı" },
            [BilgiAnahtarlari.Ad] = new[] { "Adı", "Ad", "Öğrenci Adı" },
            [BilgiAnahtarlari.Soyad] = new[] { "Soyadı", "Soyad", "Öğrenci Soyadı" },
            [BilgiAnahtarlari.TcNo] = new[] { "T.C. No", "T.C. Kimlik No", "T.C. Kimlik Numarası", "TC Kimlik No", "Kimlik No", "T.C. No / Uyruğu" },
            [BilgiAnahtarlari.Uyruk] = new[] { "Uyruğu", "Uyruk" },
            [Ek16AlanAdlari.DogumTarihi] = new[] { "Doğum Tarihi" },
            [Ek16AlanAdlari.SaglikYardimi] = new[] { "Sağlık Yardım Statüsü", "Sağlık Yardımı Statüsü", "Sağlık Statüsü" },
            [Ek16AlanAdlari.StajBaslama] = new[] { "Staj Başlangıç Tarihi", "Staj Başlama Tarihi" },
            [Ek16AlanAdlari.StajBitis] = new[] { "Staj Bitiş Tarihi" },
            [Ek16AlanAdlari.StajGunSayisi] = new[] { "Staj Yaptığı Gün Sayısı", "Staj Gün Sayısı", "Gün Sayısı" },
            [Ek16AlanAdlari.YurtdisiStaj] = new[] { "Yurtdışı Stajı mı? (E/H)", "Yurtdışı Stajı mı", "Yurt Dışı Stajı mı" },
            [BilgiAnahtarlari.IsletmeAdiAdresi] = new[] { "İşletme Adı-Adresi", "İşletme Adı / Adresi", "İşletme Adı ve Adresi", "İşletme Bilgileri" },
            [Ek16AlanAdlari.OgrenciNo] = new[] { "Öğrenci Numarası", "Öğrenci No", "Okul Numarası" },
            [BilgiAnahtarlari.Telefon] = new[] { "Öğrencinin İletişim Numarası", "İletişim Numarası", "Telefon Numarası", "Telefon", "Cep Telefonu" },
            [BilgiAnahtarlari.Eposta] = new[] { "Öğrencinin E-posta Adresi", "E-posta Adresi", "E-posta", "Eposta" },
            [Ek16AlanAdlari.Bolum] = new[] { "Bölüm", "Bölümü" },
        };

    // Toplanan bilgilere, formda aranabilecek tüm başlık yazımlarını da ekler (aynı değerle).
    public static Dictionary<string, string> Genislet(IReadOnlyDictionary<string, string> bilgiler)
    {
        var sonuc = new Dictionary<string, string>(bilgiler, StringComparer.OrdinalIgnoreCase);

        foreach (var (anahtar, basliklar) in TakmaAdlar)
        {
            if (!bilgiler.TryGetValue(anahtar, out var deger))
            {
                continue;
            }

            foreach (string baslik in basliklar)
            {
                sonuc.TryAdd(baslik, deger);
            }
        }

        return sonuc;
    }
}
