using System;
using System.Collections.Generic;
using System.Net;
using Mach3Uzaktan;

static class JogTest
{
    static int _gecen, _kalan;
    static SahteMakine M; static Jog J; static long T; static List<string> Uyari;
    static void Kur() { M = new SahteMakine(); T = 0; Uyari = new List<string>(); J = new Jog(M, delegate { return T; }, Uyari.Add); }
    static void Gec(int ms, long canli = 0) { for (int i = 0; i < ms; i += 25) { T += 25; M.Ilerle(0.025); if (canli != 0 && T % 100 == 0) J.Canli(1, canli); J.Tik(); } }
    static void Dogru(bool b, string ne) { if (!b) throw new Exception(ne); }
    static void Test(string ad, Action a)
    {
        Kur();
        try { a(); _gecen++; } catch (Exception h) { _kalan++; Console.WriteLine("KALDI  " + ad + ": " + h.Message); }
    }
    static bool Durgun() { return M.Hiz[0] == 0 && M.Hiz[1] == 0 && M.Hiz[2] == 0 && M.Hedef[0] == 0 && M.Hedef[1] == 0 && M.Hedef[2] == 0; }

    static int Main()
    {
        Test("alti yon dogru dugmeye gider", delegate
        {
            int[] kod = { 307, 308, 309, 310, 311, 312 };
            for (int i = 0; i < 6; i++)
            {
                Kur(); Dogru(J.Bas(1, 1, i / 2, i % 2 == 0 ? 1 : -1) == null, "red"); Dogru(M.Basilan.Contains(kod[i]), "kod " + kod[i]);
                Gec(200, 1); Dogru(Math.Sign(M.Konum[i / 2]) == (i % 2 == 0 ? 1 : -1), "yon " + i);
            }
        });
        Test("basili tuttukca kesintisiz gider, birakinca durur", delegate
        {
            J.Bas(1, 1, 0, 1); Gec(5000, 1);
            Dogru(M.Basilan.FindAll(k => k == 307).Count == 1, "tek JogOn olmali"); Dogru(M.Hiz[0] > 133, "tam hiz");
            J.Birak(1, 1); Gec(600); Dogru(Durgun(), "durmadi"); Dogru(!J.JogVar, "jog acik kaldi"); Dogru(!M.Reset, "gereksiz reset");
        });
        Test("kisa dokunus da durur", delegate { J.Bas(1, 1, 0, 1); J.Birak(1, 1); Gec(500); Dogru(Durgun() && !J.JogVar, "durmadi"); });
        Test("baglanti susarsa 500 ms'de durur", delegate
        { J.Bas(1, 1, 0, 1); Gec(500); Dogru(M.Hedef[0] != 0, "erken durdu"); Gec(50); Dogru(M.Hedef[0] == 0 && Uyari.Count == 1, "durmadi"); });
        Test("gec gelen canli jog'u yeniden baslatmaz", delegate
        { J.Bas(1, 1, 0, 1); J.Birak(1, 1); Gec(1000, 1); Dogru(Durgun(), "yeniden basladi"); });
        Test("cihaz koparsa durur", delegate { J.Bas(1, 1, 1, -1); Gec(200, 1); J.IstemciKoptu(1); Gec(600); Dogru(Durgun(), "durmadi"); });
        Test("ekrandan Adim kipine gecilse de durur", delegate
        { J.Bas(1, 1, 0, 1); Gec(300, 1); M.Kip = 1; J.Birak(1, 1); Gec(600); Dogru(Durgun() && !M.Reset, "durmadi"); });
        Test("PC'de Ctrl basiliyken birakinca tekrar denenir", delegate
        { J.Bas(1, 1, 0, 1); Gec(300, 1); M.Ctrl = true; J.Birak(1, 1); Gec(700); Dogru(!Durgun(), "senaryo gecersiz"); M.Ctrl = false; Gec(700); Dogru(Durgun() && !M.Reset, "durmadi"); });
        Test("kart durmazsa Reset", delegate
        { J.Bas(1, 1, 0, 1); Gec(300, 1); M.KartSagir = true; J.Birak(1, 1); Gec(1900); Dogru(!M.Reset, "erken reset"); Gec(200); Dogru(M.Reset && Durgun() && Uyari.Count == 1, "reset yok"); });
        Test("ters yon, durmadan baslamaz", delegate
        {
            J.Bas(1, 1, 0, 1); Gec(500, 1); J.Birak(1, 1); J.Bas(1, 2, 0, -1); Dogru(M.Hedef[0] == 0, "hemen basladi");
            Gec(600, 2); Dogru(M.Hiz[0] < 0, "ters yone gecmedi"); J.Birak(1, 2); Gec(700); Dogru(Durgun(), "durmadi");
        });
        Test("beklerken birakilan ters yon baslamaz", delegate
        { J.Bas(1, 1, 0, 1); Gec(500, 1); J.Birak(1, 1); J.Bas(1, 2, 0, -1); J.Birak(1, 2); Gec(1000); Dogru(Durgun() && M.Basilan.IndexOf(308) < 0, "basladi"); });
        Test("iki eksen birlikte (capraz)", delegate
        { J.Bas(1, 1, 0, 1); J.Bas(1, 2, 1, 1); for (int i = 0; i < 10; i++) { Gec(100); J.Canli(1, 1); J.Canli(1, 2); } Dogru(M.Hiz[0] > 0 && M.Hiz[1] > 0, "gitmiyor"); J.Birak(1, 1); Gec(400, 2); Dogru(M.Hiz[0] == 0 && M.Hiz[1] > 0, "digeri de durdu"); });
        Test("baska cihaz ayni ekseni alamaz", delegate
        { J.Bas(1, 1, 0, 1); Dogru(J.Bas(2, 9, 0, -1) != null, "izin verildi"); J.Birak(2, 1); Dogru(M.Hedef[0] != 0, "baskasi birakti"); });
        Test("Reset ve program sirasinda jog yok", delegate
        { M.Reset = true; Dogru(J.Bas(1, 1, 0, 1) != null, "reset"); M.Reset = false; M.Durum = 1; Dogru(J.Bas(1, 1, 0, 1) != null && J.Adim(0, 1, 1) != null && J.Sifirla(0) != null, "program"); Dogru(M.Basilan.Count == 0, "dugmeye basildi"); });
        Test("jog sirasinda program baslarsa jog durur", delegate { J.Bas(1, 1, 0, 1); Gec(200, 1); M.Durum = 1; Gec(25, 1); Dogru(M.Hedef[0] == 0, "durmadi"); });
        Test("adim tam mesafe gider, Mach3 ayarlari geri gelir", delegate
        { M.AdimBoyu = 7; Dogru(J.Adim(0, -1, 0.1) == null, "red"); Dogru(M.AdimBoyu == 7 && M.Kip == 0, "geri gelmedi"); Gec(500); Dogru(Math.Abs(M.Konum[0] + 0.1) < 1e-9, "mesafe " + M.Konum[0]); });
        Test("ust uste adimlar toplanir", delegate
        { for (int i = 0; i < 3; i++) { Dogru(J.Adim(1, 1, 1) == null, "red " + i); Gec(50); } Gec(1000); Dogru(Math.Abs(M.Konum[1] - 3) < 1e-9, "" + M.Konum[1]); });
        Test("Shift basiliyken adim surekli jog'a donusmez", delegate
        { M.Shift = true; J.Adim(0, 1, 1); Gec(1000); Dogru(Durgun() && M.Konum[0] < 1, "kacti " + M.Konum[0]); });
        Test("adim siniri", delegate
        { foreach (double d in new double[] { 0, -1, 100.1, double.NaN, double.PositiveInfinity }) Dogru(J.Adim(0, 1, d) != null, "" + d); Dogru(M.Basilan.Count == 0, "basildi"); });
        Test("adim kipi jog bitince geri gelir", delegate { M.Kip = 1; J.Bas(1, 1, 0, 1); Gec(300, 1); Dogru(M.Hiz[0] > 0, "surekli degil"); J.Birak(1, 1); Gec(700); Dogru(M.Kip == 1 && Durgun(), "kip"); });
        Test("MPG kipinde de calisir", delegate { M.Kip = 2; J.Bas(1, 1, 0, 1); Gec(100, 1); Dogru(M.Hiz[0] > 0, "gitmedi"); });
        Test("acil durdur ikinci basista Reset'i KALDIRMAZ", delegate
        { J.Bas(1, 1, 0, 1); Gec(200, 1); J.AcilDurdur(); J.AcilDurdur(); Dogru(M.Reset && Durgun(), "reset kalkti"); J.ResettenCik(); J.ResettenCik(); Dogru(!M.Reset, "cikmadi"); });
        Test("sifirlama ve hiz", delegate
        { M.Konum[2] = 12.5; Dogru(J.Sifirla(2) == null && M.Dro(802) == 0, "sifir"); Dogru(J.HizAyarla(25) == null && M.JogYuzde == 25, "hiz"); Dogru(J.HizAyarla(0) != null && J.HizAyarla(101) != null && J.HizAyarla(double.NaN) != null, "sinir"); });
        Test("koordinat yazma: eksen ve makine konumu oynamaz", delegate
        { M.Konum[0] = 50; M.Ofset[0] = 20; Dogru(J.KonumYaz(0, -12.5) == null, "red"); Gec(2000); Dogru(M.Dro(800) == -12.5 && M.Dro(83) == 50 && Uyari.Count == 0, "deger"); });
        Test("koordinat kabul edilmezse uyarir", delegate { M.KonumReddet = true; J.KonumYaz(1, 5); Gec(1400); Dogru(Uyari.Count == 0, "erken"); Gec(200); Dogru(Uyari.Count == 1, "uyari yok"); });
        Test("koordinat: reset, program, jog ve sacma degerde red", delegate
        {
            Dogru(J.KonumYaz(0, double.NaN) != null && J.KonumYaz(0, 1e9) != null && J.KonumYaz(3, 0) != null, "sinir");
            M.Reset = true; Dogru(J.KonumYaz(0, 1) != null, "reset"); M.Reset = false; M.Durum = 1; Dogru(J.KonumYaz(0, 1) != null, "program"); M.Durum = 0;
            J.Bas(1, 1, 0, 1); Dogru(J.KonumYaz(0, 1) != null, "jog"); Dogru(M.Ofset[0] == 0, "yazildi");
        });
        Action merkezKur = delegate { M.Konum[0] = 60; M.Konum[1] = 30; M.Konum[2] = 5; M.Ofset[0] = 10; };
        Test("merkeze gider, Z oynamaz, G91 geri gelir", delegate
        { merkezKur(); M.Artimli = true; Dogru(J.MerkezeGit(1, true, false) == null, "red"); Gec(4000); Dogru(M.Dro(800) == 0 && M.Dro(801) == 0 && M.Konum[2] == 5 && M.Artimli && !J.MerkezeGidiyor, "varmadi"); });
        Test("merkez: Z asagidayken, resette, programda, jogda red", delegate
        {
            merkezKur(); M.Konum[2] = 0; Dogru(J.MerkezeGit(1, true, false) != null, "Z"); M.Konum[2] = 5; M.Reset = true; Dogru(J.MerkezeGit(1, true, false) != null, "reset"); M.Reset = false;
            M.Durum = 1; Dogru(J.MerkezeGit(1, true, false) != null, "program"); M.Durum = 0; J.Bas(1, 1, 0, 1); Dogru(J.MerkezeGit(1, true, false) != null, "jog"); Dogru(!J.MerkezeGidiyor, "gidiyor");
        });
        Test("merkeze giderken cihaz koparsa ya da dur denirse durur", delegate
        {
            foreach (bool kop in new bool[] { true, false })
            {
                Kur(); merkezKur(); J.MerkezeGit(1, true, false); Gec(500); Dogru(J.Bas(2, 1, 0, 1) != null && J.ProgramBasla(1) != null, "izin");
                J.IstemciKoptu(2); Gec(100); Dogru(J.MerkezeGidiyor, "baskasi durdurdu");
                if (kop) J.IstemciKoptu(1); else J.HepsiniDurdur();
                Gec(100); double x = M.Konum[0]; Gec(2500); Dogru(x > 20 && M.Konum[0] == x && !M.Reset && !J.MerkezeGidiyor, "durmadi");
            }
        });
        Test("merkeze gidis durmazsa Reset", delegate { merkezKur(); M.Konum[0] = 500; J.MerkezeGit(1, true, false); Gec(300); M.DurdurSagir = true; J.HepsiniDurdur(); Gec(2200); Dogru(M.Reset && Uyari.Count == 1, "reset yok"); });
        Test("merkez Z: once XY, sonra Z; F ve G91 geri gelir", delegate
        {
            merkezKur(); M.Artimli = true; Dogru(J.MerkezeGit(1, true, true) == null, "red");
            for (int i = 0; i < 400 && J.MerkezeGidiyor; i++) { Gec(25); if (M.Konum[2] != 5) Dogru(M.Dro(800) == 0 && M.Dro(801) == 0, "Z erken indi"); }
            Dogru(M.Dro(802) == 0 && M.Dro(800) == 0 && M.Dro(801) == 0 && M.F == 2400 && M.Artimli && !J.MerkezeGidiyor, "varmadi");
        });
        Test("merkez: yavas kalkista da Z en son gider, kopunca ve kalkistan once durdurulunca durur", delegate
        {
            foreach (double g in new double[] { 0.06, 0.4, 1.2 })
            {
                Kur(); merkezKur(); M.MdiGecikme = g; J.MerkezeGit(1, true, true);
                for (int i = 0; i < 600 && J.MerkezeGidiyor; i++) { Gec(25); if (M.Konum[2] != 5) Dogru(M.Dro(800) == 0 && M.Dro(801) == 0, "Z erken " + g); }
                Dogru(M.Dro(800) == 0 && M.Dro(802) == 0 && Uyari.Count == 0, "varmadi " + g);
                Kur(); merkezKur(); M.MdiGecikme = g; J.MerkezeGit(1, true, true); Gec((int)(g * 1000) + 500); Dogru(J.MerkezeGidiyor, "erken bitti " + g);
                J.IstemciKoptu(1); Gec(100); double x = M.Konum[0]; Gec(3000); Dogru(x > 20 && M.Konum[0] == x && M.Konum[2] == 5 && !M.Reset && !J.MerkezeGidiyor, "kopunca durmadi " + g);
            }
            Kur(); merkezKur(); J.MerkezeGit(1, true, true); Gec(100); Dogru(J.Bas(2, 1, 0, 1) != null, "arada jog"); J.HepsiniDurdur(); Gec(1000); double k = M.Konum[0]; Gec(3000);
            Dogru(M.Konum[0] == k && k > 40 && M.Konum[2] == 5 && !M.Reset && !J.MerkezeGidiyor, "kalkistan once durmadi " + k);
        });
        Test("merkez Z: yolda durdurulursa Z hic inmez", delegate
        { merkezKur(); J.MerkezeGit(1, true, true); Gec(500); J.HepsiniDurdur(); Gec(5000); Dogru(M.Konum[2] == 5 && !J.MerkezeGidiyor && !M.Reset, "indi " + M.Konum[2]); });
        Test("merkez Z: XY'ye varilamazsa Z inmez", delegate
        { merkezKur(); J.MerkezeGit(1, true, true); Gec(500); M.Dugme(1003); Gec(5000); Dogru(M.Konum[2] == 5 && Uyari.Count == 1 && !J.MerkezeGidiyor, "indi"); });
        Test("merkez yalniz Z: XY oynamaz, Z sifirin altindan da cikar", delegate
        { merkezKur(); M.Konum[2] = -3; Dogru(J.MerkezeGit(1, false, true) == null, "red"); Gec(3000); Dogru(M.Konum[2] == 0 && M.Konum[0] == 60 && M.Konum[1] == 30, "konum"); Dogru(J.MerkezeGit(1, false, false) != null, "bos secim"); });
        Test("hizlandirma: jog durmadan hizlanir, birakinca eski hiza doner", delegate
        {
            M.JogYuzde = 5; J.Bas(1, 1, 0, 1); Gec(500, 1); double v = M.Hiz[0]; Dogru(v > 6 && v < 7, "yavas hiz " + v);
            for (int i = 0; i < 6; i++) { J.HizliBas(1); Gec(100, 1); Dogru(M.Hiz[0] >= v, "yavasladi"); }
            Dogru(M.Hiz[0] > 133 && J.AyarliHiz == 5, "hizlanmadi"); J.HizliBirak(1); Gec(600, 1); Dogru(Math.Abs(M.Hiz[0] - v) < 0.01 && M.JogYuzde == 5, "geri donmedi");
            J.Birak(1, 1); Gec(600); Dogru(Durgun() && !M.Reset, "durmadi");
        });
        Test("hizlandirma: susma, kopma ve durdurmada eski hiz geri gelir", delegate
        {
            for (int k = 0; k < 3; k++)
            {
                Kur(); M.JogYuzde = 5; J.HizliBas(1); J.HizliBirak(2); Dogru(M.JogYuzde == 100, "baskasi birakti");
                if (k == 0) Gec(550); else if (k == 1) J.IstemciKoptu(1); else J.HepsiniDurdur();
                Dogru(M.JogYuzde == 5 && !J.Hizli && Durgun(), "geri gelmedi " + k);
            }
        });
        Test("hiz kaydiricisi suren jog'a etki eder, birakilani baslatmaz", delegate
        {
            M.JogYuzde = 10; J.Bas(1, 1, 1, -1); Gec(300, 1); J.HizAyarla(50); Gec(500, 1); Dogru(Math.Abs(M.Hiz[1] + 66.65) < 0.1, "" + M.Hiz[1]);
            J.HizliBas(1); J.HizAyarla(20); Dogru(M.JogYuzde == 100, "hizliyken yazdi"); J.HizliBirak(1); Dogru(M.JogYuzde == 20, "20 degil");
            J.Birak(1, 1); J.HizliBas(1); J.HizAyarla(90); J.HizliBirak(1); Gec(700); Dogru(Durgun() && !J.JogVar, "yeniden basladi");
        });
        Test("kesim hizi program calisirken degisir", delegate
        { M.Durum = 1; Dogru(J.KesimHizi(150) == null && M.Kesim == 150, "yazilmadi"); Dogru(J.KesimHizi(0) != null && J.KesimHizi(251) != null && J.KesimHizi(double.NaN) != null && M.Kesim == 150, "sinir"); });
        Test("spindle acilir kapanir, tekrar komut ters cevirmez", delegate
        { Dogru(J.Spindle(true) == null && J.Spindle(true) == null && M.Donuyor, "ac"); Gec(2000); Dogru(J.Spindle(false) == null && J.Spindle(false) == null && !M.Donuyor, "kapat"); Gec(6000); Dogru(Uyari.Count == 0, "uyari"); });
        Test("spindle: resette ve jogda acilmaz, programda degismez", delegate
        {
            M.Reset = true; Dogru(J.Spindle(true) != null, "reset"); M.Reset = false; J.Bas(1, 1, 0, 1); Dogru(J.Spindle(true) != null && !M.Donuyor, "jog"); J.Birak(1, 1); Gec(800);
            J.Spindle(true); M.Durum = 1; Dogru(J.Spindle(false) != null && M.Donuyor, "programda kapandi"); J.AcilDurdur(); Dogru(!M.Donuyor, "acil");
        });
        Test("spindle uymazsa uyarir", delegate { M.Donuyor = true; M.SpindleSagir = true; J.Spindle(false); Gec(4900); Dogru(Uyari.Count == 0, "erken"); Gec(300); Dogru(Uyari.Count == 1, "uyari yok"); });
        Test("basa sarma: durunca satiri sifirlar, calisirken ve bekletilirken reddeder", delegate
        {
            M.Dugme(1000); Gec(1000); double s = M.Satir; Dogru(s > 5, "ilerlemedi"); Dogru(J.BasaSar() != null && M.Satir >= s, "calisirken sardi");
            M.Bekliyor = true; s = M.Satir; Dogru(J.BasaSar() != null && M.Satir == s, "bekletilirken sardi"); M.Bekliyor = false;
            J.ProgramDurdur(); Gec(100); s = M.Satir; Dogru(M.Satir == s, "durdurmak sifirladi"); Dogru(J.BasaSar() == null && M.Satir == 0 && Durgun(), "sarmadi");
        });
        Action duraklat = delegate { M.Konum[2] = 5; M.Donuyor = true; Dogru(J.ProgramBasla(1) == null, "baslamadi"); Gec(1000); M.Konum[2] = -2; J.ProgramDuraklat(); Gec(1000); };
        Func<bool> suruyor = delegate { return M.Durum == 1 && M.Pencere == 0 && Uyari.Count == 0 && J.Durak == null && !M.Durakta; };
        Test("duraklat, dokunmadan devam et", delegate
        {
            duraklat(); double s = M.Satir; Dogru(J.Durak != null && s > 30 && !J.ProgramCalisiyor, "duraklamadi");
            Dogru(J.ProgramBasla(1) == null, "red"); Gec(400); Dogru(suruyor() && M.Satir > s, "devam etmedi"); Gec(4000); Dogru(Uyari.Count == 0, "uyari");
        });
        Test("duraklatirken acele devam: soylenir, sonra calisir", delegate
        { M.Donuyor = true; J.ProgramBasla(1); Gec(1000); J.ProgramDuraklat(); Gec(100); Dogru(J.ProgramBasla(1) != null && J.Bas(1, 1, 0, 1) != null, "erken izin"); Gec(1000); Dogru(J.ProgramBasla(1) == null, "red"); Gec(400); Dogru(suruyor(), "devam etmedi"); });
        Test("duraklat, jog ile uzaklas, devam: once yerine doner (Z en son), pencere acilmaz", delegate
        {
            duraklat(); double[] d = (double[])J.Durak.Clone(); double s = M.Satir;
            J.Bas(1, 1, 2, 1); Gec(1000, 1); J.Birak(1, 1); Gec(800); J.Bas(1, 2, 0, 1); Gec(400, 2); J.Birak(1, 2); Gec(800); J.Adim(1, -1, 10); Gec(1500);
            Dogru(M.Konum[0] - d[0] > 20 && M.Konum[2] > 5, "senaryo"); double ust = M.Konum[2];
            Dogru(J.ProgramBasla(1) == null, "red"); Gec(100); Dogru(J.DurakDonuyor && J.Bas(2, 9, 0, 1) != null, "arada jog");
            for (int i = 0; i < 2000 && M.Durum != 1; i++) { Gec(25); if (M.Konum[2] < ust - 0.1) Dogru(Math.Abs(M.Konum[0] - d[0]) < 0.06 && Math.Abs(M.Konum[1] - d[1]) < 0.3, "Z erken"); }
            Dogru(suruyor() && Math.Abs(M.Konum[2] - d[2]) < 0.06 && M.Satir >= s, "devam etmedi"); Dogru(M.AdimBoyu == 1 && M.Kip == 0, "ayar");
        });
        Test("devam: Z malzemedeyken yana donmez, spindle kapaliysa baslamaz", delegate
        {
            duraklat(); J.Adim(0, 1, 3); Gec(1000); Dogru(J.ProgramBasla(1) != null, "Z"); J.Adim(0, -1, 3); Gec(1000);
            M.Donuyor = false; Dogru(J.ProgramBasla(1) != null && M.Durum == 0, "spindle"); M.Donuyor = true; Dogru(J.ProgramBasla(1) == null, "red"); Gec(500); Dogru(suruyor(), "devam etmedi");
        });
        Test("donuste kopma, duraklat ve spindle durmasi programi baslatmaz; sonra devam edilebilir", delegate
        {
            for (int k = 0; k < 4; k++)
            {
                Kur(); duraklat(); J.Adim(2, 1, 60); Gec(3000); J.ProgramBasla(1); Gec(400); Dogru(J.DurakDonuyor, "donmuyor");
                if (k == 0) J.IstemciKoptu(1); else if (k == 1) J.ProgramDuraklat(); else if (k == 2) J.HepsiniDurdur(); else M.Donuyor = false;
                double z = M.Konum[2]; Gec(5000); Dogru(M.Durum == 0 && !J.DurakDonuyor && J.Durak != null && z - M.Konum[2] < 10.1, "basladi " + k);
                M.Donuyor = true; Uyari.Clear(); Dogru(J.ProgramBasla(1) == null, "ikinci red"); Gec(15000); Dogru(suruyor(), "ikinci devam " + k);
            }
        });
        Test("duraklatilmisken konuma gidilmez; durdur, basa sar, acil ve PC'den devam kaydi siler", delegate
        {
            for (int k = 0; k < 4; k++)
            {
                Kur(); duraklat(); Dogru(J.MerkezeGit(1, false, true) != null && !J.MerkezeGidiyor, "gitti");
                if (k == 0) J.ProgramDurdur(); else if (k == 1) Dogru(J.BasaSar() == null, "sarmadi"); else if (k == 2) J.AcilDurdur(); else M.Dugme(1000);
                Gec(50); Dogru(J.Durak == null, "kayit kaldi " + k);
            }
        });
        Test("PC'den duraklatilip oynatilmissa: baslamadigi soylenir", delegate
        { J.ProgramBasla(1); Gec(1000); M.Dugme(1001); Gec(1000); M.Konum[0] += 5; J.ProgramBasla(1); Gec(2400); Dogru(Uyari.Count == 0, "erken"); Gec(300); Dogru(Uyari.Count == 1 && M.Pencere == 1, "uyari yok"); });
        double? yok = null;
        Action<int> git = delegate(int azami) { double z = M.Konum[2]; for (int i = 0; i < azami && J.MerkezeGidiyor; i++) { double x = M.Konum[0], y = M.Konum[1]; z = M.Konum[2]; Gec(25); Dogru((M.Konum[0] == x && M.Konum[1] == y) || M.Konum[2] == z, "XY ile Z birlikte oynadi"); } };
        Test("konuma git: tek eksen ve birlesik, alcalirken Z en son", delegate
        {
            merkezKur(); Dogru(J.Git(1, new double?[] { 12.5, yok, yok }) == null, "red"); git(400); Dogru(M.Dro(800) == 12.5 && M.Konum[1] == 30 && M.Konum[2] == 5 && M.F == 2400, "yalniz X");
            Dogru(J.Git(1, new double?[] { -3, 8, 1 }) == null, "red"); for (int i = 0; i < 400 && J.MerkezeGidiyor; i++) { Gec(25); if (M.Konum[2] != 5) Dogru(M.Dro(800) == -3 && M.Dro(801) == 8, "Z erken indi"); }
            Dogru(M.Dro(800) == -3 && M.Dro(801) == 8 && M.Dro(802) == 1 && Uyari.Count == 0, "varmadi");
        });
        Test("konuma git: yukselirken once Z; malzeme icinde yana yavas", delegate
        {
            merkezKur(); M.Konum[2] = -2; J.Git(1, new double?[] { 0, yok, 10 }); for (int i = 0; i < 400 && J.MerkezeGidiyor; i++) { Gec(25); if (M.Konum[0] != 60) Dogru(M.Konum[2] == 10, "X erken"); } Dogru(M.Dro(800) == 0 && M.Konum[2] == 10, "varmadi");
            List<string> o = new List<string>(); M.Olay = o.Add; M.Konum[2] = -2; J.Git(1, new double?[] { 5, yok, yok }); git(400); Dogru(o[0] == "MDI G90G1X5F600" && M.Dro(800) == 5 && M.F == 2400, "yavas degil: " + o[0]);
        });
        Test("konuma git: sacma deger, bos secim, reset, program, jog red; dur deyince durur", delegate
        {
            merkezKur(); foreach (double d in new double[] { double.NaN, double.PositiveInfinity, 1e6 }) Dogru(J.Git(1, new double?[] { d, yok, yok }) != null, "" + d);
            double?[] h = { 0, yok, yok }; Dogru(J.Git(1, new double?[3]) != null, "bos"); M.Reset = true; Dogru(J.Git(1, h) != null, "reset"); M.Reset = false; M.Durum = 1; Dogru(J.Git(1, h) != null, "program"); M.Durum = 0;
            J.Bas(1, 1, 1, 1); Dogru(J.Git(1, h) != null, "jog"); J.Birak(1, 1); Gec(800); Dogru(J.Git(1, h) == null, "red"); Gec(500); J.IstemciKoptu(1); Gec(3000); Dogru(M.Konum[0] > 20 && !J.MerkezeGidiyor && !M.Reset, "durmadi");
        });
        Test("jog varken program baslamaz, sifirlanmaz", delegate { J.Bas(1, 1, 0, 1); Dogru(J.ProgramBasla(1) != null && J.Sifirla(0) != null, "izin"); });
        Test("yalniz yerel ag", delegate
        { foreach (string s in "127.0.0.1 10.1.2.3 192.168.1.5 172.16.0.1 172.31.9.9".Split(' ')) Dogru(Sunucu.YerelAg(IPAddress.Parse(s)), s); foreach (string s in "8.8.8.8 172.32.0.1 192.169.1.1".Split(' ')) Dogru(!Sunucu.YerelAg(IPAddress.Parse(s)), s); });
        Test("bozuk ayarlar duzeltilir", delegate
        { Ayar a = new Ayar { port = 1, adimlar = new double[] { -1, 500, double.NaN }, hizlar = null, ters = new bool[1], pin = "abc" }; Dogru(a.Duzelt() && a.port == 8030 && a.adimlar.Length == 4 && a.hizlar.Length == 4 && a.ters.Length == 3 && Ayar.PinGecerli(a.pin), "duzelmedi"); });
        Test("telefon port ve PIN degistiremez", delegate
        { Ayar a = new Ayar { pin = "1234" }.TelefondanGuncelle("{\"port\":9999,\"pin\":\"0000\",\"adimlar\":[5]}"); Dogru(a.port == 8030 && a.pin == "1234" && a.adimlar[0] == 5, "degisti"); });
        Console.WriteLine(_gecen + " gecti, " + _kalan + " kaldi");
        return _kalan == 0 ? 0 : 1;
    }
}
