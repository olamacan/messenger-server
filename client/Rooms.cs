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
        using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, width, 36), 18)) b.Region = new Region(path);
        return b;
    }

    static void Card(Control host, string title, string[] labels, string[] values, string action, Action<string[]> done, string error = null) {
        Bitmap back = new Bitmap(Math.Max(1, host.ClientSize.Width), Math.Max(1, host.ClientSize.Height));
        using (Graphics g = Graphics.FromImage(back)) {
            Fx.Grab(host, g, back.Size);
            using (Brush dim = new SolidBrush(Color.FromArgb(160, 0, 0, 0))) g.FillRectangle(dim, 0, 0, back.Width, back.Height);
        }
        Form form = host as Form;
        IButtonControl enter = form == null ? null : form.AcceptButton;
        SmoothPanel shade = new SmoothPanel { ForeColor = Ui.Ink, Font = new Font("Segoe UI", 10.5f), Bounds = host.ClientRectangle, BackgroundImage = back, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        Panel card = new Panel { Size = new Size(380, 130 + labels.Length * 62 + (error == null ? 0 : 44)), BackColor = Ui.Back };
        card.Location = new Point((shade.Width - card.Width) / 2, Math.Max(10, (shade.Height - card.Height) / 2));
        card.Anchor = AnchorStyles.None;
        using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, card.Width, card.Height), 28)) card.Region = new Region(path);
        card.Controls.Add(new Label { Text = title, Bounds = new Rectangle(24, 16, 332, 34), Font = new Font("Segoe UI Semibold", 14f), UseMnemonic = false });
        TextBox[] boxes = new TextBox[labels.Length];
        for (int i = 0; i < labels.Length; i++) {
            card.Controls.Add(new Label { Text = labels[i], Bounds = new Rectangle(24, 58 + i * 62, 332, 22), ForeColor = Ui.Muted, UseMnemonic = false });
            boxes[i] = new TextBox { Text = values[i], Bounds = new Rectangle(24, 82 + i * 62, 332, 28), BackColor = Ui.Soft, ForeColor = Ui.Ink, BorderStyle = BorderStyle.FixedSingle, MaxLength = 200 };
            card.Controls.Add(boxes[i]);
        }
        if (error != null) card.Controls.Add(new Label { Text = error, Bounds = new Rectangle(24, 60 + labels.Length * 62, 332, 44), ForeColor = Color.FromArgb(255, 130, 120), UseMnemonic = false });
        Button cancel = RoomButton("Отмена", 136, card.Height - 54, 104), ok = RoomButton(action, 252, card.Height - 54, 104);
        Action hide = delegate {
            host.Controls.Remove(shade); shade.Dispose(); back.Dispose();
            if (form != null) form.AcceptButton = enter;
        };
        cancel.Click += delegate { hide(); };
        ok.Click += delegate {
            string[] result = new string[boxes.Length];
            for (int i = 0; i < boxes.Length; i++) result[i] = boxes[i].Text.Trim();
            if (result.Length > 0 && result[0] == "") { Toast.Show("Заполните первое поле."); return; }
            hide();
            done(result);
        };
        card.Controls.Add(cancel); card.Controls.Add(ok);
        shade.Controls.Add(card); host.Controls.Add(shade); shade.BringToFront();
        if (form != null) form.AcceptButton = ok;
        if (boxes.Length > 0) boxes[0].Focus();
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

    // строка «Архив» над списком чатов
    Panel archiveRow;

    Panel BuildArchiveRow() {
        archiveRow = new Panel { Dock = DockStyle.Top, Height = 66, Cursor = Cursors.Hand, BackColor = Ui.Back, Visible = false };
        Image image = Icons.Draw("archive", Color.White);
        archiveRow.Paint += delegate(object o, PaintEventArgs e) {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush b = new SolidBrush(Ui.Accent)) g.FillEllipse(b, 12, 9, 48, 48);
            g.DrawImage(image, new Rectangle(24, 21, 24, 24));
            using (Font f = new Font("Segoe UI Semibold", 11f))
                TextRenderer.DrawText(g, showArchive ? "← Назад к чатам" : "Архив", f, new Point(72, 22), Ui.Ink);
            if (!showArchive && rail.ArchiveUnread > 0)
                TextRenderer.DrawText(g, rail.ArchiveUnread.ToString(), Font, new Point(archiveRow.Width - 40, 24), Ui.Link);
        };
        archiveRow.Click += delegate { showArchive = !showArchive; Filter(); };
        return archiveRow;
    }

    // границу списка чатов можно тянуть мышью
    Panel BuildGrip() {
        Panel grip = new Panel { Dock = DockStyle.Right, Width = 5, Cursor = Cursors.VSplit, BackColor = Ui.Line };
        string mark = HistoryPath + ".width";
        int saved_;
        try { if (int.TryParse(System.IO.File.ReadAllText(mark), out saved_)) left.Width = Math.Max(260, Math.Min(560, saved_)); } catch (Exception) { }
        bool dragging = false;
        int offset = 0;
        grip.MouseDown += delegate(object o, MouseEventArgs e) { dragging = true; offset = left.Width - left.PointToClient(Cursor.Position).X; };
        grip.MouseMove += delegate {
            if (!dragging) return;
            int width = Math.Max(260, Math.Min(Math.Min(560, ClientSize.Width - 420), left.PointToClient(Cursor.Position).X + offset));
            if (width == left.Width) return;
            left.Width = width;
            left.Invalidate(true);
            Update();
        };
        grip.MouseUp += delegate {
            dragging = false;
            try { System.IO.File.WriteAllText(mark, left.Width.ToString()); } catch (Exception) { }
        };
        return grip;
    }

    // любое окно показывается карточкой внутри программы, на затемнённом фоне
    public static void Embed(Form owner, Form child, Action closed) {
        Bitmap back = new Bitmap(Math.Max(1, owner.ClientSize.Width), Math.Max(1, owner.ClientSize.Height));
        using (Graphics g = Graphics.FromImage(back)) {
            Fx.Grab(owner, g, back.Size);
            using (Brush dim = new SolidBrush(Color.FromArgb(160, 0, 0, 0))) g.FillRectangle(dim, 0, 0, back.Width, back.Height);
        }
        SmoothPanel shade = new SmoothPanel { Bounds = owner.ClientRectangle, BackgroundImage = back, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        child.TopLevel = false; child.FormBorderStyle = FormBorderStyle.None;
        child.Height = Math.Min(child.Height, shade.Height - 24);
        child.StartPosition = FormStartPosition.Manual;
        child.Location = new Point((shade.Width - child.Width) / 2, (shade.Height - child.Height) / 2);
        using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, child.Width, child.Height), 28)) child.Region = new Region(path);
        shade.Controls.Add(child);
        shade.Click += delegate { child.Close(); };
        child.FormClosed += delegate {
            owner.BeginInvoke((MethodInvoker)delegate {
                owner.Controls.Remove(shade); shade.Dispose(); back.Dispose();
                if (closed != null) closed();
            });
        };
        owner.Controls.Add(shade); shade.BringToFront();
        child.Show(); child.Focus();
    }

    // админ-панель: заголовок, крестик и цветные скруглённые кнопки
    static void Pretty(Form panel) {
        Control body = panel.Controls[0];
        panel.ClientSize = new Size(panel.ClientSize.Width, panel.ClientSize.Height + 60);
        Panel top = new Panel { Dock = DockStyle.Top, Height = 54 };
        top.Controls.Add(new Label { Text = "Админ-панель", Font = new Font("Segoe UI Semibold", 14f), Bounds = new Rectangle(18, 14, 220, 30) });
        Button close = RoomButton("×", panel.ClientSize.Width - 52, 10, 36);
        close.Click += delegate { panel.Close(); };
        top.Controls.Add(close);
        panel.Controls.Add(top);
        foreach (Control c in body.Controls) {
            Button b = c as Button;
            if (b == null) continue;
            bool danger = b.Text.StartsWith("Забанить") || b.Text.StartsWith("Забрать");
            Ui.Flat(b, danger ? Color.FromArgb(190, 66, 92) : Color.FromArgb(206, 72, 110), Color.White);
            using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, b.Width, b.Height), 20)) b.Region = new Region(path);
        }
    }

    // значки «две фигуры» и «рупор»
    static Image Glyph(string kind) {
        Bitmap image = new Bitmap(24, 24);
        using (Graphics g = Graphics.FromImage(image))
        using (Pen pen = new Pen(Color.White, 1.8f)) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (kind == "group") {
                g.DrawEllipse(pen, 5, 3, 8, 8);
                g.DrawArc(pen, 2, 13, 14, 14, 180, 180); g.DrawLine(pen, 2, 20, 16, 20);
                g.DrawArc(pen, 12, 4, 7, 7, 270, 180);
                g.DrawArc(pen, 9, 13, 13, 14, 270, 90);
            } else {
                g.DrawPolygon(pen, new Point[] { new Point(3, 9), new Point(8, 9), new Point(19, 3), new Point(19, 19), new Point(8, 14), new Point(3, 14) });
                g.DrawLine(pen, 7, 15, 9, 21);
            }
        }
        return image;
    }

    // свой профиль открывается карточкой поверх чатов
    SmoothPanel profileShade;
    Control profileHome;

    void FloatProfile() {
        if (profileShade != null) return;
        Bitmap back = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
        using (Graphics g = Graphics.FromImage(back)) {
            Fx.Grab(this, g, back.Size);
            using (Brush dim = new SolidBrush(Color.FromArgb(160, 0, 0, 0))) g.FillRectangle(dim, 0, 0, back.Width, back.Height);
        }
        SmoothPanel shade = new SmoothPanel { Bounds = ClientRectangle, BackgroundImage = back, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        Panel card = new Panel { Size = new Size(Math.Min(480, shade.Width - 24), shade.Height - 32), Anchor = AnchorStyles.Top | AnchorStyles.Bottom };
        card.Location = new Point((shade.Width - card.Width) / 2, 16);
        using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, card.Width, card.Height), 32)) card.Region = new Region(path);
        card.Resize += delegate { using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, card.Width, card.Height), 32)) card.Region = new Region(path); };
        profileHome = profile.Parent;
        profileShade = shade;
        profileHome.Controls.Remove(profile);
        card.Controls.Add(profile);
        // страница шире карточки на ширину полосы прокрутки: полоса обрезается, колесо мыши работает
        profile.Dock = DockStyle.None;
        profile.Plain = true;
        profile.SetBounds(0, 0, card.Width + SystemInformation.VerticalScrollBarWidth, card.Height);
        card.Resize += delegate { if (profile.Parent == card) profile.SetBounds(0, 0, card.Width + SystemInformation.VerticalScrollBarWidth, card.Height); };
        profile.Visible = true;
        profile.Invalidate(true);
        shade.Controls.Add(card);
        shade.Click += delegate { CloseProfile(); };
        shade.Disposed += delegate { back.Dispose(); };
        Controls.Add(shade); shade.BringToFront();
    }

    // вернуть страницу профиля на место
    void DockProfile() {
        if (profileShade == null) return;
        SmoothPanel shade = profileShade;
        profileShade = null;
        profile.Visible = false;
        profile.Parent.Controls.Remove(profile);
        profileHome.Controls.Add(profile);
        profile.Plain = false;
        profile.Dock = DockStyle.Fill;
        Controls.Remove(shade);
        BeginInvoke((MethodInvoker)delegate { shade.Dispose(); });
    }

    // боковое меню как в Telegram
    void OpenDrawer() {
        Bitmap back = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(back)) {
            Fx.Grab(this, g, back.Size);
        }
        SmoothPanel shade = new SmoothPanel { Bounds = ClientRectangle, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        FlowLayoutPanel menu = new FlowLayoutPanel { Bounds = new Rectangle(-290, 0, 290, shade.Height), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Ui.Back };
        // плавное выезжание: затемнение и меню двигаются вместе
        float shown = 0, from = 0;
        bool opening = true;
        Action after = null;
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        System.Windows.Forms.Timer slide = new System.Windows.Forms.Timer { Interval = 10 };
        shade.Paint += delegate(object o, PaintEventArgs e) {
            e.Graphics.DrawImageUnscaled(back, 0, 0);
            using (Brush dim = new SolidBrush(Color.FromArgb((int)(150 * shown), 0, 0, 0))) e.Graphics.FillRectangle(dim, shade.ClientRectangle);
        };
        slide.Tick += delegate {
            long ms = clock.ElapsedMilliseconds;
            float eased = Fx.Ease(ms / 320f);
            shown = from + ((opening ? 1f : 0f) - from) * eased;
            menu.Left = (int)(-290 * (1 - shown));
            foreach (Control c in menu.Controls) c.Invalidate();
            shade.Invalidate(); shade.Update();
            // при открытии строки выезжают по очереди, поэтому ждём последнюю
            if (ms < (opening ? 700 : 320)) return;
            slide.Stop();
            if (opening) return;
            slide.Dispose(); Controls.Remove(shade); shade.Dispose(); back.Dispose();
            if (after != null) { Refresh(); after(); }
        };
        Action<Action> close = delegate(Action then) {
            if (!opening) return;
            opening = false; after = then; from = shown;
            clock.Reset(); clock.Start(); slide.Start();
        };
        shade.Click += delegate { close(null); };

        // правый край меню скруглён
        Action shape = delegate {
            using (GraphicsPath edge = new GraphicsPath()) {
                int w = menu.Width, h = menu.Height, d = 40;
                edge.AddLine(0, 0, w - d, 0);
                edge.AddArc(w - d, 0, d, d, 270, 90);
                edge.AddArc(w - d, h - d, d, d, 0, 90);
                edge.AddLine(w - d, h, 0, h);
                edge.CloseFigure();
                menu.Region = new Region(edge);
            }
        };
        shape();
        menu.Resize += delegate { shape(); };

        Panel head = new Panel { Size = new Size(270, 142), Margin = new Padding(0, 0, 0, 6), Cursor = Cursors.Hand };
        Chat me = Self();
        head.Paint += delegate(object o, PaintEventArgs e) {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle area = new Rectangle(10, 10, 258, 126);
            using (GraphicsPath card = Ui.Round(area, 32))
            using (LinearGradientBrush wash = new LinearGradientBrush(area, Color.FromArgb(222, 84, 88), Color.FromArgb(160, 72, 190), 28f)) {
                g.FillPath(wash, card);
                GraphicsState state = g.Save();
                g.SetClip(card);
                using (Brush glow = new SolidBrush(Color.FromArgb(30, 255, 255, 255))) { g.FillEllipse(glow, 170, -40, 140, 140); g.FillEllipse(glow, 132, 78, 84, 84); g.FillEllipse(glow, 232, 96, 56, 56); }
                g.Restore(state);
                using (Pen rim = new Pen(Color.FromArgb(55, 255, 255, 255), 1f)) g.DrawPath(rim, card);
            }
            using (Pen ring = new Pen(Color.FromArgb(200, 255, 255, 255), 2f)) g.DrawEllipse(ring, 21, 20, 64, 64);
            Ui.Avatar(g, me, new Rectangle(24, 23, 58, 58));
            using (Font big = new Font("Segoe UI Semibold", 12f)) g.DrawString(me.Name, big, Brushes.White, 21, 87);
            using (Brush soft = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) g.DrawString("@" + myUser, Font, soft, 21, 110);
            if (PremiumActive) {
                using (GraphicsPath chip = Ui.Round(new Rectangle(164, 22, 92, 24), 24))
                using (Brush b = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillPath(b, chip);
                using (Font small = new Font("Segoe UI Semibold", 8.5f))
                using (Brush gold = new SolidBrush(Color.FromArgb(255, 214, 110))) g.DrawString("★ premium", small, gold, 175, 26);
            }
        };
        head.Click += delegate { close(ShowMine); };
        Ui.Style(head, ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        menu.Controls.Add(head);

        int number = 0;
        Action separator = delegate {
            Panel line = new Panel { Size = new Size(270, 11), Margin = new Padding(0) };
            line.Paint += delegate(object o, PaintEventArgs e) {
                using (Pen p = new Pen(Color.FromArgb(22, 255, 255, 255))) e.Graphics.DrawLine(p, 22, 5, 256, 5);
            };
            menu.Controls.Add(line);
        };
        Action<string, string, string, Color, Action> item = delegate(string icon, string text, string value, Color tone, Action action) {
            Panel row = new Panel { Size = new Size(270, 42), Margin = new Padding(0), Cursor = Cursors.Hand };
            Image image = icon == "group" || icon == "horn" ? Glyph(icon) : Icons.Draw(icon, Color.White);
            int order = number++;
            bool over = false;
            float hot = 0;
            // подсветка под мышью появляется и гаснет плавно
            System.Windows.Forms.Timer glide = new System.Windows.Forms.Timer { Interval = 15 };
            glide.Tick += delegate {
                hot = Math.Max(0, Math.Min(1, hot + (over ? 0.14f : -0.1f)));
                row.Invalidate();
                if (hot == (over ? 1 : 0)) glide.Stop();
            };
            row.Paint += delegate(object o, PaintEventArgs e) {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float k = opening ? Fx.Ease((clock.ElapsedMilliseconds - 60 - order * 24) / 280f) : 1;
                int alpha = (int)(255 * k);
                if (hot > 0) using (GraphicsPath glass = Ui.Round(new Rectangle(10, 1, 256, 40), 22))
                    using (Brush b = new SolidBrush(Color.FromArgb((int)(34 * hot), tone))) g.FillPath(b, glass);
                g.TranslateTransform(-26 * (1 - k) + 4 * hot, 0);
                Rectangle box = new Rectangle(20, 6, 30, 30);
                using (GraphicsPath tile = Ui.Round(box, 16))
                using (Brush b = new LinearGradientBrush(box, Color.FromArgb(alpha, ControlPaint.Light(tone, 0.45f)), Color.FromArgb(alpha, tone), 60f)) g.FillPath(b, tile);
                if (k > 0.35f) g.DrawImage(image, new Rectangle(25, 11, 20, 20));
                using (Brush ink = new SolidBrush(Color.FromArgb(alpha, Ui.Ink))) g.DrawString(text, Font, ink, 63, 11);
                if (value == "") return;
                using (Font small = new Font("Segoe UI Semibold", 9f)) {
                    int w = (int)g.MeasureString(value, small).Width + 14;
                    Rectangle pill = new Rectangle(256 - w, 10, w, 22);
                    using (GraphicsPath p = Ui.Round(pill, 22))
                    using (Brush b = new SolidBrush(Color.FromArgb((int)(48 * k), tone))) g.FillPath(b, p);
                    using (Brush ink = new SolidBrush(Color.FromArgb(alpha, ControlPaint.Light(tone, 0.8f))))
                    using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(value, small, ink, pill, mid);
                }
            };
            row.MouseEnter += delegate { over = true; glide.Start(); };
            row.MouseLeave += delegate { over = false; glide.Start(); };
            row.Disposed += delegate { glide.Dispose(); };
            Ui.Style(row, ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            row.Click += delegate { close(action); };
            menu.Controls.Add(row);
        };
        Color blue = Color.FromArgb(246, 112, 72), green = Color.FromArgb(36, 176, 124), orange = Color.FromArgb(232, 140, 40),
              pink = Color.FromArgb(218, 76, 136), violet = Color.FromArgb(128, 92, 232), amber = Color.FromArgb(224, 164, 32), slate = Color.FromArgb(104, 112, 138);
        item("user", "Мой профиль", "", blue, ShowMine);
        item("group", "Группы", "", green, delegate { ShowRooms("group"); });
        item("horn", "Каналы", "", orange, delegate { ShowRooms("channel"); });
        separator();
        item("user", "Контакты", "", blue, delegate { CloseProfile(); showArchive = false; ShowRooms(null); });
        item("pin", "Избранное", "", green, delegate { showArchive = false; ShowRooms(null); Open(saved); });
        item("archive", "Архив", "", orange, delegate { CloseProfile(); showArchive = true; ShowRooms(null); });
        item("story", "Истории", "", pink, ShowStories);
        separator();
        item("mac", "Кошелёк Mac", macBalance < 0 ? "" : macBalance.ToString(), violet, ShowMac);
        item("star", "macans premium", "", amber, ShowPremium);
        if (role != "") item("block", "Админ-панель", "", pink, ShowAdmin);
        item("gear", "Настройки", "", slate, ShowSettings);

        shade.Controls.Add(menu);
        Controls.Add(shade); shade.BringToFront();
        clock.Reset(); clock.Start(); slide.Start();
    }


    // группы и каналы живут в общем списке чатов
    string roomsOnly;               // null — все чаты, "group" или "channel" — только они
    Panel roomsBar;
    Label roomsCaption;
    long roomsPolled;
    int roomsRound;
    bool roomsBusy;

    Panel BuildRoomsBar() {
        roomsBar = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Color.FromArgb(24, 21, 58), Visible = false };
        roomsCaption = new Label { Bounds = new Rectangle(14, 14, 78, 26), ForeColor = Ui.Ink, Font = new Font("Segoe UI Semibold", 12f) };
        Button create = RoomButton("+", 0, 8, 36), join = RoomButton("Найти", 0, 8, 72), close = RoomButton("×", 0, 8, 36);
        Ui.Flat(join, Ui.Soft, Ui.Link); Ui.Flat(close, Ui.Soft, Ui.Muted);
        create.Click += delegate { CreateRoom(roomsOnly, new string[] { "", "", "" }, null); };
        join.Click += delegate { JoinRoom(); };
        close.Click += delegate { ShowRooms(null); };
        roomsBar.Controls.AddRange(new Control[] { roomsCaption, create, join, close });
        roomsBar.Resize += delegate {
            close.Left = roomsBar.Width - 44;
            join.Left = close.Left - 78;
            create.Left = join.Left - 42;
        };
        return roomsBar;
    }

    void ShowRooms(string kind) {
        if (kind != null) CloseProfile();
        roomsOnly = kind;
        if (kind != null) { showArchive = false; search.Clear(); }
        roomsCaption.Text = kind == "channel" ? "Каналы" : "Группы";
        roomsBar.Visible = kind != null;
        Filter();
        if (list.Items.Count > 0) list.TopIndex = 0;
        roomsPolled = 0; PollRooms();
    }

    static bool CanWrite(Chat c) { return c == null || c.Rid == null || c.Kind != "channel" || c.Owner; }

    Dictionary<string, object> RoomReq(string op, string rid) {
        Dictionary<string, object> req = Req("room"); req["op"] = op; req["rid"] = rid; return req;
    }

    void RoomCall(Dictionary<string, object> req, Action<Dictionary<string, object>> done) {
        Call(req, done, delegate(int code, string error) { Toast.Show(error); });
    }

    Chat RoomChat(string rid) {
        Chat c = chats.Find(delegate(Chat x) { return x.Rid == rid; });
        if (c == null) { c = new Chat { Id = "room:" + rid, Rid = rid, Kind = "group", Name = "…" }; chats.Add(c); }
        return c;
    }

    void RoomHead(Chat c, Dictionary<string, object> r) {
        c.Name = Str(r, "name"); c.Kind = Str(r, "type"); c.User = Str(r, "username"); c.Bio = Str(r, "about");
        c.Owner = Str(r, "owner") == Str(Req("room"), "user").ToLower();
        c.Members = Convert.ToInt32(r["count"]);
        string photo = Str(r, "photo");
        if (photo != c.PhotoHash) { c.PhotoHash = photo; c.Photo = Photo(photo); }
    }

    void ApplyRoom(Dictionary<string, object> a) {
        if (!a.ContainsKey("room")) return;
        Dictionary<string, object> r = (Dictionary<string, object>)a["room"];
        Chat c = RoomChat(Str(r, "rid"));
        RoomHead(c, r);
        string my = Str(Req("room"), "user").ToLower();
        string key = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(r["msgs"]);
        if (key != c.RoomKey) {
            List<Msg> msgs = new List<Msg>();
            long top = c.LastId;
            int fresh = 0;
            foreach (object o in (IEnumerable)r["msgs"]) {
                Dictionary<string, object> m = (Dictionary<string, object>)o;
                long id = Convert.ToInt64(m["id"]);
                bool mine = Str(m, "from") == my;
                DateTime time = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Convert.ToDouble(m["time"])).ToLocalTime();
                msgs.Add(new Msg { Id = id, Author = Str(m, "name"), Text = Str(m, "text") + Reactions(m), Mine = mine, Time = time });
                if (id > c.LastId && !mine) fresh++;
                top = Math.Max(top, id);
            }
            c.Messages = msgs;
            if (c.RoomKey != null && fresh > 0) {
                if (!IsOnScreen(c)) c.Unread += fresh;
                if (Form.ActiveForm == null) { PlayDing(); FlashWindow(Handle, true); }
            }
            c.LastId = top; c.RoomKey = key;
            RefreshViews(c);
        }
        Filter(); UpdateHeader();
        if (c == view.Chat && !profile.Visible && !mac.Visible) bottom.Visible = CanWrite(c);
    }

    void GetRoom(Chat c) {
        Call(RoomReq("get", c.Rid), ApplyRoom, delegate(int code, string error) { });
    }

    // раз в несколько секунд: список своих групп и новые сообщения в них
    void PollRooms() {
        if (roomsBusy || !registered || DateTime.Now.Ticks - roomsPolled < TimeSpan.TicksPerSecond * 3) return;
        roomsBusy = true; roomsPolled = DateTime.Now.Ticks;
        bool all = roomsRound++ % 5 == 0;
        Call(RoomReq("list", null), delegate(Dictionary<string, object> a) {
            roomsBusy = false;
            if (!a.ContainsKey("rooms")) return;
            List<string> alive = new List<string>();
            foreach (object o in (IEnumerable)a["rooms"]) {
                Dictionary<string, object> r = (Dictionary<string, object>)o;
                string rid = Str(r, "rid"), last = Str(r, "last");
                alive.Add(rid);
                Chat c = RoomChat(rid);
                RoomHead(c, r);
                if (all || c.RoomKey == null || c.LastText != last || c == view.Chat) GetRoom(c);
                c.LastText = last;
            }
            foreach (Chat c in chats.FindAll(delegate(Chat x) { return x.Rid != null && !alive.Contains(x.Rid) && DateTime.Now.Ticks - x.AddedAt > TimeSpan.TicksPerSecond * 15; })) DropRoom(c);
            Filter();
        }, delegate(int code, string error) { roomsBusy = false; });
    }

    void DropRoom(Chat c) {
        chats.Remove(c);
        if (view.Chat == c) Open(saved);
        Filter();
    }

    void EnterRoom(string rid, string kind) {
        Chat c = RoomChat(rid);
        c.Kind = kind; c.AddedAt = DateTime.Now.Ticks;
        ShowRooms(null); showArchive = false; Filter();
        Open(c); list.TopIndex = 0;
        GetRoom(c);
    }

    void CreateRoom(string type, string[] values, string problem) {
        if (!registered) { Toast.Show("Нет связи с сервером, попробуйте чуть позже."); return; }
        Card(this, type == "group" ? "Новая группа" : "Новый канал", new string[] { "Название", "Ссылка латиницей (можно оставить пустой)", "Описание" }, values, "Создать", delegate(string[] v) {
            string link = v[1].Replace("@", "").Trim().ToLower();
            if (link == "") link = (type == "group" ? "g_" : "c_") + Guid.NewGuid().ToString("N").Substring(0, 10);
            Dictionary<string, object> req = RoomReq("create", null);
            req["type"] = type; req["name"] = v[0]; req["username"] = link; req["about"] = v[2];
            Call(req, delegate(Dictionary<string, object> a) {
                if (!a.ContainsKey("rid")) { CreateRoom(type, v, "Сервер не умеет создавать группы: обновите server.js на GitHub."); return; }
                Chat c = RoomChat(Str(a, "rid")); c.Name = v[0]; c.User = link; c.Owner = true;
                EnterRoom(c.Rid, type);
            }, delegate(int code, string error) { CreateRoom(type, v, error + " (код " + code + ")"); });
        }, problem);
    }

    void JoinRoom() {
        Card(this, "Найти по ссылке", new string[] { "Ссылка группы или канала" }, new string[] { "@" }, "Войти", delegate(string[] v) {
            Dictionary<string, object> req = RoomReq("join", null); req["username"] = v[0];
            RoomCall(req, delegate(Dictionary<string, object> a) { EnterRoom(Str(a, "rid"), "group"); });
        });
    }

    void React(Msg m) {
        Chat c = view.Chat;
        if (c == null || c.Rid == null) return;
        menu.Items.Clear();
        foreach (string mark in new string[] { "👍", "❤️", "😂", "🔥", "😢" }) {
            string emoji = mark;
            menu.Items.Add(emoji, null, delegate {
                Dictionary<string, object> req = RoomReq("react", c.Rid); req["mid"] = m.Id; req["emoji"] = emoji; RoomCall(req, ApplyRoom);
            }).ForeColor = Ui.Ink;
        }
        menu.Show(Cursor.Position);
    }

    void RoomMenu(Chat c, Control at, Point where) {
        menu.Items.Clear();
        Action<string, Action> add = delegate(string text, Action act) {
            menu.Items.Add(text, null, delegate { act(); }).ForeColor = Ui.Ink;
        };
        add("О чате", delegate { Toast.Show(c.Name + "\n@" + c.User + "\n\n" + c.Bio); });
        if (c.Owner) {
            add("Изменить фото", delegate {
                using (OpenFileDialog d = new OpenFileDialog { Filter = "Картинки|*.jpg;*.jpeg;*.png" }) {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try {
                        using (Image source = Image.FromFile(d.FileName))
                        using (Bitmap small = new Bitmap(source, 192, 192))
                        using (System.IO.MemoryStream stream = new System.IO.MemoryStream()) {
                            small.Save(stream, System.Drawing.Imaging.ImageFormat.Jpeg);
                            Dictionary<string, object> req = RoomReq("photo", c.Rid); req["photo"] = Convert.ToBase64String(stream.ToArray());
                            RoomCall(req, ApplyRoom);
                        }
                    } catch (Exception) { Toast.Show("Не удалось открыть эту картинку."); }
                }
            });
            add("Изменить", delegate {
                Card(this, "Изменить", new string[] { "Название", "Описание" }, new string[] { c.Name, c.Bio }, "Сохранить", delegate(string[] v) {
                    Dictionary<string, object> req = RoomReq("edit", c.Rid); req["name"] = v[0]; req["about"] = v[1]; RoomCall(req, ApplyRoom);
                });
            });
            add("В чёрный список", delegate {
                Card(this, "В чёрный список", new string[] { "@username" }, new string[] { "@" }, "Добавить", delegate(string[] v) {
                    Dictionary<string, object> req = RoomReq("ban", c.Rid); req["username"] = v[0]; RoomCall(req, ApplyRoom);
                });
            });
            add("Удалить", delegate {
                Card(this, "Удалить навсегда?", new string[0], new string[0], "Удалить", delegate(string[] v) {
                    RoomCall(RoomReq("delete", c.Rid), delegate { DropRoom(c); });
                });
            });
        } else add("Покинуть", delegate { RoomCall(RoomReq("leave", c.Rid), delegate { DropRoom(c); }); });
        menu.Show(at, where);
    }
}

// уведомление внизу экрана вместо всплывающего окна
class Toast : Form {
    protected override bool ShowWithoutActivation { get { return true; } }
    public static void Show(string text) {
        Toast t = new Toast { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, TopMost = true, StartPosition = FormStartPosition.Manual, BackColor = Color.FromArgb(55, 49, 120) };
        Label label = new Label { AutoSize = true, MaximumSize = new Size(420, 0), Padding = new Padding(18, 12, 18, 12), Text = text, ForeColor = Color.White, Font = new Font("Segoe UI", 10.5f), UseMnemonic = false };
        t.Controls.Add(label);
        t.ClientSize = label.GetPreferredSize(new Size(420, 0));
        Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
        t.Location = new Point(area.Right - t.Width - 20, area.Bottom - t.Height - 20);
        using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, t.Width, t.Height), 20)) t.Region = new Region(path);
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 4000 };
        timer.Tick += delegate { timer.Dispose(); t.Close(); };
        label.Click += delegate { timer.Dispose(); t.Close(); };
        Fx.FadeIn(t);
        t.Show();
        timer.Start();
    }
}

// панель без мерцания для анимации
class SmoothPanel : Panel {
    public SmoothPanel() { DoubleBuffered = true; BackColor = Ui.ChatBack; }
    // всё содержимое рисуется одним кадром: при выезжании меню не остаётся следов
    protected override CreateParams CreateParams {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x02000000; return p; }
    }
}

// плавные переходы
static class Fx {
    // 0..1 с мягким торможением в конце
    public static float Ease(float t) {
        t = Math.Max(0, Math.Min(1, t));
        return 1 - (1 - t) * (1 - t) * (1 - t);
    }

    static void Copy(Control owner, Graphics g, Size size) {
        g.Clear(Ui.ChatBack);
        try { g.CopyFromScreen(owner.PointToScreen(Point.Empty), Point.Empty, size); }
        catch (Exception) { g.Clear(Ui.ChatBack); }
    }

    // снимок окна для затемнённого фона
    public static void Grab(Control owner, Graphics g, Size size) {
        Copy(owner, g, size);
    }

    // отдельное окно проявляется из прозрачности
    public static void FadeIn(Form window) {
        double full = window.Opacity;
        window.Opacity = 0;
        System.Windows.Forms.Timer fade = new System.Windows.Forms.Timer { Interval = 10 };
        System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        window.Shown += delegate { clock.Start(); fade.Start(); };
        fade.Tick += delegate {
            float t = clock.ElapsedMilliseconds / 220f;
            if (!window.IsDisposed) window.Opacity = full * Ease(t);
            if (t >= 1 || window.IsDisposed) fade.Dispose();
        };
    }
}
