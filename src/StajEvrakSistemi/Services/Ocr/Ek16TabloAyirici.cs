using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StajEvrakSistemi.Services.Ocr;

// Tablo ayrıştırmasının sonucu.
public class Ek16TabloSonucu
{
    public List<OcrAlani> Alanlar { get; } = new();
    public bool? OgrenciOnayiDolu { get; set; }
    public bool? DanismanOnayiDolu { get; set; }
    public bool? IsverenImzaKaseDolu { get; set; }
    public bool? IsverenBilgileriDolu { get; set; }
}

// Azure'un "tables" çıktısından Ek-16 alanlarını çıkarır.
//
// Neden tablo? Gerçek Ek-16 bir TABLO formu: sol hücrede etiket ("ADI SOYADI"),
// hemen sağındaki hücrede öğrencinin yazdığı (el yazısı olabilir) değer var.
// Bu yüzden "Etiket: değer" biçiminde düz metin aramak yerine, etiket hücresini
// bulup bir sağındaki hücrenin içeriğini okuyoruz.
public static class Ek16TabloAyirici
{
    // anahtar: etiketin normalleştirilmiş hali (bkz. Normalle)
    // onek: true ise etiket hücresi bu anahtarı İÇERİYORSA eşleşir (uzun açıklamalı etiketler;
    //       taşan değer metni etiketin önüne eklenmiş olsa bile bulunur, örn. "İrHafta Sonu ..."),
    //       false ise hücre anahtarla TAMAMEN aynı olmalı (kısa etiketler; yanlış eşleşmeyi önler).
    private sealed record Etiket(string Anahtar, string Alan, bool Onek = false);

    // Bir tablo hücresi: konumu, kapladığı satır/sütun sayısı ve içeriği.
    private sealed record Hucre(int Satir, int Sutun, int SatirAralik, int SutunAralik, string Icerik)
    {
        // Karşılaştırma için normalleştirilmiş içerik (bir kez hesaplanır).
        public string Norm { get; } = Normalle(Icerik);
    }

    // 1. tablo: ÖĞRENCİNİN bilgileri
    private static readonly Etiket[] OgrenciEtiketleri =
    {
        new("TCKIMLIKNO", Ek16AlanAdlari.KimlikUyruk, true),
        new("ADISOYADI", Ek16AlanAdlari.AdSoyad),
        new("DOGUMTARIHI", Ek16AlanAdlari.DogumTarihi),
        new("OGRENCINUMARASI", Ek16AlanAdlari.OgrenciNo),
        new("IKAMETGAHADRESI", Ek16AlanAdlari.Adres),
        new("BOLUMU", Ek16AlanAdlari.Bolum),
        new("DAHAONCEYAPTIGISTAJGUNSAYISI", Ek16AlanAdlari.OncekiStajGunu),
        new("OGRETIMYILI", Ek16AlanAdlari.OgretimYili),
        new("EPOSTAADRESITELEFONNO", Ek16AlanAdlari.EpostaTelefon),
        new("SAGLIKYARDIMSTATUSU", Ek16AlanAdlari.SaglikYardimi, true)
    };

    // 2. tablo: STAJ YAPILAN YERİN bilgileri
    private static readonly Etiket[] IsyeriEtiketleri =
    {
        new("ADI", Ek16AlanAdlari.IsyeriAdi),
        new("HIZMETALANI", Ek16AlanAdlari.HizmetAlani),
        new("TELEFONNO", Ek16AlanAdlari.IsyeriTelefon),
        new("FAKSNO", Ek16AlanAdlari.IsyeriFaks),
        new("FAXNO", Ek16AlanAdlari.IsyeriFaks), // gerçek formda "Fax No" yazıyor
        new("EPOSTAADRESI", Ek16AlanAdlari.IsyeriEposta),
        new("WEBADRESI", Ek16AlanAdlari.IsyeriWeb),
        new("MUHENDISSAYISI", Ek16AlanAdlari.MuhendisSayisi),
        new("ADRESBILGISI", Ek16AlanAdlari.IsyeriAdres),
        new("YURTDISISTAJIMI", Ek16AlanAdlari.YurtdisiStaj, true),
        new("STAJBASLAMATARIHI", Ek16AlanAdlari.StajBaslama),
        new("STAJBITISTARIHI", Ek16AlanAdlari.StajBitis),
        new("STAJGUNSAYISI", Ek16AlanAdlari.StajGunSayisi),
        new("HAFTASONUCALISILIYORMU", Ek16AlanAdlari.HaftaSonu, true),
        new("CALISANSAYISI", Ek16AlanAdlari.CalisanSayisi),
        new("UCRETALIYORMU", Ek16AlanAdlari.UcretAliyor, true)
    };

    // 3. tablo: İŞVEREN VEYA YETKİLİNİN bilgileri
    private static readonly Etiket[] YetkiliEtiketleri =
    {
        new("ADISOYADI", Ek16AlanAdlari.YetkiliAdSoyad),
        new("GOREVUNVANI", Ek16AlanAdlari.YetkiliGorev),
        new("EPOSTAADRESI", Ek16AlanAdlari.YetkiliEposta),
        new("TELEFONNO", Ek16AlanAdlari.YetkiliTelefon)
    };

    // Azure'un analiz sonucundaki ("analyzeResult") tabloları okuyup alanları çıkarır.
    public static Ek16TabloSonucu Ayir(JsonElement analiz)
    {
        var sonuc = new Ek16TabloSonucu();

        if (!analiz.TryGetProperty("tables", out var tablolar) ||
            tablolar.ValueKind != JsonValueKind.Array)
        {
            return sonuc;
        }

        bool yetkiliTablosuVar = false;

        foreach (var tablo in tablolar.EnumerateArray())
        {
            var hucreler = HucreleriOku(tablo);

            // Tablonun hangisi olduğunu içindeki karakteristik etiketlerden anlıyoruz
            // (tabloların sırası değişse bile doğru çalışsın diye).
            string hepsi = string.Concat(hucreler.Select(h => h.Norm));

            if (hepsi.Contains("OGRENCINUMARASI"))
            {
                AlanlariOku(hucreler, OgrenciEtiketleri, sonuc);
            }
            else if (hepsi.Contains("HIZMETALANI"))
            {
                AlanlariOku(hucreler, IsyeriEtiketleri, sonuc);
            }
            else if (hepsi.Contains("GOREVUNVANI"))
            {
                AlanlariOku(hucreler, YetkiliEtiketleri, sonuc);
                sonuc.IsverenImzaKaseDolu = ImzaKaseDolu(hucreler);
                yetkiliTablosuVar = true;
            }
            else if (hepsi.Contains("BELGEUZERINDEKIBILGILERIN"))
            {
                OnaylariOku(hucreler, sonuc);
            }
        }

        if (yetkiliTablosuVar)
        {
            // Bazı belgelerde Azure "İmza / Kaşe" kutusunu tablonun parçası saymıyor, tablonun
            // dışında ayrı paragraflar olarak okuyor (el yazısı imza tek harf gibi çıkabiliyor).
            // Tabloda bulunamadıysa paragraflara bakıyoruz.
            if (sonuc.IsverenImzaKaseDolu is null)
            {
                sonuc.IsverenImzaKaseDolu = ImzaKaseParagraftan(analiz);
            }

            sonuc.IsverenBilgileriDolu = IsverenDoluMu(sonuc);
        }

        return sonuc;
    }

    // Tablonun tüm hücrelerini listeye çevirir.
    private static List<Hucre> HucreleriOku(JsonElement tablo)
    {
        var liste = new List<Hucre>();

        if (!tablo.TryGetProperty("cells", out var hucreler))
        {
            return liste;
        }

        foreach (var h in hucreler.EnumerateArray())
        {
            liste.Add(new Hucre(
                h.GetProperty("rowIndex").GetInt32(),
                h.GetProperty("columnIndex").GetInt32(),
                h.TryGetProperty("rowSpan", out var rs) ? rs.GetInt32() : 1,
                h.TryGetProperty("columnSpan", out var cs) ? cs.GetInt32() : 1,
                h.TryGetProperty("content", out var c) ? c.GetString() ?? "" : ""));
        }

        return liste;
    }

    // Her etiket için etiket hücresini bulur, bir sağındaki hücrenin içeriğini alan değeri yapar.
    private static void AlanlariOku(List<Hucre> hucreler, Etiket[] etiketler, Ek16TabloSonucu sonuc)
    {
        foreach (var etiket in etiketler)
        {
            var etiketHucresi = hucreler.FirstOrDefault(h => EtiketMi(h.Norm, etiket));

            if (etiketHucresi is null)
            {
                continue; // Bu etiket belgede bulunamadı
            }

            // Değer hücresi: aynı satırda, etiketin bitişiğindeki sütun
            // (etiket birden çok sütun kaplıyorsa kapladığı sütunlar atlanır).
            int hedefSutun = etiketHucresi.Sutun + etiketHucresi.SutunAralik;
            var degerHucresi = hucreler.FirstOrDefault(
                h => h.Satir == etiketHucresi.Satir && h.Sutun == hedefSutun);

            string ham = degerHucresi?.Icerik ?? "";

            // Sağlık statüsü bir yazı değil, işaretli kutu: seçilen numarayı alıyoruz.
            string deger = etiket.Alan == Ek16AlanAdlari.SaglikYardimi
                ? SecilenSecenek(ham)
                : Temizle(ham);

            sonuc.Alanlar.Add(new OcrAlani { Ad = etiket.Alan, Deger = deger });
        }
    }

    private static bool EtiketMi(string norm, Etiket etiket)
        => etiket.Onek ? norm.Contains(etiket.Anahtar, StringComparison.Ordinal) : norm == etiket.Anahtar;

    // İşveren imza/kaşe alanı: hücrede "İmza / Kaşe" etiketinden başka bir şey varsa dolu sayılır.
    // DİKKAT: Bu bir tahmindir. El yazısı imza OCR'da metin olarak çıkmayabilir; bu durumda
    // alan boş görünür. Daha güvenilir sonuç için sonra görüntü analizi eklenecek.
    private static bool? ImzaKaseDolu(List<Hucre> hucreler)
    {
        var imza = hucreler.FirstOrDefault(h => h.Norm.StartsWith("IMZAKASE", StringComparison.Ordinal));

        if (imza is null)
        {
            return null; // Hücre bulunamadı, bilemiyoruz
        }

        string kalan = Regex.Replace(
            imza.Icerik, @"[İIiı]mza\s*/\s*Ka[şs]e", "", RegexOptions.IgnoreCase);

        return !string.IsNullOrWhiteSpace(Temizle(kalan));
    }

    // YEDEK YOL: "İmza / Kaşe" tablonun dışında, ayrı paragraflar olarak okunmuşsa.
    // Azure'un okuma sırasına göre örnek:
    //   "İmza / Kaşe M"                 <- etiket + (varsa) el yazısı imzanın okunan hali
    //   "DEMO ELEKTRONİK SANAYİ ..."    <- kaşenin metni
    //   "ÖĞRENCİNİN ONAYI" ...          <- sonraki bölüm başlığı (burada dururuz)
    // Kural: etiketle aynı paragrafta ya da hemen ardındaki paragraflarda (tablo hücresi
    // olmayan ve bir bölüm başlığı olmayan) metin varsa imza/kaşe dolu sayılır.
    // Etiket hiç bulunamazsa null döneriz (bilemiyoruz).
    private static bool? ImzaKaseParagraftan(JsonElement analiz)
    {
        if (!analiz.TryGetProperty("paragraphs", out var paragraflar) ||
            paragraflar.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var liste = paragraflar.EnumerateArray()
            .Select(p => p.TryGetProperty("content", out var c) ? c.GetString() ?? "" : "")
            .ToList();

        int etiketSirasi = liste.FindIndex(
            p => Normalle(p).StartsWith("IMZAKASE", StringComparison.Ordinal));

        if (etiketSirasi < 0)
        {
            return null;
        }

        // 1) Etiketle aynı paragrafta fazladan bir şey var mı? ("İmza / Kaşe M" -> "M")
        string ayniParagraf = Regex.Replace(
            liste[etiketSirasi], @"[İIiı]mza\s*/\s*Ka[şs]e", "", RegexOptions.IgnoreCase);

        if (!string.IsNullOrWhiteSpace(Temizle(ayniParagraf)))
        {
            return true;
        }

        // 2) Tablo hücrelerinin metinleri: bunlar kaşe metni olamaz (örn. "Telefon No").
        var hucreMetinleri = new HashSet<string>();

        if (analiz.TryGetProperty("tables", out var tablolar) && tablolar.ValueKind == JsonValueKind.Array)
        {
            foreach (var tablo in tablolar.EnumerateArray())
            {
                foreach (var h in HucreleriOku(tablo))
                {
                    hucreMetinleri.Add(h.Norm);
                }
            }
        }

        // 3) Etiketten sonraki birkaç paragrafa bak.
        for (int j = etiketSirasi + 1; j < liste.Count && j <= etiketSirasi + 4; j++)
        {
            string norm = Normalle(liste[j]);

            if (norm.Length == 0 || hucreMetinleri.Contains(norm))
            {
                continue; // boş ya da bir tablo hücresinin metni, atla
            }

            if (norm.StartsWith("OGRENCININONAYI", StringComparison.Ordinal) ||
                norm.StartsWith("STAJDANISMANI", StringComparison.Ordinal) ||
                norm.StartsWith("ONEMLINOT", StringComparison.Ordinal))
            {
                return false; // sonraki bölüme geldik, arada kaşe metni yoktu
            }

            return true; // tablo dışı, başlık olmayan metin = kaşe metni
        }

        return false;
    }

    // Öğrenci ve staj danışmanı onay kutuları: şartnameye göre BOŞ olmalı.
    private static void OnaylariOku(List<Hucre> hucreler, Ek16TabloSonucu sonuc)
    {
        foreach (var h in hucreler)
        {
            // DİKKAT: Azure bazen onay kutusunu iki satıra bölüyor. Üst hücrede onay cümlesi,
            // hemen altındaki ayrı hücrede "Tarih: ... İmza: ..." kısmı oluyor. Öğrencinin
            // yazdığı tarih/imza genelde alttaki hücrede olduğu için onu da hesaba katıyoruz.
            if (h.Norm.Contains("BELGEUZERINDEKIBILGILERIN"))
            {
                sonuc.OgrenciOnayiDolu = EtiketSonrasiDolu(h.Icerik + " " + AltHucreMetni(hucreler, h));
            }
            else if (h.Norm.StartsWith("ADI", StringComparison.Ordinal) && h.Norm.Contains("SOYADI"))
            {
                sonuc.DanismanOnayiDolu = EtiketSonrasiDolu(h.Icerik + " " + AltHucreMetni(hucreler, h));
            }
        }
    }

    // Aynı sütunda, verilen hücrenin ALTINDAKİ hücrelerin metinlerini birleştirir
    // (bölünmüş onay kutularının alt yarısını yakalamak için).
    private static string AltHucreMetni(List<Hucre> hucreler, Hucre ust)
    {
        return string.Join(" ", hucreler
            .Where(x => x.Sutun == ust.Sutun && x.Satir > ust.Satir)
            .Select(x => x.Icerik));
    }

    // "Adı: Soyadı: Tarih: İmza:" gibi etiketli bir hücrede, etiketlerden SONRA
    // yazılmış bir şey var mı? Varsa onay alanı doldurulmuştur.
    private static bool EtiketSonrasiDolu(string icerik)
    {
        var parcalar = Regex.Split(
            icerik,
            @"(?:Tarih|[İIiı]mza|Ad[ıiI]|Soyad[ıiI])\s*:",
            RegexOptions.IgnoreCase);

        // parcalar[0], etiketlerden önceki sabit metindir (onay cümlesi), onu atlıyoruz.
        return parcalar.Skip(1).Any(p => !string.IsNullOrWhiteSpace(p));
    }

    // İşveren kısmı: zorunlu alanların hepsi dolu VE imza/kaşe var mı?
    // Zorunlu alanlardan biri hiç bulunamadıysa (tablo okunamadıysa) bilemeyiz: null.
    private static bool? IsverenDoluMu(Ek16TabloSonucu sonuc)
    {
        var alanlar = new Dictionary<string, OcrAlani>();

        foreach (var alan in sonuc.Alanlar)
        {
            alanlar.TryAdd(alan.Ad, alan);
        }

        if (!Ek16AlanAdlari.IsverenZorunlu.All(alanlar.ContainsKey))
        {
            return null;
        }

        bool hepsiDolu = Ek16AlanAdlari.IsverenZorunlu.All(ad => alanlar[ad].Dolu);
        return hepsiDolu && sonuc.IsverenImzaKaseDolu == true;
    }

    // Azure işaretli kutuları metne ":selected:" / ":unselected:" diye yazar.
    // Sağlık statüsü hücresinde hangi numaranın işaretlendiğini bulur ("1".."6", yoksa "").
    private static string SecilenSecenek(string icerik)
    {
        // 1) Azure kutuyu seçili görmüşse: "2- :selected:" ya da ":selected: 2-"
        var sonra = Regex.Match(icerik, @"([1-6])\s*[-–]\s*(?::selected:|[☒☑✓✔])");
        if (sonra.Success)
        {
            return sonra.Groups[1].Value;
        }

        var once = Regex.Match(icerik, @":selected:\s*([1-6])");
        if (once.Success)
        {
            return once.Groups[1].Value;
        }

        // 2) Azure kutuyu boş görmüş ama öğrenci kutunun yanına elle işaret koymuş olabilir
        //    (gerçek belgede "2- :unselected: +" şeklinde). Satır satır bakıp, boş kutudan
        //    hemen sonra sadece bir işaret (+, x, ✓ ...) olan satırın numarasını alıyoruz.
        foreach (var satir in icerik.Split('\n'))
        {
            var m = Regex.Match(satir, @"^\s*([1-6])\s*[-–]\s*:unselected:\s*([+xX×✗✓✔√/\\]+)\s*$");
            if (m.Success)
            {
                return m.Groups[1].Value;
            }
        }

        return "";
    }

    // Azure'un koyduğu kutu işaretlerini ve fazla boşlukları temizler.
    private static string Temizle(string metin)
    {
        string t = metin.Replace(":selected:", "").Replace(":unselected:", "");
        return Regex.Replace(t, @"\s+", " ").Trim();
    }

    // Etiketleri karşılaştırmak için: büyük harfe çevir, Türkçe karakterleri sadeleştir,
    // harf/rakam dışındakileri at. ("İKAMETGÂH ADRESİ" -> "IKAMETGAHADRESI")
    // Böylece belgedeki yazım/boşluk/noktalama farkları eşleşmeyi bozmaz.
    private static string Normalle(string metin)
    {
        var sb = new StringBuilder();

        foreach (char c in metin)
        {
            char k = c switch
            {
                'İ' or 'ı' or 'i' or 'I' or 'î' or 'Î' => 'I',
                'Ş' or 'ş' => 'S',
                'Ğ' or 'ğ' => 'G',
                'Ü' or 'ü' or 'û' or 'Û' => 'U',
                'Ö' or 'ö' => 'O',
                'Ç' or 'ç' => 'C',
                'Â' or 'â' => 'A',
                _ => char.ToUpperInvariant(c)
            };

            if (char.IsLetterOrDigit(k))
            {
                sb.Append(k);
            }
        }

        return sb.ToString();
    }
}
