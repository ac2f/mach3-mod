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
        public const int SifirX = 1008;      // +eksen
        public const int Reset = 1021;       // AÇ/KAPA çalışır: önce LedReset'e bak

        public const int DroHiz = 3;         // Slow Jog Rate, %
        public const int DroMakine = 83;     // +eksen
        public const int DroIs = 800;        // +eksen
        public const int DroSatir = 816;
        public const int DroAdim = 828;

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
            for (int i = 0; i < Eksen; i++)
            {
                if (_e[i].BIstemci == istemci) _e[i].Bekleyen = false;
                if (_e[i].Hal == Hal.Gidiyor && _e[i].Istemci == istemci) Kapat(i);
            }
        }

        public void HepsiniDurdur()
        {
            for (int i = 0; i < Eksen; i++)
            {
                _e[i].Bekleyen = false;
                if (_e[i].Hal == Hal.Gidiyor) Kapat(i);
            }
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

        // ---- adım --------------------------------------------------------
        public string Adim(int eksen, int yon, double mesafe)
        {
            if (eksen < 0 || eksen >= Eksen || (yon != 1 && yon != -1)) return "Geçersiz eksen.";
            if (!(mesafe > 0) || mesafe > AzamiAdim) return "Adım 0 ile " + AzamiAdim + " arasında olmalı.";
            string engel = Engel();
            if (engel != null) return engel;
            if (JogVar) return "Eksen hâlâ hareket ediyor.";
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

        // ---- düğmeler ----------------------------------------------------
        public string HizAyarla(double yuzde)
        {
            if (!(yuzde >= 1 && yuzde <= 100)) return "Hız %1 ile %100 arasında olmalı.";
            _m.DroYaz(Kod.DroHiz, yuzde);
            return null;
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

        public string ProgramBasla()
        {
            if (_m.Led(Kod.LedReset)) return "Mach3 Reset durumunda. Önce Reset'ten çıkın.";
            if (JogVar || _adimda) return "Eksenler durmadan program başlatılmaz.";
            _m.Dugme(Kod.Basla);
            return null;
        }

        public void ProgramDuraklat() { HepsiniDurdur(); _m.Dugme(Kod.Duraklat); }
        public void ProgramDurdur() { HepsiniDurdur(); _m.Dugme(Kod.Durdur); }

        public string BasaSar()
        {
            string engel = Engel();
            if (engel != null) return engel;
            _m.Dugme(Kod.BasaSar);
            return null;
        }

        /// <summary>Reset düğmesi aç/kapa çalıştığı için yalnızca gerekiyorsa basılır.</summary>
        public void AcilDurdur()
        {
            HepsiniDurdur();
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
            bool program = ProgramCalisiyor;

            for (int i = 0; i < Eksen; i++)
            {
                EksenDurumu e = _e[i];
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
