"""Mach3 açılırken port doluysa eklenti, boşalınca kendiliğinden açılmalı; kapanış da temiz olmalı.
Sahte Mach3'ü kendisi başlatır:  python testler/dolu_port.py <sahte mach3 exe> <eklenti dll> <ayar klasörü>"""
import os, socket, subprocess, sys, time

PORT = 8032
exe, dll, ayar = sys.argv[1:4]
os.makedirs(ayar, exist_ok=True)
open(os.path.join(ayar, "ayarlar.json"), "w").write('{"surum":1,"port":%d,"pin":"1234"}' % PORT)
dolu = socket.socket(); dolu.bind(("0.0.0.0", PORT)); dolu.listen()
p = subprocess.Popen([exe, dll, "9"], env={**os.environ, "MACH3_UZAKTAN_KLASOR": ayar}, stdout=subprocess.PIPE, text=True)
time.sleep(2.5); dolu.close()

def acik():
    try:
        s = socket.create_connection(("127.0.0.1", PORT), .5); s.sendall(b"GET / HTTP/1.1\r\nHost: x\r\n\r\n")
        return s.recv(12) == b"HTTP/1.1 200"
    except OSError: return False
son, tamam = time.time() + 5, False
while time.time() < son and not (tamam := acik()): time.sleep(.2)
cikti = p.communicate(timeout=20)[0]
print("GEÇTİ" if tamam else "KALDI", "port boşalınca açıldı")
temiz = p.returncode == 0 and "KAPANDI" in cikti and not acik()
print("GEÇTİ" if temiz else "KALDI", "temiz kapanış", p.returncode)
sys.exit(not (tamam and temiz))
