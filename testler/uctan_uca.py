"""Sahte Mach3 içinde çalışan gerçek DLL'i ağdan sınar.
Önce: araclar/test.ps1 -Ekran   Sonra: python testler/uctan_uca.py <sahte mach3 çıktı dosyası>"""
import base64, json, os, socket, struct, sys, time

PORT, GUNLUK = 8031, sys.argv[1]
KAYNAK = f"http://127.0.0.1:{PORT}"

class WS:
    def __init__(s, kaynak=KAYNAK):
        s.s = socket.create_connection(("127.0.0.1", PORT), 5); s.s.setsockopt(6, 1, 1); s.b = b""
        s.s.sendall((f"GET /ws HTTP/1.1\r\nHost: 127.0.0.1:{PORT}\r\nOrigin: {kaynak}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
                     f"Sec-WebSocket-Version: 13\r\nSec-WebSocket-Key: {base64.b64encode(os.urandom(16)).decode()}\r\n\r\n").encode())
        while b"\r\n\r\n" not in s.b:
            v = s.s.recv(4096)
            if not v: break
            s.b += v
        bas, _, s.b = s.b.partition(b"\r\n\r\n"); s.kod = int(bas.split()[1])
    def yaz(s, m):
        v = m.encode(); k = os.urandom(4)
        u = bytes([0x81, 0x80 | len(v)]) if len(v) < 126 else bytes([0x81, 0xFE]) + struct.pack(">H", len(v))
        s.s.sendall(u + k + bytes(c ^ k[i & 3] for i, c in enumerate(v)))
    def taze(s, m): s.b = b""; s.yaz(f"{m} @{s.oku('durum')['an']}")      # hareket komutu: son durumun zamanıyla
    def oku(s, tur, sure=2.0):
        son = time.time() + sure
        while time.time() < son:
            while len(s.b) >= 2:
                n = s.b[1] & 127; o = 2
                if n == 126:
                    if len(s.b) < 4: break
                    n = struct.unpack(">H", s.b[2:4])[0]; o = 4
                if len(s.b) < o + n: break
                m, s.b = s.b[o:o + n], s.b[o + n:]
                d = json.loads(m)
                if d["t"] == tur: return d
            s.s.settimeout(max(.01, son - time.time()))
            try: v = s.s.recv(65536)
            except TimeoutError: return None
            if not v: return None
            s.b += v
    def giris(s): s.yaz("giris 1234"); assert s.oku("giris")["tamam"]; return s

def olaylar(): return [x.split(" ", 1) for x in open(GUNLUK, encoding="utf-8", errors="replace").read().splitlines() if x[:1].isdigit()]
def bekle(f, sure=3, ne=""):
    son = time.time() + sure
    while time.time() < son:
        if f(): return
        time.sleep(.02)
    raise AssertionError(ne)
def durdu(w):
    w.b = b""
    for _ in range(80):
        d = w.oku("durum")
        if d and not any(d["jog"]): return d
    raise AssertionError("eksen durmadı")

def t_gecikme():
    w = WS().giris(); ac, kapa = [], []; an = durdu(w)["an"]
    for i in range(25):
        yon = "+-"[i % 2]; n0 = len(olaylar()); t = time.time() * 1000
        w.yaz(f"bas {i+1} X {yon} @{an}"); time.sleep(.08); t2 = time.time() * 1000; w.yaz(f"birak {i+1}"); an = durdu(w)["an"]
        y = olaylar()[n0:]; ac.append(float(y[0][0]) - t); kapa.append(float(y[1][0]) - t2)
    ac.sort(); kapa.sort()
    print(f"  basma->JogOn  ortanca {ac[12]:.1f} ms, en kötü {ac[-1]:.1f} ms | bırakma->JogOff ortanca {kapa[12]:.1f} ms, en kötü {kapa[-1]:.1f} ms")
    assert ac[-1] < 60 and kapa[-1] < 60
def t_kesintisiz():
    w = WS().giris(); n0 = len(olaylar()); w.taze("bas 1 Y +")
    for _ in range(20): time.sleep(.1); w.yaz("canli 1")
    assert [o[1] for o in olaylar()[n0:]] == ["JOGON 1 1"], olaylar()[n0:]
    w.yaz("birak 1"); durdu(w)
def t_kopma():
    w, g = WS().giris(), WS().giris(); w.taze("bas 1 X +"); time.sleep(.2); w.s.close(); durdu(g)
def t_susma():
    w = WS().giris(); w.taze("bas 1 X -"); time.sleep(.9); assert not any(durdu(w)["jog"])
def t_yabanci_site(): assert WS("http://kotu.example").kod == 403
def t_girissiz():
    w = WS(); n0 = len(olaylar()); w.yaz("bas 1 X +"); assert w.oku("giris")["tamam"] is False; time.sleep(.2); assert len(olaylar()) == n0
    WS().giris()
def t_bozuk():
    w = WS().giris(); n0 = len(olaylar())
    for m in ("bas", "bas x X +", "bas 1 Q +", "adim X + NaN", "adim X + 1e9", "adim X + 0,1", "hiz -5", "ayar {", "ayar null", "a" * 3000, "sifirla", "program x", "konum X", "konum X abc", "konum X 1,5", "konum Q 1", "konum X 1e9", "kesim 0", "kesim 999", "spindle", "spindle x", "merkezz", "merkez", "merkez q", "hizli", "git", "git is", "git is X", "git is X1 X2", "git is Q1", "git is X1,5", "git is XNaN", "git is X1e9", "git yan X1", "git is 5"):
        w.yaz(m); assert w.oku("mesaj"), m
        w.taze(m); assert w.oku("mesaj"), m
    assert len(olaylar()) == n0, olaylar()[n0:]
def t_adim():
    w = WS().giris(); x = durdu(w)["makine"][0]; w.taze("adim X + 0.1"); time.sleep(.5); assert abs(durdu(w)["makine"][0] - x - .1) < 1e-6
def t_bayat():
    """Wi-Fi takılıp açılınca biriken komutlar tezgâhı oynatmamalı; durdurma her zaman geçmeli."""
    w = WS().giris(); durdu(w); an = w.oku("durum")["an"]; time.sleep(1.8); n0 = len(olaylar())
    for m in ("bas 1 X +", "adim X + 10", "sifirla X", "konum X 5", "merkez xy", "merkez xyz", "git is X5", "git fark X5", "spindle ac", "kesim 50", "program basla", "resetcik"):
        w.yaz(f"{m} @{an}"); assert "geç" in w.oku("mesaj")["m"], m
    time.sleep(.2); assert len(olaylar()) == n0, olaylar()[n0:]
    w.taze("bas 2 X +"); time.sleep(.1); w.yaz("dur"); assert not any(durdu(w)["jog"])
def t_konum():
    w = WS().giris(); once = durdu(w); w.taze("konum X -12.5"); time.sleep(.3); w.b = b""; d = w.oku("durum")
    assert d["is"][0] == -12.5 and d["makine"] == once["makine"], d
def t_merkez():
    w = WS().giris(); d = durdu(w)
    if d["is"][2] <= 0: w.taze("merkez xy"); assert "Z" in w.oku("mesaj")["m"]
    w.taze("konum Z 5"); time.sleep(.2); w.taze("konum X 20"); time.sleep(.2); w.taze("konum Y -6"); time.sleep(.2); w.taze("merkez xyz")
    bekle(lambda: w.oku("durum")["merkez"], ne="gitmiyor"); bekle(lambda: not w.oku("durum")["merkez"], 6, "varmadı")
    w.b = b""; assert w.oku("durum")["is"] == [0, 0, 0]
def t_git():
    w = WS().giris(); w.taze("konum Z 5"); time.sleep(.2); w.taze("konum X 20"); time.sleep(.2); d = durdu(w); fark = d["makine"][0] - d["is"][0]
    def git(m, i, v):
        w.taze(m); bekle(lambda: w.oku("durum")["merkez"], ne="gitmiyor " + m); bekle(lambda: not w.oku("durum")["merkez"], 6, "varmadı " + m); w.b = b""; y = w.oku("durum"); assert abs(y["is"][i] - v) < 1e-3, (m, y)
    git("git is X12.5", 0, 12.5); git("git fark X-5", 0, 7.5); git(f"git makine X{fark + 9:.4f}", 0, 9); git("git fark Z3", 2, 8)
def t_duraklat():
    """Duraklat, Z'yi kaldır, devam et: takım yerine döner, PC'de pencere açılmaz, program sürer."""
    w = WS().giris(); w.taze("program basla"); bekle(lambda: w.oku("durum")["satir"] > 20, ne="ilerlemedi"); w.yaz("program duraklat")
    bekle(lambda: w.oku("durum")["durak"], ne="durak yok"); d = durdu(w); assert not d["mesgul"]; w.taze("git fark X5"); assert "duraklat" in w.oku("mesaj")["m"].lower()
    w.taze("adim Z + 5"); time.sleep(.6); n0 = len(olaylar()); w.taze("program basla"); bekle(lambda: w.oku("durum")["donuyor"], ne="dönmüyor")
    bekle(lambda: w.oku("durum")["mesgul"], 6, "sürmedi"); w.b = b""; y = w.oku("durum"); assert abs(y["makine"][2] - d["makine"][2]) < .06 and y["durak"] is None and y["satir"] >= d["satir"], y
    assert "PENCERE" not in [o[1] for o in olaylar()[n0:]]; w.yaz("program durdur"); bekle(lambda: not w.oku("durum")["mesgul"])
def t_kesim():
    w = WS().giris(); w.taze("kesim 130"); time.sleep(.2); w.b = b""; assert w.oku("durum")["kesim"] == 130; w.taze("kesim 100")
def t_hizli():
    w = WS().giris(); w.taze("hiz 5"); bekle(lambda: w.oku("durum")["hiz"] == 5, ne="hız 5 olmadı"); w.yaz("hizli 1"); t = time.time()
    def bak(h): d = w.oku("durum"); assert d["hiz"] == 5, d; return d["hizli"] == h       # ayarlı hız hep 5 görünür
    bekle(lambda: bak(True), ne="hızlanmadı"); bekle(lambda: bak(False), ne="ses kesilince dönmedi"); assert time.time() - t < 1, time.time() - t
    w.yaz("hiz 100")
def t_spindle():
    w = WS().giris(); w.taze("spindle ac"); bekle(lambda: w.oku("durum")["spindle"], ne="açılmadı")
    w.yaz("spindle kapat"); bekle(lambda: not w.oku("durum")["spindle"], ne="kapanmadı")
def http(baslik="", adres="/dosya"):
    s = socket.create_connection(("127.0.0.1", PORT), 5); s.sendall(f"GET {adres} HTTP/1.1\r\nHost: x\r\n{baslik}\r\n".encode()); b = b""
    while v := s.recv(65536): b += v
    return int(b.split()[1]), b.partition(b"\r\n\r\n")[2]
def t_dosya():
    """MACH3_UZAKTAN_DOSYA ile verilen dosya; PIN girmeyen alamaz."""
    assert http()[0] == 403 and http("X-Anahtar: abc\r\n")[0] == 403
    w = WS(); w.yaz("giris 1234"); a = w.oku("giris")["anahtar"]; kod, g = http(f"X-Anahtar: {a}\r\n")
    yol = os.environ.get("MACH3_UZAKTAN_DOSYA")
    assert (kod, g) == (200, open(yol, "rb").read()) if yol else kod == 404, kod
def t_uygulama():
    """Ana ekrana ekleme dosyaları PIN'siz açılır; başka hiçbir dosya verilmez."""
    kod, g = http(adres="/uygulama.webmanifest"); m = json.loads(g); assert kod == 200 and m["display"] == "standalone"
    for i in m["icons"] + [{"src": "/ikon-180.png", "sizes": "180x180"}]:
        kod, g = http(adres=i["src"]); en, boy = struct.unpack(">II", g[16:24]); assert kod == 200 and g[:4] == b"\x89PNG" and f"{en}x{boy}" == i["sizes"], i
    kod, g = http(adres="/"); assert kod == 200 and b"YOL.JS*/" not in g and b"uygulama.webmanifest" in g
    for k in ("/yol.js", "/index.html", "/../ayarlar.json", "/ikon-1.png", "//"): assert http(adres=k)[0] == 404, k
def t_basasar():
    w = WS().giris(); w.yaz("program basasar"); assert w.oku("mesaj")            # zaman damgasız: reddedilir
    w.taze("program basla"); bekle(lambda: w.oku("durum")["satir"] > 5, ne="ilerlemedi"); w.taze("program basasar"); assert w.oku("mesaj")
    w.yaz("program durdur"); bekle(lambda: not w.oku("durum")["mesgul"]); w.taze("program basasar"); bekle(lambda: w.oku("durum")["satir"] == 0, ne="sarmadı")
def t_reset():
    w = WS().giris(); w.yaz("acil"); w.yaz("acil"); bekle(lambda: w.oku("durum")["reset"], ne="reset yok"); w.taze("bas 9 X +"); assert "Reset" in w.oku("mesaj")["m"]
    w.taze("resetcik"); bekle(lambda: not w.oku("durum")["reset"], ne="çıkmadı")
def t_ayar():
    w = WS().giris(); w.oku("ayar"); w.yaz('ayar {"adimlar":[0.05,5],"hizlar":[10,100],"ters":[true,false,false],"programDugmeleri":false}')
    d = w.oku("ayar"); assert d["adimlar"] == [.05, 5] and d["ters"][0] and "pin" not in d and "port" not in d
    n0 = len(olaylar()); w.taze("program basla"); assert "kapat" in w.oku("mesaj")["m"] or "kapat" in w.oku("mesaj")["m"]; assert len(olaylar()) == n0
    w.yaz('ayar {"programDugmeleri":true}'); w.oku("ayar")
def t_kaba_kuvvet():      # EN SONDA: bu adresi 30 sn kilitler
    w = WS()
    for _ in range(5): w.yaz("giris 0000"); assert "yanlış" in w.oku("giris")["mesaj"]
    w.yaz("giris 1234"); assert w.oku("giris")["tamam"] is False

bekle(lambda: "AD " in open(GUNLUK, encoding="utf-8", errors="replace").read(), 40, "sahte Mach3 açılmadı")
def acik():
    try: socket.create_connection(("127.0.0.1", PORT), 1).close(); return True
    except OSError: return False
bekle(acik, 5, "eklenti portu açmadı (ayar klasöründeki olaylar.log'a bakın)")
kaldi = 0
for ad, f in [(k, v) for k, v in list(globals().items()) if k.startswith("t_")]:
    try: f(); print("GEÇTİ", ad[2:])
    except Exception as h: kaldi += 1; print("KALDI", ad[2:], type(h).__name__, h)
sys.exit(kaldi > 0)
