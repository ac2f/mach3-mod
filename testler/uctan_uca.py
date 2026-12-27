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
    for m in ("bas", "bas x X +", "bas 1 Q +", "adim X + NaN", "adim X + 1e9", "adim X + 0,1", "hiz -5", "ayar {", "ayar null", "a" * 3000, "sifirla", "program x"):
        w.yaz(m); assert w.oku("mesaj"), m
        w.taze(m); assert w.oku("mesaj"), m
    assert len(olaylar()) == n0, olaylar()[n0:]
def t_adim():
    w = WS().giris(); x = durdu(w)["makine"][0]; w.taze("adim X + 0.1"); time.sleep(.5); assert abs(durdu(w)["makine"][0] - x - .1) < 1e-6
def t_bayat():
    """Wi-Fi takılıp açılınca biriken komutlar tezgâhı oynatmamalı; durdurma her zaman geçmeli."""
    w = WS().giris(); durdu(w); an = w.oku("durum")["an"]; time.sleep(1.8); n0 = len(olaylar())
    for m in ("bas 1 X +", "adim X + 10", "sifirla X", "program basla", "resetcik"):
        w.yaz(f"{m} @{an}"); assert "geç" in w.oku("mesaj")["m"], m
    time.sleep(.2); assert len(olaylar()) == n0, olaylar()[n0:]
    w.taze("bas 2 X +"); time.sleep(.1); w.yaz("dur"); assert not any(durdu(w)["jog"])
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
