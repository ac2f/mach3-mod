using System;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;

namespace Mach3Uzaktan
{
    /// <summary>Mach3 içinde Config > Config Plugins > CONFIG: adres, port ve PIN.</summary>
    sealed class AyarPenceresi : Form
    {
        readonly TextBox _port = new TextBox(), _pin = new TextBox();
        readonly Label _adres = new Label();
        public int Port;
        public string Pin;

        public AyarPenceresi(Ayar a, bool acik)
        {
            Text = "Mach3 Uzaktan"; Font = new Font("Segoe UI", 10f);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(400, 270); TopMost = true;

            Label b = new Label();
            b.Text = acik ? "Telefonun tarayıcısına şu adresi yazın:"
                          : "Eklenti henüz çalışmıyor (listede etkinleştirip Mach3'ü yeniden açın). Adres:";
            b.SetBounds(20, 16, 360, 40);
            _adres.SetBounds(20, 58, 360, 60); _adres.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            Label lp = new Label(); lp.Text = "Port"; lp.SetBounds(20, 132, 60, 24);
            _port.Text = a.port.ToString(); _port.SetBounds(90, 129, 110, 26);
            Label ln = new Label(); ln.Text = "PIN"; ln.SetBounds(20, 168, 60, 24);
            _pin.Text = a.pin; _pin.SetBounds(90, 165, 110, 26); _pin.MaxLength = 8;
            Button k = new Button(); k.Text = "Kaydet"; k.SetBounds(184, 220, 94, 32);
            Button v = new Button(); v.Text = "Vazgeç"; v.SetBounds(286, 220, 94, 32); v.DialogResult = DialogResult.Cancel;
            k.Click += delegate
            {
                int p;
                if (!int.TryParse(_port.Text, out p) || p < 1024 || p > 65535) { MessageBox.Show(this, "Port 1024 ile 65535 arasında olmalı."); return; }
                if (!Ayar.PinGecerli(_pin.Text)) { MessageBox.Show(this, "PIN 4 ile 8 rakam olmalı."); return; }
                Port = p; Pin = _pin.Text; DialogResult = DialogResult.OK;
            };
            _port.TextChanged += delegate { _adres.Text = Adresler(_port.Text); };
            _adres.Text = Adresler(_port.Text);
            AcceptButton = k; CancelButton = v;
            Controls.AddRange(new Control[] { b, _adres, lp, _port, ln, _pin, k, v });
        }

        static string Adresler(string port)
        {
            StringBuilder s = new StringBuilder();
            int n = 0;
            foreach (NetworkInterface a in NetworkInterface.GetAllNetworkInterfaces())
            {
                // Sanal ağların (Docker, WSL) ağ geçidi yoktur; onları gösterme.
                if (a.OperationalStatus != OperationalStatus.Up || a.GetIPProperties().GatewayAddresses.Count == 0) continue;
                foreach (UnicastIPAddressInformation u in a.GetIPProperties().UnicastAddresses)
                    if (u.Address.AddressFamily == AddressFamily.InterNetwork && Sunucu.YerelAg(u.Address) && n++ < 2)
                        s.Append("http://").Append(u.Address).Append(':').Append(port).Append('\n');
            }
            return n == 0 ? "Ağ bağlantısı bulunamadı." : s.ToString();
        }
    }
}
