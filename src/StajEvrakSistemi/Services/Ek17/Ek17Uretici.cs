using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using StajEvrakSistemi.Services.Ocr;

namespace StajEvrakSistemi.Services.Ek17;

// Ek-17 "Staj Başvuru Listesi"nin bir satırı (tabloda bir öğrenci).
// Sütunlar, hocaların verdiği Ek-17 şablonundaki sütunlarla aynı sırada.
public record Ek17Satiri(
    string Ad,
    string Soyad,
    string TcNoUyruk,
    string DogumTarihi,
    string SaglikYardimi,
    string StajBaslangic,
    string StajBitis,
    string GunSayisi,
    string DevamEtmedigiGunler,
    string YurtdisiStaji,
    string IsletmeAdiAdresi);

// Tamamlanan başvurulardan Ek-17 Excel dosyasını (şartname 4.7) üretir.
//
// Kocaeli Üniversitesi bölümleri Ek-17'yi Excel olarak ister ("EK-16 pdf ve EK-17 excel formatında"),
// o yüzden .xlsx üretiyoruz. Kütüphane: ClosedXML (Excel dosyası yazmak için).
// Düzen, hocaların verdiği MF-OGR-EK-17 şablonunu izler:
//   başlık satırları -> Öğrenci / Staj / İşletme grup başlıkları -> sütun başlıkları -> 17+ satır
//   -> dipnotlar -> Tarih, Düzenleyenin Adı-Soyadı, Telefon, İmza.
public static class Ek17Uretici
{
    private static readonly CultureInfo Tr = new("tr-TR");

    // Şablonda tablo 17 satırlık; öğrenci sayısı azsa boş numaralı satırlarla tamamlanır.
    private const int EnAzSatir = 17;

    // Başvurunun bilgi sözlüğünden (BasvuruBilgiToplayici) tablo satırı oluşturur.
    public static Ek17Satiri SatirOlustur(IReadOnlyDictionary<string, string> bilgi)
    {
        string Al(string ad) => bilgi.TryGetValue(ad, out var deger) ? deger : "";

        // Şablon dipnotu: 99 ile başlayan T.C. numaraları yabancı uyrukludur, uyruk da yazılır.
        string tc = Al(BilgiAnahtarlari.TcNo);
        string tcNoUyruk = tc.StartsWith("99", StringComparison.Ordinal) && Al(BilgiAnahtarlari.Uyruk) != ""
            ? $"{tc} / {Al(BilgiAnahtarlari.Uyruk)}"
            : tc;

        return new Ek17Satiri(
            Al(BilgiAnahtarlari.Ad),
            Al(BilgiAnahtarlari.Soyad),
            tcNoUyruk,
            Al(Ek16AlanAdlari.DogumTarihi),
            Al(Ek16AlanAdlari.SaglikYardimi),
            Al(Ek16AlanAdlari.StajBaslama),
            Al(Ek16AlanAdlari.StajBitis),
            Al(Ek16AlanAdlari.StajGunSayisi),
            "", // "Devam Etmediği Günler": staj başlamadan önceki başvuru listesinde boş bırakılır
            Al(Ek16AlanAdlari.YurtdisiStaj),
            Al(BilgiAnahtarlari.IsletmeAdiAdresi));
    }

    // Tüm öğrenciler aynı bölümdense "BİLGİSAYAR MÜHENDİSLİĞİ BÖLÜMÜ" başlığı üretir;
    // karışıksa şablondaki gibi noktalı bırakır ki elle doldurulabilsin.
    public static string BolumMetni(IEnumerable<string?> bolumler)
    {
        var farkli = bolumler
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Select(b => b!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (farkli.Count != 1)
        {
            return "…………… MÜHENDİSLİĞİ BÖLÜMÜ";
        }

        // "Bilgisayar Mühendisliği" -> "BİLGİSAYAR"; şablon zaten "… MÜHENDİSLİĞİ BÖLÜMÜ" ile bitiyor.
        string ad = Regex.Replace(farkli[0], @"\s*M[üu]hendisli[ğg]i\s*$", "", RegexOptions.IgnoreCase);
        return $"{ad.ToUpper(Tr)} MÜHENDİSLİĞİ BÖLÜMÜ";
    }

    // Öğretim yılı OCR'da "2026-2027 Bahar" gibi gelir; "2026-2027" kısmını alır.
    public static string DonemMetni(IEnumerable<string?> ogretimYillari)
    {
        var yillar = ogretimYillari
            .Select(y => Regex.Match(y ?? "", @"\d{4}\s*[-/]\s*\d{4}"))
            .Where(m => m.Success)
            .Select(m => Regex.Replace(m.Value, @"\s*/\s*", "-").Replace(" ", ""))
            .Distinct()
            .ToList();

        return yillar.Count == 1 ? yillar[0] : "……-……";
    }

    public static byte[] Uret(
        IReadOnlyList<Ek17Satiri> satirlar,
        string bolumMetni,
        string donemMetni,
        string duzenleyenAdSoyad,
        string telefon,
        DateTime tarih)
    {
        using var kitap = new XLWorkbook();
        var sayfa = kitap.Worksheets.Add("Ek-17");

        const int sonSutun = 12;

        // Sütun genişlikleri (A..L)
        double[] genislikler = { 6, 16, 16, 20, 13, 11, 13, 13, 11, 13, 12, 45 };
        for (int i = 0; i < genislikler.Length; i++)
        {
            sayfa.Column(i + 1).Width = genislikler[i];
        }

        // --- Başlık satırları ---
        BirlesikHucre(sayfa, 1, 1, sonSutun, $"KOCAELİ ÜNİVERSİTESİ {bolumMetni}", kalin: true, punto: 14);
        BirlesikHucre(sayfa, 2, 1, sonSutun, $"{donemMetni} EĞİTİM ÖĞRETİM DÖNEMİ STAJ BAŞVURU LİSTESİ", kalin: true, punto: 11);

        // --- Grup başlıkları ---
        BirlesikHucre(sayfa, 3, 1, 6, "Öğrenci Bilgileri", kalin: true);
        BirlesikHucre(sayfa, 3, 7, 11, "Staj Bilgileri", kalin: true);
        BirlesikHucre(sayfa, 3, 12, 12, "İşletme Bilgileri", kalin: true);

        // --- Sütun başlıkları ---
        string[] basliklar =
        {
            "Sıra No", "Adı", "Soyadı", "* T.C. No / Uyruğu", "Doğum Tarihi", "**Sağlık Yardım Statüsü",
            "Staj Başlangıç Tarihi", "Staj Bitiş Tarihi", "Staj Yaptığı Gün Sayısı", "Devam Etmediği Günler",
            "***Yurtdışı Stajı mı? (E/H)", "İşletme Adı-Adresi"
        };

        for (int i = 0; i < basliklar.Length; i++)
        {
            sayfa.Cell(4, i + 1).Value = basliklar[i];
        }

        var baslikAraligi = sayfa.Range(4, 1, 4, sonSutun);
        baslikAraligi.Style.Font.Bold = true;
        baslikAraligi.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        baslikAraligi.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        baslikAraligi.Style.Alignment.WrapText = true;
        sayfa.Row(4).Height = 45;

        // --- Veri satırları ---
        int satirSayisi = Math.Max(EnAzSatir, satirlar.Count);
        int ilkVeriSatiri = 5;

        for (int i = 0; i < satirSayisi; i++)
        {
            int r = ilkVeriSatiri + i;
            sayfa.Cell(r, 1).Value = (i + 1).ToString();

            if (i >= satirlar.Count)
            {
                continue;
            }

            var s = satirlar[i];
            string[] degerler =
            {
                s.Ad, s.Soyad, s.TcNoUyruk, s.DogumTarihi, s.SaglikYardimi, s.StajBaslangic,
                s.StajBitis, s.GunSayisi, s.DevamEtmedigiGunler, s.YurtdisiStaji, s.IsletmeAdiAdresi
            };

            // Her şeyi METİN olarak yazıyoruz: 11 haneli T.C. no Excel'de "1E+10" gibi bozulmasın,
            // tarihler de olduğu gibi kalsın.
            for (int c = 0; c < degerler.Length; c++)
            {
                sayfa.Cell(r, c + 2).Value = degerler[c];
            }
        }

        int sonVeriSatiri = ilkVeriSatiri + satirSayisi - 1;

        // Tablo çerçevesi ve hizalama
        var tablo = sayfa.Range(1, 1, sonVeriSatiri, sonSutun);
        tablo.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        tablo.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        var veri = sayfa.Range(ilkVeriSatiri, 1, sonVeriSatiri, sonSutun);
        veri.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        veri.Style.Alignment.WrapText = true;
        sayfa.Range(ilkVeriSatiri, 1, sonVeriSatiri, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sayfa.Range(ilkVeriSatiri, 4, sonVeriSatiri, 11).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        // --- Dipnotlar (şablondaki metinler) ---
        int dipnot = sonVeriSatiri + 1;
        BirlesikHucre(sayfa, dipnot, 1, sonSutun, "* 99 ile başlayan T.C. Numaraları Yabancı Uyruk olup, uyruk bilgisinin yazılması gerekmektedir.", italik: true, kenarlik: false);
        BirlesikHucre(sayfa, dipnot + 1, 1, sonSutun, "**Ek-16 formunda öğrencinin işaretlediği rakam yazılacaktır. (25 Yaşından Gün Almış Erkek Öğrenciler 6 nolu Sağlık Statüsünü İşaretler)", italik: true, kenarlik: false);
        BirlesikHucre(sayfa, dipnot + 2, 1, sonSutun, "*** E İse Öğrenci Kendi İmkanlarıyla SGK Yaptırır", italik: true, kenarlik: false);

        // --- Alt bilgi: tarih, düzenleyen, telefon, imza ---
        int alt = dipnot + 4;
        sayfa.Cell(alt, 2).Value = $"Tarih : {tarih:dd.MM.yyyy}";
        sayfa.Cell(alt + 1, 2).Value = $"Düzenleyenin Adı-Soyadı: {duzenleyenAdSoyad}";
        sayfa.Cell(alt + 2, 2).Value = $"Telefon : {telefon}";
        sayfa.Cell(alt, 10).Value = "İmza:";
        sayfa.Range(alt, 2, alt + 2, 2).Style.Font.Bold = true;
        sayfa.Cell(alt + 4, 1).Value = "MF-OGR-EK-17";
        sayfa.Cell(alt + 4, 1).Style.Font.FontSize = 8;

        // --- Yazdırma: A4 yatay, tek sayfa genişliği ---
        sayfa.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sayfa.PageSetup.PaperSize = XLPaperSize.A4Paper;
        sayfa.PageSetup.FitToPages(1, 0);

        using var akim = new MemoryStream();
        kitap.SaveAs(akim);
        return akim.ToArray();
    }

    // Yan yana birkaç hücreyi birleştirip içine metin yazar (başlıklar için).
    private static void BirlesikHucre(
        IXLWorksheet sayfa, int satir, int ilkSutun, int sonSutun, string metin,
        bool kalin = false, bool italik = false, double punto = 10, bool kenarlik = true)
    {
        sayfa.Cell(satir, ilkSutun).Value = metin;

        var aralik = sayfa.Range(satir, ilkSutun, satir, sonSutun);
        aralik.Merge();
        aralik.Style.Font.Bold = kalin;
        aralik.Style.Font.Italic = italik;
        aralik.Style.Font.FontSize = punto;
        aralik.Style.Alignment.Horizontal = kenarlik
            ? XLAlignmentHorizontalValues.Center
            : XLAlignmentHorizontalValues.Left;
        aralik.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
    }
}
