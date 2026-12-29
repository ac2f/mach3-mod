// Jog ve düğme mantığı. Ağdan ve pencerelerden habersizdir; yalnızca Mach3'ün
// ana iş parçacığında çağrılır. Testler bunu sahte bir IMach ile sürer.
using System;
using System.Collections.Generic;

namespace Mach3Uzaktan
{
    /// <summary>Mach3'ün eklentilere verdiği dört temel işlev.</summary>
    public interface IMach
    {
        void Dugme(int kod);
        double Dro(int kod);
        void DroYaz(int kod, double deger);
        bool Led(int kod);
        void Mdi(string satir);          // elle girilmiş G-kod satırı gibi çalışır
    }

    /// <summary>
    /// Mach3 R2.63 kodları. Hepsi Mach3.exe'nin kendi tablolarından okundu.
    /// Dikkat: kip kodları sezgiye terstir (276 = Sürekli, 275 = Adım).
    /// </summary>
    public static class Kod
    {
        public const int JogArti = 307;      // +2*eksen; eksi yön için +1
        public const int JogKapat = 334;     // +eksen
        public const int KipAdim = 275;
        public const int KipSurekli = 276;

        public const int Basla = 1000, Duraklat = 1001, BasaSar = 1002, Durdur = 1003;
        public const int Spindle = 110;      // AÇ/KAPA çalışır: önce LedSpindle'a bak
        public const int SifirX = 1008;      // +eksen
        public const int Reset = 1021;       // AÇ/KAPA çalışır: önce LedReset'e bak

        public const int DroHiz = 3;         // Slow Jog Rate, %
        public const int DroMakine = 83;     // +eksen
        public const int DroIs = 800;        // +eksen
        public const int DroGercekHiz = 813; // o anki gerçek hız, birim/dk
        public const int DroSatir = 816;
        public const int DroS = 817;         // ayarlı spindle devri
        public const int DroF = 818;         // programdaki F, birim/dk
        public const int DroKesim = 821;     // Feed Rate Override, %
        public const int DroAdim = 828;

        public const int LedSpindle = 11;    // dönüyor (hangi yöne olursa olsun)
        public const int LedArtimli = 49;    // G91
        public const int LedReset = 800;
        public const int LedMesgul = 803;    // adı "Idle" ama makine MEŞGULKEN yanar
        public const int LedCalisiyor = 804;
        public const int LedBekliyor = 805;
        public const int LedAdimKipi = 819;
    }

    public sealed class Jog
    {
        public const int Eksen = 3;
        public const int KalpAtisiMs = 500;      // bu süre ses gelmezse eksen durur
        const int DurdurmaTekrarIlkMs = 400;     // yavaşlamaya izin ver, sonra yinele
        const int DurdurmaTekrarMs = 200;
        const int SabitMs = 200;                 // bu kadar kıpırdamazsa "durdu"
        const int DurmadiMs = 2000;              // hâlâ gidiyorsa Reset
        const double Kipirti = 0.0005;
        public const double AzamiAdim = 100.0;

        enum Hal { Bos, Gidiyor, Duruyor }

        sealed class EksenDurumu
        {
            public Hal Hal;
            public int Yon, Istemci;
            public long BasmaId, SonSes, DurmaAni, SonHareket, SonTekrar;
            public double SonKonum;
            public bool Bekleyen;                // durunca ters yöne başlanacak
            public int BYon, BIstemci;
            public long BBasmaId, BSes;
        }

        readonly IMach _m;
        readonly Func<long> _saat;
        readonly Action<string> _uyar;
        readonly EksenDurumu[] _e = new EksenDurumu[Eksen];
        bool _adimda;            // meşguliyet bizim adımımızdan mı?
        long _adimAni;
        bool _adimKipineDon;     // biz sürekliye almadan önce kip Adım'dı

        public Jog(IMach m, Func<long> saat, Action<string> uyar)
        {
            _m = m; _saat = saat; _uyar = uyar;
            for (int i = 0; i < Eksen; i++) _e[i] = new EksenDurumu();
        }

        public bool Hareketli(int eksen) { return _e[eksen].Hal != Hal.Bos; }

        public bool JogVar
        {
            get { for (int i = 0; i < Eksen; i++) if (Hareketli(i)) return true; return false; }
        }

        bool Mesgul
        {
            get { return _m.Led(Kod.LedMesgul) || _m.Led(Kod.LedCalisiyor) || _m.Led(Kod.LedBekliyor); }
        }

        /// <summary>Program (ya da MDI) çalışıyor; kendi adımımız sayılmaz.</summary>
        public bool ProgramCalisiyor { get { return !_adimda && Mesgul; } }

        string Engel()
        {
            if (_m.Led(Kod.LedReset)) return "Mach3 Reset durumunda. Önce Reset'ten çıkın.";
            if (_merkezde) return "Konuma gidiyor. Önce Durdur'a basın ya da bitmesini bekleyin.";
            if (_donuyor) return "Duraklatılan yere dönülüyor. Vazgeçmek için Duraklat'a basın.";
            if (_durakBekle) return "Program duraklatılıyor, eksenlerin durmasını bekleyin.";
            if (ProgramCalisiyor) return "Mach3 meşgul: program çalışırken eksen oynatılmaz.";
            return null;
        }

        // ---- sürekli jog -------------------------------------------------
        /// <summary>Basıldı. Hata varsa sebebini döndürür, yoksa null.</summary>
        public string Bas(int istemci, long basmaId, int eksen, int yon)
        {
            if (eksen < 0 || eksen >= Eksen || (yon != 1 && yon != -1)) return "Geçersiz eksen.";
            string engel = Engel();
            if (engel != null) return engel;
            if (_adimda) return "Önceki adım bitiyor, tekrar basın.";
            EksenDurumu e = _e[eksen];
            long t = _saat();
            if (e.Hal != Hal.Bos && e.Istemci != istemci) return "Bu ekseni başka bir cihaz oynatıyor.";
            if (e.Hal == Hal.Gidiyor && e.Yon == yon) { e.BasmaId = basmaId; e.SonSes = t; return null; }
            if (e.Hal == Hal.Gidiyor) Kapat(eksen);
            if (e.Hal == Hal.Duruyor && e.Yon != yon)
            {
                // Ters yöne dönmeden önce eksenin gerçekten durmasını bekle.
                e.Bekleyen = true; e.BYon = yon; e.BIstemci = istemci; e.BBasmaId = basmaId; e.BSes = t;
                return null;
            }
            Baslat(eksen, istemci, basmaId, yon, t);
            return null;
        }

        void Baslat(int eksen, int istemci, long basmaId, int yon, long t)
        {
            EksenDurumu e = _e[eksen];
            if (_m.Led(Kod.LedAdimKipi)) _adimKipineDon = true;
            _m.Dugme(Kod.KipSurekli);
            e.Bekleyen = false;
            e.Hal = Hal.Gidiyor; e.Yon = yon; e.Istemci = istemci; e.BasmaId = basmaId; e.SonSes = t;
            _m.Dugme(Kod.JogArti + 2 * eksen + (yon < 0 ? 1 : 0));
        }

        /// <summary>Parmak hâlâ basılı. Yalnızca SÜREN jog'u uzatır, asla yenisini başlatmaz.</summary>
        public void Canli(int istemci, long basmaId)
        {
            long t = _saat();
            foreach (EksenDurumu e in _e)
            {
                if (e.Hal == Hal.Gidiyor && e.Istemci == istemci && e.BasmaId == basmaId) e.SonSes = t;
                if (e.Bekleyen && e.BIstemci == istemci && e.BBasmaId == basmaId) e.BSes = t;
            }
        }

        public void Birak(int istemci, long basmaId)
        {
            for (int i = 0; i < Eksen; i++)
            {
                EksenDurumu e = _e[i];
                if (e.Bekleyen && e.BIstemci == istemci && e.BBasmaId == basmaId) e.Bekleyen = false;
                if (e.Hal == Hal.Gidiyor && e.Istemci == istemci && e.BasmaId == basmaId) Kapat(i);
            }
        }

        public void IstemciKoptu(int istemci)
        {
            if (_merkezde && _merkezIstemci == istemci) MerkezDurdur();
            if (_donusIstemci == istemci) _donuyor = false;
            HizliBirak(istemci);
            for (int i = 0; i < Eksen; i++)
            {
                if (_e[i].BIstemci == istemci) _e[i].Bekleyen = false;
                if (_e[i].Hal == Hal.Gidiyor && _e[i].Istemci == istemci) Kapat(i);
            }
        }

        public void HepsiniDurdur()
        {
            if (_merkezde) MerkezDurdur();
            _donuyor = false;                    // duraklatma kaydı durur, yeniden Devam et denebilir
            for (int i = 0; i < Eksen; i++)
            {
                _e[i].Bekleyen = false;
                if (_e[i].Hal == Hal.Gidiyor) Kapat(i);
            }
            if (_hizli) HizliBitir();
        }

        void Kapat(int eksen)
        {
            EksenDurumu e = _e[eksen];
            long t = _saat();
            e.Hal = Hal.Duruyor; e.DurmaAni = e.SonHareket = e.SonTekrar = t;
            e.SonKonum = _m.Dro(Kod.DroMakine + eksen);
            KapatKomutu(eksen);
        }

        void KapatKomutu(int eksen)
        {
            // Mach3, kip Adım'dayken "jog kapat"ı hareket kartına İLETMEZ. Biri
            // ekrandan kipi değiştirmiş olabilir; her seferinde Sürekli'ye al.
            _m.Dugme(Kod.KipSurekli);
            _m.Dugme(Kod.JogKapat + eksen);
        }

        // ---- geçici hızlandırma (Shift gibi) ------------------------------
        bool _hizli;
        int _hizliIstemci;
        long _hizliSes;
        double _hizliEski;
        /// <summary>Kullanıcının ayarladığı hız; hızlandırma sürerken de değişmez.</summary>
        public double AyarliHiz { get { return _hizli ? _hizliEski : _m.Dro(Kod.DroHiz); } }
        public bool Hizli { get { return _hizli; } }

        /// <summary>Düğme basılıyken yinelenerek çağrılır; ses kesilirse eski hıza dönülür.</summary>
        public void HizliBas(int istemci)
        {
            if (_hizli) { if (_hizliIstemci == istemci) _hizliSes = _saat(); return; }
            _hizliEski = _m.Dro(Kod.DroHiz);
            _hizli = true; _hizliIstemci = istemci; _hizliSes = _saat();
            _m.DroYaz(Kod.DroHiz, 100);
            HiziUygula();
        }

        public void HizliBirak(int istemci) { if (_hizli && _hizliIstemci == istemci) HizliBitir(); }

        void HizliBitir()
        {
            _hizli = false;
            if (Math.Abs(_m.Dro(Kod.DroHiz) - 100) < 0.01) _m.DroYaz(Kod.DroHiz, _hizliEski);   // ekrandan değiştirildiyse dokunma
            HiziUygula();
        }

        /// <summary>
        /// Hareket kartı hızı yalnızca JogOn'da okur. Süren jog'da JogOn yinelenince eksen
        /// durmadan, kendi ivmesiyle yeni hıza geçer (UsbMove 10003810: yalnız hedef hız değişir).
        /// </summary>
        void HiziUygula()
        {
            for (int i = 0; i < Eksen; i++)
                if (_e[i].Hal == Hal.Gidiyor)
                {
                    _m.Dugme(Kod.KipSurekli);
                    _m.Dugme(Kod.JogArti + 2 * i + (_e[i].Yon < 0 ? 1 : 0));
                }
        }

        // ---- adım --------------------------------------------------------
        public string Adim(int eksen, int yon, double mesafe)
        {
            if (eksen < 0 || eksen >= Eksen || (yon != 1 && yon != -1)) return "Geçersiz eksen.";
            if (!(mesafe > 0) || mesafe > AzamiAdim) return "Adım 0 ile " + AzamiAdim + " arasında olmalı.";
            string engel = Engel();
            if (engel != null) return engel;
            if (JogVar) return "Eksen hâlâ hareket ediyor.";
            return AdimAt(eksen, yon, mesafe);
        }

        string AdimAt(int eksen, int yon, double mesafe)
        {
            double eskiAdim = _m.Dro(Kod.DroAdim);
            bool adimKipi = _m.Led(Kod.LedAdimKipi);
            _m.Dugme(Kod.KipAdim);
            _m.DroYaz(Kod.DroAdim, mesafe);
            try
            {
                if (Math.Abs(_m.Dro(Kod.DroAdim) - mesafe) > 1e-6) return "Mach3 adım değerini kabul etmedi.";
                _adimda = true; _adimAni = _saat();
                _m.Dugme(Kod.JogArti + 2 * eksen + (yon < 0 ? 1 : 0));
                // PC'de Shift basılıysa (ya da Z'ye özel bir kip açıksa) Mach3 adım yerine
                // SÜREKLİ jog başlatır. Kapat komutu normal adıma dokunmaz, onu durdurur.
                _m.Dugme(Kod.JogKapat + eksen);
            }
            finally
            {
                if (eskiAdim > 0) _m.DroYaz(Kod.DroAdim, eskiAdim);
                if (!adimKipi) _m.Dugme(Kod.KipSurekli);
            }
            return null;
        }

        // ---- konuma gitme (merkez = iş sıfırı) -----------------------------
        const string YavasF = "F600";            // Z hep, X Y ise yalnız malzeme içindeyken: 10 mm/sn
        const int MerkezSabitMs = 300;           // hedefte bu kadar durunca "vardı"
        const int MerkezKalkisMs = 1800;         // hedefte değilken bu kadar kıpırdamazsa "varamadı"
        const double Varis = 0.05;
        bool _merkezde, _merkezBasladi, _merkezDuruyor;
        readonly double?[] _hedef = new double?[Eksen];             // iş koordinatı; null = o eksen oynamaz
        readonly Queue<bool> _asama = new Queue<bool>();            // true = X Y, false = Z
        readonly double[] _merkezKonum = new double[Eksen];
        int _merkezIstemci;
        long _merkezSes, _merkezDurmaAni, _merkezTekrar;
        public bool MerkezeGidiyor { get { return _merkezde; } }

        /// <summary>
        /// İş sıfırına gider. Mach3'ün kendi "Go To Zero"su X, Y ve Z'yi birlikte sıfıra
        /// götürür (takım malzemeye dalabilir); bu yüzden kullanılmaz.
        /// </summary>
        public string MerkezeGit(int istemci, bool xy, bool z)
        {
            if (xy && !(_m.Dro(Kod.DroIs + 2) > 0) && Engel() == null) return "İş Z'si 0 ya da altında. Önce Z'yi malzemenin üstüne kaldırın.";
            double? sifir = 0.0, yok = null;
            return Git(istemci, new double?[] { xy ? sifir : yok, xy ? sifir : yok, z ? sifir : yok });
        }

        /// <summary>
        /// Verilen iş koordinatlarına gider (null eksen oynamaz). X Y ile Z asla birlikte
        /// oynamaz: Z yükselecekse önce, alçalacaksa en son gider. Sonraki hareket ancak
        /// öncekinin bittiği doğrulanınca gönderilir; durdurulursa hiç gönderilmez.
        /// </summary>
        public string Git(int istemci, double?[] hedef)
        {
            bool z = hedef[2].HasValue, xy = hedef[0].HasValue || hedef[1].HasValue;
            if (!xy && !z) return "Gidilecek eksen seçilmedi.";
            foreach (double? h in hedef) if (h.HasValue && !(Math.Abs(h.Value) <= 100000)) return "Koordinat -100000 ile 100000 arasında olmalı.";
            string engel = Engel();
            if (engel != null) return engel;
            if (_durakVar || _durakBekle || _m.Led(Kod.LedBekliyor)) return "Program duraklatılmış. Önce Devam et'e ya da Durdur'a basın.";
            if (JogVar || _adimda) return "Eksenlerin durmasını bekleyin.";
            foreach (bool b in _konumBekliyor) if (b) return "Koordinat henüz işleniyor, tekrar deneyin.";
            for (int i = 0; i < Eksen; i++) _hedef[i] = hedef[i];
            _asama.Clear();
            bool zOnce = z && hedef[2].Value > _m.Dro(Kod.DroIs + 2);
            if (z && zOnce) _asama.Enqueue(false);
            if (xy) _asama.Enqueue(true);
            if (z && !zOnce) _asama.Enqueue(false);
            _merkezde = true; _merkezDuruyor = false; _merkezIstemci = istemci;
            MerkezHareket();
            return null;
        }

        static string Sayi(double d) { return d.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture); }

        void MerkezHareket()
        {
            bool xy = _asama.Peek(), yavas = !xy || !(_m.Dro(Kod.DroIs + 2) > 0);
            string satir = yavas ? "G90G1" : "G90G0";
            for (int i = xy ? 0 : 2; i < (xy ? 2 : 3); i++) if (_hedef[i].HasValue) satir += "XYZ"[i] + Sayi(_hedef[i].Value);
            if (yavas) satir += YavasF;
            bool artimli = _m.Led(Kod.LedArtimli);
            double f = _m.Dro(Kod.DroF);
            _merkezBasladi = false; _merkezSes = _saat();
            for (int i = 0; i < Eksen; i++) _merkezKonum[i] = _m.Dro(Kod.DroMakine + i);
            _m.Mdi(satir);
            if (artimli) _m.Mdi("G91");
            if (yavas && f > 0) _m.Mdi("F" + f.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));   // programın F'si değişmesin
        }

        void MerkezDurdur()
        {
            if (_merkezDuruyor) return;
            _merkezDuruyor = true; _merkezDurmaAni = _merkezTekrar = _saat();
            _m.Dugme(Kod.Durdur);
        }

        bool Vardi(int eksen) { return !_hedef[eksen].HasValue || Math.Abs(_m.Dro(Kod.DroIs + eksen) - _hedef[eksen].Value) < Varis; }

        /// <summary>
        /// Mach3 komutu alınca meşgul lambasını kısaca yakıp söndürür, eksenler SONRA kalkar.
        /// Bu yüzden lambanın sönmesi "bitti" demek değildir: eksenler de durmuş ve hedefte olmalı.
        /// </summary>
        void MerkezDenetle(long t, bool reset)
        {
            if (!_merkezde) return;
            if (reset) { _merkezde = false; return; }
            bool oynadi = false;
            for (int i = 0; i < Eksen; i++)
            {
                double k = _m.Dro(Kod.DroMakine + i);
                if (Math.Abs(k - _merkezKonum[i]) > Kipirti) { _merkezKonum[i] = k; oynadi = true; }
            }
            if (oynadi) _merkezBasladi = true;
            if (oynadi || Mesgul) _merkezSes = t;
            long sessiz = t - _merkezSes;

            if (_merkezDuruyor)
            {
                if (sessiz >= (_merkezBasladi ? MerkezSabitMs : MerkezKalkisMs)) _merkezde = false;
                else if (sessiz < MerkezSabitMs && t - _merkezDurmaAni > DurmadiMs)
                {
                    _merkezde = false;
                    _m.Dugme(Kod.Reset);
                    _uyar("Hareket durdurulamadı, Mach3 Reset'e alındı!");
                }
                else if (sessiz < MerkezSabitMs && t - _merkezTekrar >= DurdurmaTekrarIlkMs) { _merkezTekrar = t; _m.Dugme(Kod.Durdur); }   // kalkıştan önce basılmış olabilir
                return;
            }
            bool xy = _asama.Peek(), vardi = xy ? Vardi(0) && Vardi(1) : Vardi(2);
            if (sessiz < (vardi ? MerkezSabitMs : MerkezKalkisMs)) return;
            _asama.Dequeue();
            if (vardi && _asama.Count > 0) { MerkezHareket(); return; }
            _merkezde = false;
            if (!vardi) _uyar((xy ? "X Y" : "Z") + " hedefe varamadı" + (_asama.Count == 0 ? "." : (_asama.Peek() ? ", X Y" : ", Z") + " oynatılmadı."));
        }

        // ---- duraklatma ve devam ------------------------------------------
        // Mach3 duraklatınca üç lambasını da söndürür: dışarıdan "boşta" görünür. Eksenler
        // duraklatılan yerden 0,1 mm'den fazla oynatılmışsa Başlat devam etmez, PC EKRANINDA
        // bir pencere açar ve ardından yeniden basılmasını ister; eksen dururken gelmeyen
        // Başlat'ı ise sessizce yok sayar (Mach3.exe 511B20). Bu yüzden: duraklatılan yeri biz
        // tutarız, devam edilince önce oraya ADIM adım döneriz (adım, Mach3'ün duraklama
        // kaydını silmez), eksenler durunca Başlat'a basarız.
        const int DurakSabitMs = 300, DurakAzamiMs = 5000, BaslaBekleMs = 2500;
        const double DonusAdimi = 10;            // vazgeçilirse en çok bu kadar daha gider
        bool _durakBekle, _durakVar, _durakSpindle, _donuyor, _donusBasladi;
        readonly double[] _durak = new double[Eksen], _durakIz = new double[Eksen];
        double _durakSatir, _donusKalan;
        long _durakAni, _durakSes;
        int _donusIstemci, _donusEksen;
        bool _baslaBekle; long _baslaAni;
        /// <summary>Duraklatılan yer (makine koordinatı); duraklatılmamışsa null.</summary>
        public double[] Durak { get { return _durakVar ? _durak : null; } }
        public bool DurakDonuyor { get { return _donuyor; } }

        double DurakFark(int i) { return _durak[i] - _m.Dro(Kod.DroMakine + i); }

        bool IzOynadi()
        {
            bool o = false;
            for (int i = 0; i < Eksen; i++)
            {
                double k = _m.Dro(Kod.DroMakine + i);
                if (Math.Abs(k - _durakIz[i]) > Kipirti) { _durakIz[i] = k; o = true; }
            }
            return o;
        }

        void DurakUnut() { _durakBekle = _durakVar = _donuyor = false; }

        void DurakDenetle(long t, bool reset)
        {
            if (_baslaBekle)
            {
                if (reset || _m.Led(Kod.LedCalisiyor) || _m.Led(Kod.LedBekliyor)) _baslaBekle = false;
                else if (t - _baslaAni > BaslaBekleMs)
                {
                    _baslaBekle = false;
                    _uyar("Mach3 programı başlatmadı. PC ekranında onay bekleyen bir pencere olabilir; yoksa tekrar Başlat'a basın.");
                }
            }
            if (reset) { DurakUnut(); return; }
            if (_durakBekle)
            {
                if (IzOynadi() || Mesgul) _durakSes = t;
                if (t - _durakSes >= DurakSabitMs)
                {
                    _durakBekle = false; _durakVar = true; _durakSatir = _m.Dro(Kod.DroSatir);
                    for (int i = 0; i < Eksen; i++) _durak[i] = _m.Dro(Kod.DroMakine + i);
                }
                else if (_m.Led(Kod.LedBekliyor) || t - _durakAni > DurakAzamiMs) _durakBekle = false;   // Mach3 kendi bekletiyor ya da hiç duraklamadı
                return;
            }
            if (!_durakVar) return;
            // PC'den devam ettirildi ya da başa sarıldı: kaydettiğimiz yer artık geçersiz.
            if ((_m.Led(Kod.LedCalisiyor) && !_adimda) || (_durakSatir > 0 && _m.Dro(Kod.DroSatir) == 0)) { DurakUnut(); return; }
            if (_donuyor) DonusDenetle(t);
        }

        string DevamEt(int istemci)
        {
            if (_durakSpindle && !SpindleDonuyor) return "Spindle duraklatmadan önce dönüyordu, şimdi kapalı. Önce spindle'ı açın.";
            bool xyUzak = Math.Abs(DurakFark(0)) > Varis || Math.Abs(DurakFark(1)) > Varis;
            if (xyUzak && !(_m.Dro(Kod.DroIs + 2) + Math.Max(0, DurakFark(2)) > 0))
                return "Takım duraklatılan yerden uzakta ve Z malzemenin içinde. Önce Z'yi malzemenin üstüne kaldırın.";
            _donuyor = true; _donusIstemci = istemci; _donusEksen = -1; _donusBasladi = true;
            _durakSes = _saat(); IzOynadi();
            return null;
        }

        void DonusDenetle(long t)
        {
            if (IzOynadi()) { _donusBasladi = true; _durakSes = t; }
            if (Mesgul || _adimda) _durakSes = t;
            if (t - _durakSes < (_donusBasladi ? DurakSabitMs : MerkezKalkisMs)) return;
            if (_durakSpindle && !SpindleDonuyor) { _donuyor = false; _uyar("Spindle durdu, program devam ettirilmedi."); return; }
            // Z yükselecekse önce, alçalacaksa en son.
            int e = -1;
            foreach (int i in DurakFark(2) > 0 ? new int[] { 2, 0, 1 } : new int[] { 0, 1, 2 })
                if (Math.Abs(DurakFark(i)) > Varis) { e = i; break; }
            if (e < 0)
            {
                DurakUnut();
                BaslaBas();
                return;
            }
            double kalan = Math.Abs(DurakFark(e));
            string hata = e == _donusEksen && kalan > _donusKalan - 0.01 ? "eksen yaklaşmıyor" : null;
            _donusEksen = e; _donusKalan = kalan; _donusBasladi = false; _durakSes = t;
            if (hata == null) hata = AdimAt(e, DurakFark(e) > 0 ? 1 : -1, Math.Min(kalan, DonusAdimi));
            if (hata != null) { _donuyor = false; _uyar("Duraklatılan yere dönülemedi (" + hata + "). Program başlatılmadı."); }
        }

        // Dugme, Mach3 pencere açarsa o kapanana kadar dönmeyebilir: bekleme ÖNCE kurulur.
        void BaslaBas() { _baslaBekle = true; _baslaAni = _saat(); _m.Dugme(Kod.Basla); }

        // ---- düğmeler ----------------------------------------------------
        public string HizAyarla(double yuzde)
        {
            if (!(yuzde >= 1 && yuzde <= 100)) return "Hız %1 ile %100 arasında olmalı.";
            if (_hizli) { _hizliEski = yuzde; return null; }
            _m.DroYaz(Kod.DroHiz, yuzde);
            HiziUygula();
            return null;
        }

        /// <summary>Programdaki F'nin yüzdesi. Program çalışırken de değişir.</summary>
        public string KesimHizi(double yuzde)
        {
            if (!(yuzde >= 1 && yuzde <= 250)) return "Kesim hızı %1 ile %250 arasında olmalı.";
            _m.DroYaz(Kod.DroKesim, yuzde);
            return Math.Abs(_m.Dro(Kod.DroKesim) - yuzde) < 0.5 ? null : "Mach3 kesim hızını kabul etmedi.";
        }

        public string Sifirla(int eksen)
        {
            if (eksen < 0 || eksen >= Eksen) return "Geçersiz eksen.";
            string engel = Engel();
            if (engel != null) return engel;
            if (JogVar || _adimda) return "Sıfırlamak için eksenlerin durmasını bekleyin.";
            _m.Dugme(Kod.SifirX + eksen);
            return Math.Abs(_m.Dro(Kod.DroIs + eksen)) < 0.001 ? null : "Mach3 sıfırlamayı kabul etmedi.";
        }

        const int SpindleBekleMs = 5000;         // Mach3'ün kalkış/duruş gecikmesini kapsar
        bool _spindleBekliyor, _spindleIstenen;
        long _spindleAni;
        public bool SpindleDonuyor { get { return _m.Led(Kod.LedSpindle); } }

        /// <summary>Düğme aç/kapa çalışır: istenen durumdaysa basılmaz, yoksa tersi olur.</summary>
        public string Spindle(bool ac)
        {
            if (SpindleDonuyor == ac) return null;
            if (ac && _m.Led(Kod.LedReset)) return "Mach3 Reset durumunda. Önce Reset'ten çıkın.";
            if (Mesgul) return ac ? "Mach3 meşgul, spindle açılmadı." : "Hareket sürerken spindle kapatılmaz: önce Durdur, acilse ACİL DURDUR.";
            if (ac && JogVar) return "Spindle'ı açmak için eksenlerin durmasını bekleyin.";
            if (_spindleBekliyor && _spindleIstenen == ac && _saat() - _spindleAni < 1000) return null;   // çift dokunuş geri çevirmesin
            _spindleBekliyor = true; _spindleIstenen = ac; _spindleAni = _saat();
            _m.Dugme(Kod.Spindle);
            return null;
        }

        void SpindleDenetle(long t, bool reset)
        {
            if (!_spindleBekliyor) return;
            if (reset && _spindleIstenen) { _spindleBekliyor = false; return; }
            if (SpindleDonuyor == _spindleIstenen) { if (t - _spindleAni > 1000) _spindleBekliyor = false; }
            else if (t - _spindleAni > SpindleBekleMs)
            {
                _spindleBekliyor = false;
                _uyar(_spindleIstenen ? "Spindle açılmadı! Mach3 ekranından kontrol edin." : "Spindle KAPANMADI! ACİL DURDUR'a basın.");
            }
        }

        const int KonumBekleMs = 1500;
        readonly double[] _yeniKonum = new double[Eksen];
        readonly long[] _konumAni = new long[Eksen];
        readonly bool[] _konumBekliyor = new bool[Eksen];

        /// <summary>
        /// Eksenin bulunduğu yere yeni İŞ koordinatı verir. Mach3 bunu G10 L2 ile yapar:
        /// eksen oynamaz, makine koordinatı değişmez. Biraz sonra geçerli olur; sonucu Tik denetler.
        /// </summary>
        public string KonumYaz(int eksen, double deger)
        {
            if (eksen < 0 || eksen >= Eksen) return "Geçersiz eksen.";
            if (!(Math.Abs(deger) <= 100000)) return "Koordinat -100000 ile 100000 arasında olmalı.";
            string engel = Engel();
            if (engel != null) return engel;
            if (JogVar || _adimda) return "Koordinatı değiştirmek için eksenlerin durmasını bekleyin.";
            _m.DroYaz(Kod.DroIs + eksen, deger);
            _yeniKonum[eksen] = deger; _konumAni[eksen] = _saat(); _konumBekliyor[eksen] = true;
            return null;
        }

        void KonumDenetle(int i, long t)
        {
            if (!_konumBekliyor[i]) return;
            if (Math.Abs(_m.Dro(Kod.DroIs + i) - _yeniKonum[i]) < 0.002) _konumBekliyor[i] = false;
            else if (t - _konumAni[i] > KonumBekleMs)
            {
                _konumBekliyor[i] = false;
                _uyar("XYZ"[i] + " koordinatı değişmedi! Mach3 ekranından kontrol edin.");
            }
        }

        public string ProgramBasla(int istemci)
        {
            if (_m.Led(Kod.LedReset)) return "Mach3 Reset durumunda. Önce Reset'ten çıkın.";
            if (JogVar || _adimda || _merkezde) return "Eksenler durmadan program başlatılmaz.";
            if (_donuyor) return null;
            if (_durakBekle) return "Program duraklatılıyor. Durunca tekrar basın.";
            if (_durakVar) return DevamEt(istemci);
            BaslaBas();
            return null;
        }

        public void ProgramDuraklat()
        {
            bool bizim = _merkezde || _donuyor, calisiyor = _m.Led(Kod.LedCalisiyor) && !_adimda, spindle = SpindleDonuyor;
            HepsiniDurdur();
            if (bizim) return;
            _baslaBekle = false;
            if (calisiyor && !_m.Led(Kod.LedBekliyor)) { _durakBekle = true; _durakVar = false; _durakSpindle = spindle; _durakAni = _durakSes = _saat(); IzOynadi(); }
            _m.Dugme(Kod.Duraklat);
        }

        public void ProgramDurdur() { HepsiniDurdur(); DurakUnut(); _baslaBekle = false; _m.Dugme(Kod.Durdur); }

        public string BasaSar()
        {
            string engel = Engel();
            if (engel != null) return engel;
            DurakUnut();
            _m.Dugme(Kod.BasaSar);
            return null;
        }

        /// <summary>Reset düğmesi aç/kapa çalıştığı için yalnızca gerekiyorsa basılır.</summary>
        public void AcilDurdur()
        {
            HepsiniDurdur(); DurakUnut(); _baslaBekle = false;
            if (!_m.Led(Kod.LedReset)) _m.Dugme(Kod.Reset);
        }

        public void ResettenCik()
        {
            if (_m.Led(Kod.LedReset)) _m.Dugme(Kod.Reset);
        }

        // ---- 25 ms'de bir ------------------------------------------------
        public void Tik()
        {
            long t = _saat();
            bool reset = _m.Led(Kod.LedReset);
            if (_adimda && t - _adimAni > 150 && !Mesgul) _adimda = false;
            MerkezDenetle(t, reset);
            SpindleDenetle(t, reset);
            DurakDenetle(t, reset);
            if (_hizli && t - _hizliSes > KalpAtisiMs) HizliBitir();
            bool program = ProgramCalisiyor;

            for (int i = 0; i < Eksen; i++)
            {
                EksenDurumu e = _e[i];
                KonumDenetle(i, t);
                if (e.Bekleyen && (reset || program || t - e.BSes > KalpAtisiMs)) e.Bekleyen = false;

                if (e.Hal == Hal.Gidiyor)
                {
                    if (reset || program) Kapat(i);
                    else if (t - e.SonSes > KalpAtisiMs)
                    {
                        Kapat(i);
                        _uyar("Bağlantı kesildi, eksen durduruldu.");
                    }
                }
                else if (e.Hal == Hal.Duruyor)
                {
                    double k = _m.Dro(Kod.DroMakine + i);
                    if (Math.Abs(k - e.SonKonum) > Kipirti) { e.SonHareket = t; e.SonKonum = k; }
                    if (t - e.SonHareket >= SabitMs || program)
                    {
                        e.Hal = Hal.Bos;
                        if (e.Bekleyen) Baslat(i, e.BIstemci, e.BBasmaId, e.BYon, e.BSes);
                    }
                    else if (t - e.DurmaAni >= DurmadiMs)
                    {
                        if (!reset)
                        {
                            _m.Dugme(Kod.Reset);
                            _uyar("Eksen durdurma komutuna uymadı, Mach3 Reset'e alındı!");
                        }
                        e.Hal = Hal.Bos; e.Bekleyen = false;
                    }
                    else if (t - e.DurmaAni >= DurdurmaTekrarIlkMs && t - e.SonTekrar >= DurdurmaTekrarMs)
                    {
                        e.SonTekrar = t;
                        KapatKomutu(i);
                    }
                }
            }
            if (_adimKipineDon && !JogVar) { _adimKipineDon = false; _m.Dugme(Kod.KipAdim); }
        }
    }
}
