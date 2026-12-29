// Mach3 R2.63 + hareket kartının jog davranışı. Kurallar Mach3.exe'nin
// JogOn (50DBC0) / JogOff (50E020) rutinlerinden okundu, tahmin değildir.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Mach3Uzaktan;

public sealed class SahteMakine : IMach
{
    public double[] Konum = new double[3], Ofset = new double[3], Hiz = new double[3], Hedef = new double[3];
    bool _program;
    double?[] _adimHedef = new double?[3];
    public int Kip;                 // 0 Sürekli, 1 Adım, 2 MPG
    public int Durum;               // 0 boş, 1 çalışıyor
    public bool Reset, Shift, Ctrl, KartSagir, Bekliyor;
    public double Satir;            // yürütülen satır (DRO 816)
    public bool KonumReddet;        // iş koordinatı yazma yok sayılır
    public double JogYuzde = 100, AdimBoyu = 1;
    public List<int> Basilan = new List<int>();
    public Action<string> Olay = delegate { };
    static readonly double[] Azami = { 133.3, 133.3, 16.67 };
    const double Ivme = 600;

    public bool Donuyor, SpindleSagir;
    public bool Artimli, DurdurSagir; public double Kesim = 100, F = 2400;
    // Gerçek Mach3'te görüldü (olaylar.log): MDI'da meşgul lambası önce ~50 ms yanıp SÖNER, eksenler sonra kalkar.
    public double MdiGecikme = 0.2; double _mdiSure; Action _mdiHareket; bool _mdiYanik;
    void MdiKalk(Action a) { _mdiHareket = a; _mdiSure = 0; _mdiYanik = true; }
    public void Mdi(string s)
    {
        Olay("MDI " + s);
        if (s == "G91") Artimli = true;
        else if (Regex.IsMatch(s, @"^G90(G0(X-?[\d.]+)?(Y-?[\d.]+)?|G1((X-?[\d.]+)?(Y-?[\d.]+)?|Z-?[\d.]+)F600)$") && Regex.IsMatch(s, "[XYZ]"))      // X Y ile Z asla aynı satırda olmamalı
        {
            double?[] h = new double?[3]; Artimli = false; if (s.EndsWith("F600")) F = 600;
            foreach (Match m in Regex.Matches(s, @"([XYZ])(-?[\d.]+)")) { int e = "XYZ".IndexOf(m.Groups[1].Value); h[e] = Ofset[e] + double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture); }
            MdiKalk(delegate { for (int i = 0; i < 3; i++) if (h[i].HasValue) _adimHedef[i] = h[i]; Durum = 1; });
        }
        else if (s[0] == 'F') F = double.Parse(s.Substring(1), System.Globalization.CultureInfo.InvariantCulture);
        else throw new Exception("beklenmeyen MDI: " + s);
    }

    // Duraklatma (Mach3.exe 5138B0 / 511B20): üç lamba da söner; eksen oynatılmışsa Başlat devam
    // etmez, PC ekranında pencere açılır; eksen hareket ederken gelen Başlat yok sayılır.
    public bool Durakta; public int Pencere; public double[] DurakYeri; double _yavasla;
    void BaslaBasildi()
    {
        if (Reset || Durum != 0 || _yavasla > 0 || Hiz[0] != 0 || Hiz[1] != 0 || Hiz[2] != 0) { Olay("BASLA YOK SAYILDI"); return; }
        if (Durakta)
            for (int i = 0; i < 3; i++) if (Math.Abs(Konum[i] - DurakYeri[i]) > 0.1) { Pencere++; Olay("PENCERE"); return; }
        if (!Durakta && !_durdu) Satir = 0;
        Durakta = _durdu = false; Durum = 1; Bekliyor = false; _program = true; Olay("BASLA");
    }
    bool _durdu;

    public void Dugme(int k)
    {
        Basilan.Add(k);
        if (k == 275) Kip = 1;
        else if (k == 276) Kip = 0;
        else if (k == 110) { if (!SpindleSagir) Donuyor = !Donuyor; Olay("SPINDLE " + Donuyor); }
        else if (k >= 307 && k <= 312) JogOn((k - 307) / 2, (k - 307) % 2 == 0 ? 1 : -1);
        else if (k >= 334 && k <= 336) JogOff(k - 334);
        else if (k == 1021) { Reset = !Reset; if (Reset) { Donuyor = false; _mdiHareket = null; _mdiYanik = false; _program = Durakta = false; Durum = 0; Bekliyor = false; for (int i = 0; i < 3; i++) { Hiz[i] = Hedef[i] = 0; _adimHedef[i] = null; } } Olay("RESET " + Reset); }
        else if (k == 1000) BaslaBasildi();
        else if (k == 1001) { if (Durum == 1 && _program) { _program = false; Durum = 0; _yavasla = 0.2; Durakta = true; } Olay("DURAKLAT"); }
        else if (k == 1002) { Satir = 0; Durakta = _durdu = false; Olay("BASASAR"); }
        else if (k == 1003 && DurdurSagir) { }
        else if (k == 1003) { _adimHedef = new double?[3]; _durdu |= _program || Durakta; Durakta = false; Durum = 0; Bekliyor = false; _program = false; Olay("DURDUR"); }
        else if (k >= 1008 && k <= 1010) { if (!Reset) Ofset[k - 1008] = Konum[k - 1008]; Olay("SIFIR " + (k - 1008)); }
    }

    void JogOn(int e, int yon)
    {
        if (Kip == 2) return;
        if ((Kip == 1 && !Shift) || Ctrl) { _adimHedef[e] = (_adimHedef[e] ?? Konum[e]) + yon * AdimBoyu; Durum = 5; Olay("ADIM " + e + " " + yon * AdimBoyu); }
        else { Hedef[e] = yon * Azami[e] * JogYuzde / 100; Olay("JOGON " + e + " " + yon); }
    }

    void JogOff(int e)
    {
        if ((Kip == 1 && !Shift) || Ctrl) return;      // karta iletilmez!
        if (KartSagir) return;
        if (Hedef[e] != 0) Olay("JOGOFF " + e);
        Hedef[e] = 0;
    }

    public void Ilerle(double dt)
    {
        bool adimVar = false, bitti = false;
        if (_mdiHareket != null)
        {
            _mdiSure += dt;
            if (_mdiSure > 0.05) _mdiYanik = false;
            if (_mdiSure > MdiGecikme) { Action a = _mdiHareket; _mdiHareket = null; a(); }
        }
        if (_program && Durum == 1 && !Bekliyor) { Satir += 40 * dt; Konum[1] += 5 * dt; }
        if (_yavasla > 0) { _yavasla -= dt; Konum[1] += 2 * dt; if (_yavasla <= 0) DurakYeri = (double[])Konum.Clone(); }
        for (int i = 0; i < 3; i++)
        {
            if (_adimHedef[i].HasValue)
            {
                double f = _adimHedef[i].Value - Konum[i], y = 30 * dt;
                if (Math.Abs(f) <= y) { Konum[i] = _adimHedef[i].Value; _adimHedef[i] = null; bitti = true; } else { Konum[i] += Math.Sign(f) * y; adimVar = true; }
                continue;
            }
            double d = Hedef[i] - Hiz[i], a = Ivme * dt;
            Hiz[i] += Math.Abs(d) < a ? d : Math.Sign(d) * a;
            Konum[i] += Hiz[i] * dt;
        }
        if (bitti && !adimVar) Durum = 0;
    }

    public double Dro(int k)
    {
        if (k == 3) return JogYuzde;
        if (k >= 83 && k <= 85) return Konum[k - 83];
        if (k >= 800 && k <= 802) return Konum[k - 800] - Ofset[k - 800];
        if (k == 816) return Math.Floor(Satir);
        if (k == 828) return AdimBoyu;
        if (k == 821) return Kesim;
        if (k == 818) return F;
        if (k == 817) return 18000;
        if (k == 813) return Durum == 1 && !Bekliyor ? 24 * Kesim : 0;
        return 0;
    }
    public void DroYaz(int k, double d)
    {
        if (k == 3) { if (d > 0 && d <= 100) JogYuzde = d; }
        else if (k >= 800 && k <= 802) { if (!KonumReddet) Ofset[k - 800] = Konum[k - 800] - d; Olay("KONUM " + (k - 800)); }   // Mach3: G10 L2
        else if (k == 821) { if (d > 0.01 && d < 300) Kesim = d; }
        else if (k == 828) { if (d > 0) AdimBoyu = d; }
    }
    public bool Led(int k)
    {
        if (k == 800) return Reset;
        if (k == 49) return Artimli;
        if (k == 11) return Donuyor;
        if (k == 803) return Durum != 0 || _mdiYanik;
        if (k == 804) return Durum == 1;
        if (k == 805) return Bekliyor;
        if (k == 819) return Kip == 1;
        return false;
    }
}
