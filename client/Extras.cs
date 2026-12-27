using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

partial class Messenger {
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, StringBuilder back, int size, IntPtr window);
    static int Mci(string command) { return mciSendString(command, null, 0, IntPtr.Zero); }

    Button mic; Chat recordTo; System.Windows.Forms.Timer recordLimit; System.Windows.Media.MediaPlayer mediaPlayer;

    void InitVoice() {
        mic = new Button { Text = "", Dock = DockStyle.Right, Width = 46 };
        Ui.Flat(mic, Ui.Accent, Color.White);
        mic.Paint += delegate(object o, PaintEventArgs e) { DrawMic(e.Graphics, mic.Size, recordTo != null); };
        mic.Click += delegate { if (recordTo == null) StartVoice(); else StopVoice(); };
        bottom.Controls.Add(mic);
        recordLimit = new System.Windows.Forms.Timer { Interval = 30000 };
        recordLimit.Tick += delegate { StopVoice(); };
        view.Play = PlayVoice;
        System.Windows.Forms.Timer pull = new System.Windows.Forms.Timer { Interval = 4000 };
        pull.Tick += delegate { PullSent(); };
        pull.Start();
    }

    long sentSince;
    void PullSent() {
        if (!registered) return;
        string mark = HistoryPath + ".since";
        if (sentSince == 0) {
            if (!File.Exists(mark) || !long.TryParse(File.ReadAllText(mark), out sentSince))
                sentSince = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;
        }
        Dictionary<string, object> req = Req("history"); req["since"] = sentSince;
        string my = Convert.ToString(req["user"]).ToLower();
        Call(req, delegate(Dictionary<string, object> a) {
            bool changed = false;
            foreach (object o in (System.Collections.IEnumerable)a["chats"]) {
                Dictionary<string, object> entry = (Dictionary<string, object>)o, peer = (Dictionary<string, object>)entry["peer"];
                string user = Str(peer, "user").ToLower();
                Chat c = chats.Find(delegate(Chat x) { return x != saved && x.Id == user; });
                foreach (object item in (System.Collections.IEnumerable)entry["msgs"]) {
                    Dictionary<string, object> m = (Dictionary<string, object>)item;
                    long id = Convert.ToInt64(m["id"]);
                    if (id > sentSince) sentSince = id;
                    if (Str(m, "from") != my) continue;
                    if (c == null) {
                        c = new Chat { Id = user, User = Str(peer, "user"), Name = peer.ContainsKey("name") ? Str(peer, "name") : user, Added = true };
                        chats.Add(c);
                    }
                    if (c.Messages.Exists(delegate(Msg x) { return x.Id == id; })) continue;
                    c.Messages.Add(new Msg { Id = id, Mine = true, Text = Str(m, "text"), Gift = m.ContainsKey("gift") ? Str(m, "gift") : null, Media = m.ContainsKey("media") ? Str(m, "media") : null });
                    changed = true; RefreshViews(c);
                }
            }
            try { File.WriteAllText(mark, sentSince.ToString()); } catch (Exception) { }
            if (changed) { SaveHistory(); Filter(); }
        }, delegate(int code, string error) { });
    }

    void StartVoice() {
        Chat c = view.Chat;
        if (c == null || c == saved || c.Blocked) { Toast.Show("Откройте чат с собеседником."); return; }
        Mci("close rec");
        if (Mci("open new type waveaudio alias rec") != 0) { Toast.Show("Микрофон не найден."); return; }
        Mci("set rec bitspersample 16 channels 1 samplespersec 16000 bytespersec 32000 alignment 2");
        if (Mci("record rec") != 0) { Mci("close rec"); Toast.Show("Не удалось начать запись."); return; }
        recordTo = c; mic.Invalidate(); recordLimit.Start();
    }

    void StopVoice() {
        Chat c = recordTo;
        if (c == null) return;
        recordTo = null; recordLimit.Stop(); mic.Invalidate();
        string file = Path.Combine(Path.GetTempPath(), "macans-voice.wav");
        int result = Mci("save rec \"" + file + "\"");
        Mci("close rec");
        if (result != 0) { Toast.Show("Запись не сохранена."); return; }
        if (MessageBox.Show("Отправить голосовое для " + c.Name + "?", "macans", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        Dictionary<string, object> req = Req("send");
        req["to"] = c.Id; req["kind"] = "voice";
        req["media"] = "data:audio/wav;base64," + Convert.ToBase64String(File.ReadAllBytes(file));
        Call(req, delegate(Dictionary<string, object> a) {
            c.Messages.Add(new Msg { Text = "Голосовое сообщение", Mine = true, Media = Str(a, "media") });
            SaveHistory(); RefreshViews(c); Filter();
        }, delegate(int code, string error) { Toast.Show("Не отправлено: " + error); });
    }

    void PlayVoice(string id) {
        Dictionary<string, object> req = Req("media"); req["mid"] = id;
        Call(req, delegate(Dictionary<string, object> a) {
            try {
                string data = Str(a, "data");
                byte[] bytes = Convert.FromBase64String(data.Substring(data.IndexOf(',') + 1));
                if (data.StartsWith("data:audio/wav")) { new System.Media.SoundPlayer(new MemoryStream(bytes)).Play(); return; }
                string file = Path.Combine(Path.GetTempPath(), "macans-" + Guid.NewGuid().ToString("N") + (data.Contains("/mp4") ? ".mp4" : ".webm"));
                File.WriteAllBytes(file, bytes);
                mediaPlayer = new System.Windows.Media.MediaPlayer();
                mediaPlayer.MediaFailed += delegate { Toast.Show("Windows не может воспроизвести эту запись."); };
                mediaPlayer.Open(new Uri(file)); mediaPlayer.Play();
            } catch (Exception ex) { Toast.Show(ex.Message); }
        }, delegate(int code, string error) { Toast.Show(error); });
    }

    void SetRecent(bool on) {
        Dictionary<string, object> req = Req("privacy"); req["recent"] = on;
        Call(req, delegate { Toast.Show("Сохранено."); }, delegate(int code, string error) { Toast.Show(error); });
    }

    Chat SupportChat() {
        Chat c = chats.Find(delegate(Chat x) { return x != saved && x.Id == "macans"; });
        if (c == null) { c = new Chat { Id = "macans", Name = "macans", User = "macans" }; chats.Add(c); }
        c.Added = true;
        return c;
    }

    void OpenSupport() { CloseProfile(); showArchive = false; Chat c = SupportChat(); Filter(); Open(c); }

    void BuyMac() {
        Sheet s = new Sheet("Купить Mac");
        string[,] packs = { { "100", "1.99" }, { "250", "5.09" }, { "500", "9.99" }, { "1000", "19.99" }, { "2500", "50.90" }, { "10000", "199.00" }, { "35000", "709.00" } };
        for (int i = 0; i < packs.GetLength(0); i++) {
            string text = "Заявка на покупку: " + packs[i, 0] + " Mac (" + packs[i, 1] + " $)";
            s.Row("mac", packs[i, 0] + " Mac", packs[i, 1] + " $", delegate {
                if (MessageBox.Show(text + "\nОтправить @macans?", "macans", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                Dictionary<string, object> req = Req("send"); req["to"] = "macans"; req["text"] = text;
                Call(req, delegate { Chat c = SupportChat(); c.Messages.Add(new Msg { Text = text, Mine = true }); SaveHistory(); Filter(); Toast.Show("Заявка отправлена."); },
                    delegate(int code, string error) { Toast.Show(error); });
            });
        }
        s.Open(this, false);
    }
}

// вход по QR: телефон сканирует код и подтверждает вход
class QrForm : Form {
    public Dictionary<string, object> Account;
    readonly PictureBox picture = new PictureBox { Bounds = new Rectangle(40, 16, 260, 260), SizeMode = PictureBoxSizeMode.Zoom };
    readonly Label info = new Label { Bounds = new Rectangle(10, 284, 320, 70), TextAlign = ContentAlignment.MiddleCenter, Text = "Получаем код…" };
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 2000 };
    string secret; bool busy;

    public QrForm() {
        Text = "Вход по QR"; ClientSize = new Size(340, 364); StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
        BackColor = Ui.Back; ForeColor = Ui.Ink; Font = new Font("Segoe UI", 10.5f);
        Controls.Add(picture); Controls.Add(info);
        timer.Tick += delegate { if (secret != null) Ask("qr_poll"); };
        Shown += delegate { Ask("qr_new"); timer.Start(); };
        FormClosed += delegate { timer.Dispose(); };
    }

    void Ask(string action) {
        if (busy) return;
        busy = true;
        WebClient web = new WebClient { Encoding = Encoding.UTF8 };
        web.Headers[HttpRequestHeader.ContentType] = "application/json";
        JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 10000000 };
        Dictionary<string, object> req = new Dictionary<string, object>();
        req["action"] = action; req["secret"] = secret;
        web.UploadStringCompleted += delegate(object o, UploadStringCompletedEventArgs e) {
            busy = false; web.Dispose();
            if (IsDisposed) return;
            if (e.Error != null) { info.Text = "Нет связи или код устарел. Откройте окно заново."; timer.Stop(); return; }
            Dictionary<string, object> a = json.Deserialize<Dictionary<string, object>>(e.Result);
            if (a.ContainsKey("code")) {
                secret = Convert.ToString(a["secret"]);
                string png = Convert.ToString(a["png"]);
                if (png != "") picture.Image = Image.FromStream(new MemoryStream(Convert.FromBase64String(png)));
                info.Text = "На телефоне: Настройки → Войти на компьютере\nКод: " + a["code"];
            } else if (a.ContainsKey("token")) { Account = a; DialogResult = DialogResult.OK; }
        };
        web.UploadStringAsync(new Uri(Config.Server), json.Serialize(req));
    }
}
