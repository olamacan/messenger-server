using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// группы и каналы
partial class Messenger {
    static void DrawMic(Graphics g, Size size, bool recording) {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int x = size.Width / 2, y = size.Height / 2;
        if (recording) { g.FillRectangle(Brushes.White, x - 6, y - 6, 12, 12); return; }
        using (Pen pen = new Pen(Color.White, 2f)) {
            using (GraphicsPath body = Ui.Round(new Rectangle(x - 4, y - 11, 8, 15), 8)) g.DrawPath(pen, body);
            g.DrawArc(pen, x - 8, y - 6, 16, 14, 0, 180);
            g.DrawLine(pen, x, y + 8, x, y + 12);
            g.DrawLine(pen, x - 5, y + 12, x + 5, y + 12);
        }
    }

    static Button RoomButton(string text, int x, int y, int width) {
        Button b = new Button { Text = text, Bounds = new Rectangle(x, y, width, 36) };
        Ui.Flat(b, Ui.Accent, Color.White);
        return b;
    }

    static string Ask(IWin32Window owner, string title, string value) {
        using (Form f = new Form { Text = title, ClientSize = new Size(340, 108), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent, BackColor = Ui.Back, ForeColor = Ui.Ink, Font = new Font("Segoe UI", 10.5f) }) {
            TextBox box = new TextBox { Bounds = new Rectangle(14, 16, 312, 28), Text = value, BackColor = Ui.Soft, ForeColor = Ui.Ink, BorderStyle = BorderStyle.FixedSingle };
            Button ok = RoomButton("OK", 226, 58, 100);
            ok.DialogResult = DialogResult.OK; f.AcceptButton = ok;
            f.Controls.Add(box); f.Controls.Add(ok);
            return f.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
        }
    }

    static Image Photo(string data) {
        if (data == "") return null;
        try { return Image.FromStream(new System.IO.MemoryStream(Convert.FromBase64String(data))); } catch (Exception) { return null; }
    }

    static string Reactions(Dictionary<string, object> m) {
        if (!m.ContainsKey("r")) return "";
        string all = "";
        foreach (object value in ((Dictionary<string, object>)m["r"]).Values) all += Convert.ToString(value) + " ";
        return all == "" ? "" : "\n" + all;
    }

    void OpenRooms() {
        Form f = new Form { Text = "Группы и каналы", ClientSize = new Size(860, 600), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedSingle, MaximizeBox = false, BackColor = Ui.ChatBack, ForeColor = Ui.Ink, Font = new Font("Segoe UI", 10.5f) };
        Button newGroup = RoomButton("Группа +", 10, 12, 86), newChannel = RoomButton("Канал +", 102, 12, 86), join = RoomButton("Войти", 194, 12, 76);
        FlowLayoutPanel list = new FlowLayoutPanel { Bounds = new Rectangle(0, 58, 280, 542), AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Ui.Back, Padding = new Padding(6) };
        Panel side = new Panel { Bounds = new Rectangle(0, 0, 280, 58), BackColor = Ui.Back };
        side.Controls.Add(newGroup); side.Controls.Add(newChannel); side.Controls.Add(join);
        PictureBox picture = new PictureBox { Bounds = new Rectangle(292, 8, 42, 42), SizeMode = PictureBoxSizeMode.Zoom };
        Label title = new Label { Bounds = new Rectangle(342, 8, 410, 44), TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 13f), Text = "Выберите группу или канал" };
        Button more = RoomButton("Меню", 766, 12, 80); more.Visible = false;
        Panel feed = new Panel { Bounds = new Rectangle(280, 58, 580, 486), AutoScroll = true };
        TextBox input = new TextBox { Bounds = new Rectangle(296, 558, 470, 30), BackColor = Ui.Soft, ForeColor = Ui.Ink, BorderStyle = BorderStyle.FixedSingle, MaxLength = 2000, Visible = false };
        Button send = RoomButton("Отправить", 776, 554, 72); send.Width = 76; send.Visible = false;
        f.Controls.AddRange(new Control[] { side, list, picture, title, more, feed, input, send });

        string current = null, shown = "", name = "", about = "", link = "";
        bool owner = false;
        Action<Dictionary<string, object>> show = null;
        Action reload = null;
        Action<Dictionary<string, object>, Action<Dictionary<string, object>>> ask = delegate(Dictionary<string, object> req, Action<Dictionary<string, object>> done) {
            Call(req, delegate(Dictionary<string, object> a) { if (!f.IsDisposed) done(a); },
                delegate(int code, string error) { if (!f.IsDisposed) Toast.Show(error); });
        };
        Func<string, Dictionary<string, object>> room = delegate(string op) {
            Dictionary<string, object> req = Req("room"); req["op"] = op; req["rid"] = current; return req;
        };
        Action<string> open = delegate(string rid) {
            current = rid; shown = "";
            ask(room("get"), show);
        };
        show = delegate(Dictionary<string, object> a) {
            Dictionary<string, object> r = (Dictionary<string, object>)a["room"];
            if (Str(r, "rid") != current) return;
            name = Str(r, "name"); about = Str(r, "about"); link = Str(r, "username");
            string my = Str(Req("room"), "user").ToLower();
            owner = Str(r, "owner") == my;
            bool channel = Str(r, "type") == "channel";
            title.Text = name + "  ·  " + Str(r, "count") + (channel ? " подписч." : " участн.");
            more.Visible = true;
            input.Visible = send.Visible = owner || !channel;
            List<Dictionary<string, object>> msgs = new List<Dictionary<string, object>>();
            foreach (object o in (IEnumerable)r["msgs"]) msgs.Add((Dictionary<string, object>)o);
            string key = current + ":" + new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(r["msgs"]);
            picture.Image = Photo(Str(r, "photo"));
            if (key == shown) return;
            shown = key;
            feed.SuspendLayout();
            while (feed.Controls.Count > 0) feed.Controls[0].Dispose();
            feed.AutoScrollPosition = new Point(0, 0);
            int y = 10;
            Label last = null;
            foreach (Dictionary<string, object> m in msgs) {
                bool mine = Str(m, "from") == my;
                Label bubble = new Label { AutoSize = true, MaximumSize = new Size(390, 0), Padding = new Padding(12, 8, 12, 8), UseMnemonic = false,
                    Text = (mine || channel ? "" : Str(m, "name") + "\n") + Str(m, "text") + Reactions(m), BackColor = mine ? Color.FromArgb(86, 100, 230) : Ui.Soft, ForeColor = Color.White };
                Size size = bubble.GetPreferredSize(new Size(390, 0));
                bubble.Location = new Point(mine ? 548 - size.Width : 14, y);
                using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, size.Width, size.Height), 20)) bubble.Region = new Region(path);
                string mid = Str(m, "id");
                ContextMenuStrip pick = new ContextMenuStrip();
                foreach (string mark in new string[] { "👍", "❤️", "😂", "🔥", "😢" }) {
                    string emoji = mark;
                    pick.Items.Add(emoji, null, delegate {
                        Dictionary<string, object> req = room("react"); req["mid"] = mid; req["emoji"] = emoji; ask(req, show);
                    });
                }
                bubble.ContextMenuStrip = pick;
                bubble.Click += delegate { pick.Show(Cursor.Position); };
                feed.Controls.Add(bubble);
                y += size.Height + 8; last = bubble;
            }
            feed.ResumeLayout();
            if (last != null) feed.ScrollControlIntoView(last);
        };
        reload = delegate {
            Dictionary<string, object> req = room("list");
            ask(req, delegate(Dictionary<string, object> a) {
                while (list.Controls.Count > 0) list.Controls[0].Dispose();
                foreach (object o in (IEnumerable)a["rooms"]) {
                    Dictionary<string, object> r = (Dictionary<string, object>)o;
                    string rid = Str(r, "rid");
                    Button item = new Button { Size = new Size(246, 56), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, Padding = new Padding(10, 0, 0, 0),
                        Text = Str(r, "name") + "\n" + (Str(r, "type") == "channel" ? "канал" : "группа") + " · @" + Str(r, "username") };
                    Ui.Flat(item, Ui.Soft, Ui.Ink);
                    item.Click += delegate { open(rid); };
                    list.Controls.Add(item);
                }
            });
        };
        Action<string> create = delegate(string type) {
            string n = Ask(f, "Название", ""); if (string.IsNullOrEmpty(n)) return;
            string u = Ask(f, "Ссылка (латиницей, 3–20 символов)", ""); if (string.IsNullOrEmpty(u)) return;
            Dictionary<string, object> req = room("create");
            req["type"] = type; req["name"] = n; req["username"] = u; req["about"] = Ask(f, "Описание", "") ?? "";
            ask(req, delegate(Dictionary<string, object> a) { reload(); open(Str(a, "rid")); });
        };
        newGroup.Click += delegate { create("group"); };
        newChannel.Click += delegate { create("channel"); };
        join.Click += delegate {
            string u = Ask(f, "Ссылка группы или канала", "@"); if (string.IsNullOrEmpty(u)) return;
            Dictionary<string, object> req = room("join"); req["username"] = u;
            ask(req, delegate(Dictionary<string, object> a) { reload(); open(Str(a, "rid")); });
        };
        send.Click += delegate {
            string text = input.Text.Trim(); if (text == "" || current == null) return;
            Dictionary<string, object> req = room("send"); req["text"] = text;
            ask(req, delegate(Dictionary<string, object> a) { input.Text = ""; show(a); });
        };
        input.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; send.PerformClick(); } };
        Action gone = delegate {
            current = null; title.Text = "Выберите группу или канал"; more.Visible = input.Visible = send.Visible = false;
            while (feed.Controls.Count > 0) feed.Controls[0].Dispose();
            reload();
        };
        more.Click += delegate {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("О чате", null, delegate { Toast.Show(name + "\n@" + link + "\n\n" + about); });
            if (owner) {
                menu.Items.Add("Фото группы", null, delegate {
                    using (OpenFileDialog d = new OpenFileDialog { Filter = "Картинки|*.jpg;*.jpeg;*.png" }) {
                        if (d.ShowDialog(f) != DialogResult.OK) return;
                        try {
                            using (Image source = Image.FromFile(d.FileName))
                            using (Bitmap small = new Bitmap(source, 192, 192))
                            using (System.IO.MemoryStream stream = new System.IO.MemoryStream()) {
                                small.Save(stream, System.Drawing.Imaging.ImageFormat.Jpeg);
                                Dictionary<string, object> req = room("photo"); req["photo"] = Convert.ToBase64String(stream.ToArray());
                                ask(req, delegate(Dictionary<string, object> a) { show(a); reload(); });
                            }
                        } catch (Exception) { Toast.Show("Не удалось открыть эту картинку."); }
                    }
                });
                menu.Items.Add("Изменить", null, delegate {
                    string n = Ask(f, "Название", name); if (string.IsNullOrEmpty(n)) return;
                    Dictionary<string, object> req = room("edit"); req["name"] = n; req["about"] = Ask(f, "Описание", about) ?? about;
                    ask(req, delegate(Dictionary<string, object> a) { show(a); reload(); });
                });
                menu.Items.Add("В чёрный список", null, delegate {
                    string u = Ask(f, "@username", "@"); if (string.IsNullOrEmpty(u)) return;
                    Dictionary<string, object> req = room("ban"); req["username"] = u; ask(req, show);
                });
                menu.Items.Add("Удалить", null, delegate {
                    if (MessageBox.Show(f, "Удалить навсегда?", "macans", MessageBoxButtons.YesNo) == DialogResult.Yes) ask(room("delete"), delegate { gone(); });
                });
            } else menu.Items.Add("Покинуть", null, delegate { ask(room("leave"), delegate { gone(); }); });
            menu.Show(more, new Point(0, more.Height));
        };
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 3000 };
        timer.Tick += delegate {
            if (current == null || Form.ActiveForm != f) return;
            Call(room("get"), delegate(Dictionary<string, object> a) { if (!f.IsDisposed) show(a); }, delegate(int code, string error) { });
        };
        f.FormClosed += delegate { timer.Dispose(); };
        f.Shown += delegate { reload(); timer.Start(); };
        f.ShowDialog(this);
        f.Dispose();
    }
}

// уведомление внизу экрана вместо всплывающего окна
class Toast : Form {
    protected override bool ShowWithoutActivation { get { return true; } }
    public static void Show(string text) {
        Toast t = new Toast { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, TopMost = true, StartPosition = FormStartPosition.Manual, BackColor = Color.FromArgb(46, 44, 86) };
        Label label = new Label { AutoSize = true, MaximumSize = new Size(420, 0), Padding = new Padding(18, 12, 18, 12), Text = text, ForeColor = Color.White, Font = new Font("Segoe UI", 10.5f), UseMnemonic = false };
        t.Controls.Add(label);
        t.ClientSize = label.GetPreferredSize(new Size(420, 0));
        Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
        t.Location = new Point(area.Right - t.Width - 20, area.Bottom - t.Height - 20);
        using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, t.Width, t.Height), 20)) t.Region = new Region(path);
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 4000 };
        timer.Tick += delegate { timer.Dispose(); t.Close(); };
        label.Click += delegate { timer.Dispose(); t.Close(); };
        t.Show();
        timer.Start();
    }
}
