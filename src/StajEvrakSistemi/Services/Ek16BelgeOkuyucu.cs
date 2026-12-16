using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using StajEvrakSistemi.Services.Ocr;

namespace StajEvrakSistemi.Services;

public static class Ek16BelgeOkuyucu
{
    private static readonly (string Alan, string Etiket)[] Alanlar =
    [
        ("Ad Soyad", @"Ad[ıi]?\s*(?:ve\s*|/\s*)?Soyad[ıi]?"),
        ("E-posta", @"E\s*[- ]?\s*posta"),
        ("Öğrenci No", @"Öğrenci\s*(?:Numarası|No\.?)"),
        ("Telefon", @"Telefon(?:\s*No\.?)?"),
        ("Kimlik Numarası", @"(?:T\.?\s*C\.?\s*)?Kimlik\s*(?:Numarası|No\.?)"),
        ("Evrak Teslim Tarihi", @"(?:Evrak\s*)?Teslim\s*Tarihi"),
        ("Staj Başlangıç Tarihi", @"Staj\s*Başlangıç\s*Tarihi"),
        ("Staj Bitiş Tarihi", @"Staj\s*Bitiş\s*Tarihi")
    ];

    // Belge bilgilerini önce OCR sonucundan okur; OCR sonucu yoksa eski yönteme (metin katmanı) döner.
    // Neden: Taranmış/fotoğraflı Ek-16'da metin katmanı yoktur, eski yöntem boş sözlük döndürür.
    // OCR arka planda çalıştığı için yüklemeden hemen sonra sonuç henüz hazır olmayabilir;
    // o durumda sayfa birkaç saniye sonra yenilenince veriler gelir.
    public static async Task<Dictionary<string, string>> OkuOcrIleAsync(string yol)
    {
        var ocr = await OcrSonucDeposu.OkuAsync(yol);

        if (ocr is { Basarili: true })
        {
            var sozluk = OcrSonucundanSozluk(ocr);

            if (sozluk.Count > 0)
            {
                return sozluk;
            }
        }

        return Oku(yol);
    }

    // OCR alanlarını, kontrol ekranlarının beklediği anahtarlara ("Ad Soyad", "E-posta" ...) çevirir.
    private static Dictionary<string, string> OcrSonucundanSozluk(OcrSonucu ocr)
    {
        var sozluk = new Dictionary<string, string>();

        string Al(string ad) => ocr.Alanlar.FirstOrDefault(a => a.Ad == ad)?.Deger?.Trim() ?? "";

        void Ekle(string anahtar, string deger)
        {
            if (!string.IsNullOrWhiteSpace(deger))
            {
                sozluk[anahtar] = deger;
            }
        }

        Ekle("Ad Soyad", Al(Ek16AlanAdlari.AdSoyad));
        Ekle("Öğrenci No", Al(Ek16AlanAdlari.OgrenciNo));
        Ekle("Staj Başlangıç Tarihi", Al(Ek16AlanAdlari.StajBaslama));
        Ekle("Staj Bitiş Tarihi", Al(Ek16AlanAdlari.StajBitis));

        // Formda "T.C. Kimlik No / Uyruğu" tek hücre: içindeki 11 haneli sayıyı alıyoruz.
        string kimlikHucresi = Al(Ek16AlanAdlari.KimlikUyruk);
        var kimlik = Regex.Match(kimlikHucresi, @"\d{11}");
        Ekle("Kimlik Numarası", kimlik.Success ? kimlik.Value : kimlikHucresi);

        // Formda "E-posta / Telefon" da tek hücre: önce e-postayı ayırıp kalanı telefon sayıyoruz.
        string epostaTelefon = Al(Ek16AlanAdlari.EpostaTelefon);
        var eposta = Regex.Match(epostaTelefon, @"[^\s@]+@[^\s@]+\.[^\s@]+");

        if (eposta.Success)
        {
            Ekle("E-posta", eposta.Value);
            epostaTelefon = epostaTelefon.Replace(eposta.Value, "");
        }

        // Telefonu "+90" ile başlayan biçime getiriyoruz ("0 507 ..." -> "+90507...").
        // Kontrol ekranları karşılaştırırken sadece rakamlara baktığı için biçim farkı sorun olmaz.
        string rakamlar = Regex.Replace(epostaTelefon, @"\D", "");

        if (rakamlar.Length == 11 && rakamlar.StartsWith('0'))
        {
            Ekle("Telefon", "+90" + rakamlar[1..]);
        }
        else if (rakamlar.Length == 10)
        {
            Ekle("Telefon", "+90" + rakamlar);
        }
        else
        {
            Ekle("Telefon", rakamlar);
        }

        return sozluk;
    }

    public static bool FormatGecerli(Stream akim, string uzanti)
    {
        Span<byte> baslik = stackalloc byte[8];
        if (akim.ReadAtLeast(baslik, baslik.Length, false) < baslik.Length)
        {
            return false;
        }

        return uzanti switch
        {
            ".pdf" => baslik.StartsWith("%PDF-"u8),
            ".png" => baslik.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            ".jpg" or ".jpeg" => baslik.StartsWith(new byte[] { 255, 216, 255 }),
            ".doc" => baslik.SequenceEqual(new byte[] { 208, 207, 17, 224, 161, 177, 26, 225 }),
            ".docx" => baslik.StartsWith("PK\u0003\u0004"u8) && WordBelgesiMi(akim),
            _ => false
        };
    }

    private static bool WordBelgesiMi(Stream akim)
    {
        if (!akim.CanSeek)
        {
            return false;
        }

        akim.Position = 0;

        try
        {
            using var zip = new ZipArchive(akim, ZipArchiveMode.Read, leaveOpen: true);
            return zip.GetEntry("word/document.xml") is { Length: > 0 and <= 2_000_000 };
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    public static Dictionary<string, string> Oku(string yol)
    {
        string metin = Path.GetExtension(yol).ToLowerInvariant() switch
        {
            ".pdf" => PdfMetni(yol),
            ".docx" => WordMetni(yol),
            _ => ""
        };

        return MetindenAlanlariAyir(metin);
    }

    // Alan adları (OCR servisleri de aynı adları kullansın diye dışarı açık).
    public static IEnumerable<string> AlanAdlari => Alanlar.Select(a => a.Alan);

    // Düz metindeki "Etiket: değer" satırlarını bulup alan sözlüğüne çevirir.
    // PDF/Word metni de, OCR'ın okuduğu metin de aynı yöntemle ayrıştırılır.
    public static Dictionary<string, string> MetindenAlanlariAyir(string metin)
    {
        var degerler = new Dictionary<string, string>();
        var etiketler = string.Join("|", Alanlar.Select(a => a.Etiket));

        foreach (var (alan, etiket) in Alanlar)
        {
            var eslesme = Regex.Match(
                metin,
                $@"(?:^|\s)(?:{etiket})[ \t]*[:：]?[ \t]*([^\r\n]+?)(?=[ \t]+(?:{etiketler})[ \t]*[:：]|\r?\n|$)",
                RegexOptions.IgnoreCase | RegexOptions.Multiline,
                TimeSpan.FromSeconds(1));

            if (eslesme.Success && !string.IsNullOrWhiteSpace(eslesme.Groups[1].Value))
            {
                degerler[alan] = eslesme.Groups[1].Value.Trim();
            }
        }

        return degerler;
    }

    private static string PdfMetni(string yol)
    {
        using var belge = PdfDocument.Open(yol);

        return string.Join("\n", belge.GetPages().Take(10)
            .Select(sayfa => ContentOrderTextExtractor.GetText(sayfa)));
    }

    private static string WordMetni(string yol)
    {
        using var zip = ZipFile.OpenRead(yol);
        var belge = zip.GetEntry("word/document.xml");

        if (belge is null || belge.Length > 2_000_000)
        {
            return "";
        }

        using var akim = belge.Open();
        using var okuyucu = XmlReader.Create(akim, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            MaxCharactersInDocument = 2_000_000
        });

        XNamespace word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var xml = XDocument.Load(okuyucu);

        return string.Join("\n", xml.Descendants(word + "p")
            .Select(p => string.Concat(p.Descendants(word + "t").Select(t => t.Value))));
    }
}