using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Text.RegularExpressions;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("macans")]
[assembly: System.Reflection.AssemblyProduct("macans")]

// значок вшивается в exe при сборке (см. build.bat)
static class AppIcon {
    public static Icon Load(int size) {
        using (Stream data = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("macans.ico"))
            return new Icon(data, size, size);
    }
}

class Msg { public long Id; public string Author, Gift; string text; public string Text { get { return text; } set { text = value == null ? null : value.Replace("\U0001F3A4", "\u25BA"); } } public string Media; public bool Mine; public DateTime Time = DateTime.Now; }   // Author в группах — имя отправителя

class Chat {
    public string Id, Name, User = "", Bio = ""; public bool Added; public long AddedAt; public Image Photo, Banner; public string PhotoHash = ""; public int Unread; public bool IsOnline; public long Seen;
    public bool Premium; public string Badge = ""; public int NameColor;
    public string ReplyTo;
    public string Rid, Kind, RoomKey, LastText; public bool Owner; public int Members; public long LastId;   // группа или канал, если Rid не пуст
    public string Label { get { return Premium ? Title + " " + (Badge == "" ? "★" : Badge) : Title; } }
    static readonly Brush[] Inks = { Ui.TextBrush, new SolidBrush(Color.FromArgb(255, 170, 130)), new SolidBrush(Color.FromArgb(110, 180, 255)),
        new SolidBrush(Color.FromArgb(255, 135, 170)), new SolidBrush(Color.FromArgb(245, 196, 80)), new SolidBrush(Color.FromArgb(140, 220, 120)) };
    public Brush Ink { get { return Inks[Premium && NameColor > 0 && NameColor < 6 ? NameColor : 0]; } }
    public bool Pinned, Archived, Blocked; public long MutedUntil;
    public string Alias = "";   // своё имя для собеседника, видно только на этом компьютере
    public string Title { get { return Alias == "" ? Name : Alias; } }
    public bool IsMuted { get { return MutedUntil > DateTime.Now.Ticks; } }
    public List<Msg> Messages = new List<Msg>();
}

static class Ui {
    public static readonly Color Accent = Color.FromArgb(236, 100, 72);
    public static readonly Color Soft = Color.FromArgb(37, 33, 84);
    public static readonly Color Back = Color.FromArgb(27, 24, 64);
    public static readonly Color ChatBack = Color.FromArgb(19, 16, 44);
    public static readonly Color Line = Color.FromArgb(13, 11, 32);
    public static readonly Color Ink = Color.FromArgb(240, 244, 248);
    public static readonly Brush TextBrush = new SolidBrush(Ink);
    public static readonly Color Muted = Color.FromArgb(167, 163, 209);
    static readonly Color[] Palette = { Color.FromArgb(229, 112, 101), Color.FromArgb(240, 160, 72), Color.FromArgb(149, 117, 205), Color.FromArgb(95, 180, 110), Color.FromArgb(72, 172, 196), Color.FromArgb(82, 148, 220), Color.FromArgb(222, 108, 150) };

    public static readonly Color Link = Color.FromArgb(255, 170, 130);

    public static Color ColorOf(string name) { return Palette[(name.GetHashCode() & 0x7fffffff) % Palette.Length]; }

    public static GraphicsPath Round(Rectangle r, int d) {
        GraphicsPath p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    // аватарка, а у premium ещё золотая звезда в углу
    public static void Avatar(Graphics g, Chat c, Rectangle r) {
        Face(g, c, r);
        if (!c.Premium || r.Width < 30) return;
        int d = Math.Max(16, r.Width / 3);
        Rectangle spot = new Rectangle(r.Right - d + 2, r.Y - 2, d, d);
        using (Brush gold = new SolidBrush(Color.FromArgb(224, 150, 40))) g.FillEllipse(gold, spot);
        using (Font f = new Font("Segoe UI Symbol", d * 0.55f, GraphicsUnit.Pixel))
        using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString("★", f, Brushes.White, spot, mid);
    }

    static void Face(Graphics g, Chat c, Rectangle r) {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (c.Photo != null) {
            using (Bitmap scaled = new Bitmap(c.Photo, r.Size))
            using (TextureBrush t = new TextureBrush(scaled)) { t.TranslateTransform(r.X, r.Y); using (GraphicsPath shape = Round(r, r.Width * 3 / 4)) g.FillPath(t, shape); }
        } else {
            Color tone = ColorOf(c.Name);
            using (Brush fill = new LinearGradientBrush(r, ControlPaint.Light(tone, 0.6f), ControlPaint.Dark(tone, 0.08f), 60f)) using (GraphicsPath shape = Round(r, r.Width * 3 / 4)) g.FillPath(fill, shape);
        }
        using (Pen rim = new Pen(Color.FromArgb(45, 255, 255, 255), 1.5f)) using (GraphicsPath edge = Round(r, r.Width * 3 / 4)) g.DrawPath(rim, edge);
        if (c.Photo != null) return;
        using (Font f = new Font("Segoe UI Semibold", r.Height / 3f))
        using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(c.Title.Substring(0, 1).ToUpper(), f, Brushes.White, r, mid);
    }

    // картинка заполняет всю область, лишнее обрезается по краям
    public static void Banner(Graphics g, Chat c, Rectangle r) {
        if (c.Banner == null) {
            using (LinearGradientBrush b = new LinearGradientBrush(r, ColorOf(c.Name), Accent, 15f)) g.FillRectangle(b, r);
            return;
        }
        float scale = Math.Max((float)r.Width / c.Banner.Width, (float)r.Height / c.Banner.Height);
        float w = r.Width / scale, h = r.Height / scale;
        g.DrawImage(c.Banner, r, new RectangleF((c.Banner.Width - w) / 2, (c.Banner.Height - h) / 2, w, h), GraphicsUnit.Pixel);
    }

    public static void Style(Control c, ControlStyles style, bool value) {
        var method = typeof(Control).GetMethod("SetStyle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        method.Invoke(c, new object[] { style, value });
    }

    public static void Flat(Button b, Color back, Color fore) {
        Style(b, ControlStyles.Selectable, false);   // без рамки из точек после нажатия
        b.TabStop = false;
        b.FlatAppearance.MouseOverBackColor = back; b.FlatAppearance.MouseDownBackColor = back;   // без вспышки
        b.Resize += delegate { if (b.Width > 16 && b.Height > 16) using (var path = Round(new Rectangle(0, 0, b.Width, b.Height), 16)) b.Region = new Region(path); };
        b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0;
        b.BackColor = back; b.ForeColor = fore; b.Cursor = Cursors.Hand;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
    public static void Placeholder(TextBox box, string text) {
        box.HandleCreated += delegate { SendMessage(box.Handle, 0x1501, (IntPtr)1, text); };
    }

    public static Panel Pill(TextBox box) {
        Panel p = new Pane { Dock = DockStyle.Fill, Padding = new Padding(14, 9, 14, 4) };
        box.BorderStyle = BorderStyle.None; box.BackColor = Soft; box.ForeColor = Ink; box.Dock = DockStyle.Fill;
        p.Paint += delegate(object o, PaintEventArgs e) {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Round(new Rectangle(0, 0, p.Width - 1, 38), 36))
            using (Brush b = new SolidBrush(Soft)) e.Graphics.FillPath(b, path);
        };
        p.BackColor = Color.Transparent;
        p.Controls.Add(box); return p;
    }
}

class Pane : Panel {
    public Pane() { DoubleBuffered = true; ResizeRedraw = true; }
}

// Общие обои на всё окно: каждая панель рисует свой кусок, поэтому кажется прозрачной
static class Wall {
    static Image custom;
    static Dictionary<Size, Bitmap> cache = new Dictionary<Size, Bitmap>();

    public static void Use(Image image) { custom = image; Clear(); }
    static void Clear() { foreach (Bitmap b in cache.Values) b.Dispose(); cache.Clear(); }

    public static void Paint(Graphics g, Control c, Rectangle area) {
        Form form = c.FindForm();
        if (area.Width <= 0 || area.Height <= 0) return;
        if (form == null || form.ClientSize.Width <= 0 || form.ClientSize.Height <= 0) {
            using (Brush b = new SolidBrush(Ui.ChatBack)) g.FillRectangle(b, area);
            return;
        }
        Bitmap wall;
        if (!cache.TryGetValue(form.ClientSize, out wall)) {
            if (cache.Count > 3) Clear();
            wall = Make(form.ClientSize);
            cache[form.ClientSize] = wall;
        }
        Point at = form.PointToClient(c.PointToScreen(Point.Empty));
        g.DrawImage(wall, area, new Rectangle(at.X + area.X, at.Y + area.Y, area.Width, area.Height), GraphicsUnit.Pixel);
    }

    static Bitmap Make(Size size) {
        Bitmap wall = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        Rectangle all = new Rectangle(Point.Empty, size);
        using (Graphics g = Graphics.FromImage(wall)) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (custom != null) {
                float scale = Math.Max((float)size.Width / custom.Width, (float)size.Height / custom.Height);
                float w = size.Width / scale, h = size.Height / scale;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(custom, all, new RectangleF((custom.Width - w) / 2, (custom.Height - h) / 2, w, h), GraphicsUnit.Pixel);
                using (Brush shade = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(shade, all);
                return wall;
            }
            using (LinearGradientBrush b = new LinearGradientBrush(all, Color.FromArgb(14, 14, 26), Color.FromArgb(58, 30, 86), 60f)) g.FillRectangle(b, all);
        }
        return wall;
    }

    static void Glow(Graphics g, float x, float y, int radius, Color color) {
        using (GraphicsPath p = new GraphicsPath()) {
            p.AddEllipse(x - radius, y - radius, radius * 2, radius * 2);
            using (PathGradientBrush b = new PathGradientBrush(p)) {
                b.CenterColor = color; b.SurroundColors = new Color[] { Color.FromArgb(0, color) };
                g.FillPath(b, p);
            }
        }
    }
}

class Glass : Pane {
    public Color Tint = Color.FromArgb(235, 18, 18, 27);
    protected override void OnPaintBackground(PaintEventArgs e) {
        Wall.Paint(e.Graphics, this, ClientRectangle);
        using (Brush b = new SolidBrush(Tint)) e.Graphics.FillRectangle(b, ClientRectangle);
    }
}

// список чатов, у которого пустое место тоже показывает обои
class GlassList : ListBox {
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x14) {
            int end = Items.Count > 0 ? Math.Max(0, GetItemRectangle(Items.Count - 1).Bottom) : 0;
            if (end < Height)
                using (Graphics g = Graphics.FromHdc(m.WParam)) {
                    Rectangle rest = new Rectangle(0, end, Width, Height - end);
                    using (Brush b = new SolidBrush(Color.FromArgb(24, 21, 58))) g.FillRectangle(b, rest);
                }
            m.Result = (IntPtr)1;
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == 0x115 || m.Msg == 0x20A) Invalidate();
    }
}

class ChatView : Panel {
    public Chat Chat;
    public Action<string> Play;
    public Action<Msg> React;
    public Action<ChatView, Msg, Point> MessageMenu;
    readonly List<KeyValuePair<Rectangle, Msg>> bubbles = new List<KeyValuePair<Rectangle, Msg>>();
    readonly List<KeyValuePair<Rectangle, string>> voices = new List<KeyValuePair<Rectangle, string>>();
    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e);
        Point at = new Point(e.X, e.Y - AutoScrollPosition.Y);
        if (e.Button == MouseButtons.Right) {
            if (Chat != null && Chat.Rid == null && MessageMenu != null)
                foreach (var b in bubbles) if (b.Key.Contains(at)) { MessageMenu(this, b.Value, e.Location); return; }
            return;
        }
        foreach (var v in voices) if (v.Key.Contains(at) && Play != null) { Play(v.Value); return; }
        if (Chat != null && Chat.Rid != null && React != null)
            foreach (var b in bubbles) if (b.Key.Contains(at)) { React(b.Value); return; }
    }
    // собирать кадр целиком перед показом, чтобы фон не мигал при прокрутке
    protected override CreateParams CreateParams {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x02000000; return p; }
    }
    public ChatView() { DoubleBuffered = true; ResizeRedraw = true; AutoScroll = true; BackColor = Ui.ChatBack; ForeColor = Ui.Ink; }
    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }

    public void ToBottom() {
        using (Graphics g = CreateGraphics()) AutoScrollMinSize = new Size(0, Draw(g, false));
        AutoScrollPosition = new Point(0, AutoScrollMinSize.Height);
        Invalidate();
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (IsHandleCreated) ToBottom(); }
    protected override void OnPaint(PaintEventArgs e) {
        Wall.Paint(e.Graphics, this, ClientRectangle);
        e.Graphics.TranslateTransform(0, AutoScrollPosition.Y);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Draw(e.Graphics, true);
    }
    int Draw(Graphics g, bool paint) {
        int y = 16;
        if (paint) { voices.Clear(); bubbles.Clear(); }
        if (Chat == null) return y;
        int max = Math.Max(160, ClientSize.Width * 2 / 3);
        if (paint && Chat.Messages.Count == 0)
            using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (Brush gray = new SolidBrush(Ui.Muted))
                g.DrawString(Chat.User == "" ? "Это ваши заметки. Их видите только вы.\n\nКак начать переписку:\n1. Введите @username друга в поиск слева (Ctrl+F)\n2. Нажмите на него в списке\n3. Напишите сообщение" : Chat.Rid != null ? "Сообщений пока нет." : "Сообщений пока нет.\nНапишите первым или отправьте подарок.", Font, gray, ClientRectangle, mid);
        DateTime day = DateTime.MinValue;
        using (Font bold = new Font("Segoe UI Semibold", 10f))
        using (Font small = new Font("Segoe UI", 8.5f))
        foreach (Msg m in Chat.Messages) {
            if (m.Time.Date != day) {
                day = m.Time.Date;
                if (paint) {
                    Rectangle pill = new Rectangle(ClientSize.Width / 2 - 55, y, 110, 24);
                    using (GraphicsPath p = Ui.Round(pill, 23))
                    using (Brush b = new SolidBrush(Color.FromArgb(150, 40, 38, 66))) g.FillPath(b, p);
                    using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(day == DateTime.Today ? "Сегодня" : day.ToString("d MMMM"), small, Ui.TextBrush, pill, mid);
                }
                y += 34;
            }
            string head = m.Mine ? "" : Chat.Rid != null && Chat.Kind == "group" ? m.Author : Chat.Label;
            Gift gift = Gift.Find(m.Gift);
            SizeF t = g.MeasureString(m.Text, Font, max);
            int headH = head == "" ? 0 : 20;
            int w = (int)Math.Max(t.Width, head == "" ? 56 : g.MeasureString(head, bold).Width) + 26;
            int h = (int)t.Height + headH + 32;
            if (gift != null) { w = Math.Max(200, w); h = headH + 200; }
            int x = m.Mine ? ClientSize.Width - w - 18 : 18;
            if (paint) {
                Rectangle bubble = new Rectangle(x, y, w, h);
                bubbles.Add(new KeyValuePair<Rectangle, Msg>(bubble, m));
                if (m.Media != null) voices.Add(new KeyValuePair<Rectangle, string>(bubble, m.Media));
                using (GraphicsPath p = Ui.Round(bubble, 22))
                using (Brush b = m.Mine ? (Brush)new LinearGradientBrush(bubble, Color.FromArgb(232, 92, 80), Color.FromArgb(124, 82, 217), 35f) : new SolidBrush(Color.FromArgb(37, 33, 84))) g.FillPath(b, p);
                if (headH > 0) using (Brush c = new SolidBrush(Ui.ColorOf(head))) g.DrawString(head, bold, c, x + 12, y + 8);
                if (gift == null) g.DrawString(m.Text, Font, Ui.TextBrush, new RectangleF(x + 12, y + 9 + headH, t.Width + 2, t.Height + 2));
                else {
                    gift.Draw(g, new Rectangle(x + (w - 140) / 2, y + 8 + headH, 140, 140), 0);
                    using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center }) {
                        g.DrawString(gift.Name, bold, Ui.TextBrush, new RectangleF(x, y + 150 + headH, w, 22), mid);
                        g.DrawString(gift.Price + " Mac", small, Ui.TextBrush, new RectangleF(x, y + 173 + headH, w, 18), mid);
                    }
                }
                using (Brush time = new SolidBrush(m.Mine ? Color.FromArgb(200, 240, 232) : Ui.Muted))
                    g.DrawString(m.Time.ToString("HH:mm"), small, time, x + w - 46, y + h - 21);
            }
            y += h + 8;
        }
        return y + 8;
    }
}

class ProfilePanel : Panel {
    public bool Plain;
    public Button Back = new Button { Text = "← Назад", Bounds = new Rectangle(20, 10, 100, 30) };
    public Button Pick = new Button { Text = "Изменить фото", Bounds = new Rectangle(20, 312, 176, 34) };
    public Button Drop = new Button { Text = "Удалить фото", Bounds = new Rectangle(204, 312, 176, 34) };
    public Button PickBanner = new Button { Text = "Изменить баннер", Bounds = new Rectangle(20, 354, 176, 34) };
    public Button DropBanner = new Button { Text = "Удалить баннер", Bounds = new Rectangle(204, 354, 176, 34) };
    public Button Save = new Button { Text = "Сохранить", Bounds = new Rectangle(20, 666, 360, 40) };
    public Button Password = new Button { Text = "Создать пароль", Bounds = new Rectangle(20, 714, 360, 40) };
    public TextBox NameBox, UserBox, AboutBox, CityBox, ServerBox;
    public byte[] Photo, Banner;
    bool canEdit, online, own;
    public Button Edit = new Button { Text = "Изменить профиль", Bounds = new Rectangle(20, 312, 360, 40) };
    public GiftGrid Gifts = new GiftGrid { Left = 20 };

    Pane card = new Pane { Size = new Size(400, 790) };
    Pane hero = new Pane { Bounds = new Rectangle(20, 50, 360, 250) };
    Pane info = new Pane { Location = new Point(20, 312), Width = 360 };
    List<Control> fields = new List<Control>();
    Chat person = new Chat { Name = "?" };
    string subtitle = "";
    List<string[]> rows = new List<string[]>();

    // собирать кадр целиком перед показом, чтобы фон не мигал при прокрутке
    protected override CreateParams CreateParams {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x02000000; return p; }
    }
    public ProfilePanel() {
        AutoScroll = true; DoubleBuffered = true; BackColor = Ui.Back; ForeColor = Ui.Ink; Visible = false; Dock = DockStyle.Fill;
        card.BackColor = Color.Transparent;
        hero.Paint += DrawHero;
        info.Paint += DrawInfo;
        card.Controls.AddRange(new Control[] { Back, hero, info, Gifts, Edit, Pick, Drop, PickBanner, DropBanner, Save, Password });
        // по баннеру и аватарке тоже можно нажать
        hero.MouseClick += delegate(object o, MouseEventArgs e) {
            if (!canEdit) return;
            if (new Rectangle(125, 75, 110, 110).Contains(e.Location)) Pick.PerformClick();
            else if (e.Y < 130) PickBanner.PerformClick();
        };
        hero.MouseMove += delegate(object o, MouseEventArgs e) {
            hero.Cursor = canEdit && (e.Y < 130 || new Rectangle(125, 75, 110, 110).Contains(e.Location)) ? Cursors.Hand : Cursors.Default;
        };
        NameBox = Field("Имя", 404, 30);
        UserBox = Field("@username (латиница, цифры, _ ; 3–20)", 468, 21);
        AboutBox = Field("О себе", 532, 120);
        CityBox = Field("Город", 596, 40);
        ServerBox = Field("Адрес сервера", 660, 200);
        Controls.Add(card);
        NameBox.TextChanged += delegate { person.Name = NameBox.Text.Trim() == "" ? "?" : NameBox.Text.Trim(); hero.Invalidate(); };
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Center(); }
    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(true); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(true); }
    protected override void OnPaintBackground(PaintEventArgs e) {
        if (Plain) { e.Graphics.Clear(Ui.Back); return; }   // в карточке без обоев
        Wall.Paint(e.Graphics, this, ClientRectangle);
        using (Brush b = new SolidBrush(Color.FromArgb(60, 13, 11, 32))) e.Graphics.FillRectangle(b, ClientRectangle);
    }
    void Center() { card.Location = new Point(Math.Max(0, (ClientSize.Width - card.Width) / 2), AutoScrollPosition.Y); }

    TextBox Field(string title, int y, int max) {
        Pane p = new Pane { Bounds = new Rectangle(20, y, 360, 56) };
        TextBox box = new TextBox { BackColor = Ui.Soft, ForeColor = Ui.Ink, BorderStyle = BorderStyle.None, MaxLength = max, Bounds = new Rectangle(14, 28, 332, 22) };
        p.Paint += delegate(object o, PaintEventArgs e) {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, 359, 55), 20))
            using (Brush b = new SolidBrush(Ui.Soft)) e.Graphics.FillPath(b, path);
            using (Font f = new Font("Segoe UI", 8.5f))
            using (Brush b = new SolidBrush(Ui.Link)) e.Graphics.DrawString(title, f, b, 11, 7);
        };
        p.Controls.Add(box); card.Controls.Add(p); fields.Add(p); return box;
    }

    void DrawHero(object s, PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, 359, 249), 32)) {
            using (Brush b = new SolidBrush(Color.FromArgb(205, Ui.Soft))) g.FillPath(b, path);
            g.SetClip(path);
            Ui.Banner(g, person, new Rectangle(0, 0, 360, 130));
            g.ResetClip();
        }
        using (Brush ring = new SolidBrush(Ui.Soft)) g.FillEllipse(ring, 124, 74, 112, 112);
        Ui.Avatar(g, person, new Rectangle(130, 80, 100, 100));
        if (online) {
            using (Brush ring = new SolidBrush(Ui.Soft)) g.FillEllipse(ring, 204, 154, 26, 26);
            g.FillEllipse(Brushes.LimeGreen, 208, 158, 18, 18);
        }
        using (StringFormat mid = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
        using (Font big = new Font("Segoe UI Semibold", 15f))
        using (Brush gray = new SolidBrush(Ui.Muted)) {
            g.DrawString(person.Label, big, person.Ink, new RectangleF(10, 189, 340, 30), mid);
            g.DrawString(subtitle, Font, gray, new RectangleF(10, 219, 340, 22), mid);
        }
    }

    void DrawInfo(object s, PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = Ui.Round(new Rectangle(0, 0, info.Width - 1, info.Height - 1), 28))
        using (Brush b = new SolidBrush(Color.FromArgb(205, Ui.Soft))) g.FillPath(b, path);
        int y = 14;
        using (Font small = new Font("Segoe UI", 8.5f))
        using (Brush gray = new SolidBrush(Ui.Muted))
            foreach (string[] row in rows) {
                int h = (int)Math.Ceiling(g.MeasureString(row[1], Font, 328).Height);
                g.DrawString(row[1], Font, Ui.TextBrush, new RectangleF(16, y, 328, h));
                g.DrawString(row[0], small, gray, 16, y + h);
                y += h + 30;
            }
    }

    public void Mark(bool premium, string badge, int color) {
        person.Premium = premium; person.Badge = badge; person.NameColor = color; hero.Invalidate();
    }

    public void SetPhoto(byte[] data, Image image) { Photo = data; person.Photo = image; hero.Invalidate(); }

    public void SetBanner(byte[] data, Image image) { Banner = data; person.Banner = image; hero.Invalidate(); }

    public void Fill(string name, string user, string bio, Image photo, Image banner, string status, bool editable, bool mine = false) {
        AutoScrollPosition = new Point(0, 0);
        string[] parts = (bio + "\n").Split('\n');
        NameBox.Text = name; UserBox.Text = user; AboutBox.Text = parts[0]; CityBox.Text = parts[1];
        person.Name = name == "" ? "?" : name; person.Photo = photo; person.Banner = banner;
        canEdit = editable; own = mine; online = !editable && status.StartsWith("в сети");
        subtitle = editable ? (user == "" ? "заполните профиль" : "@" + user) : status;

        rows.Clear();
        if (user != "") rows.Add(new string[] { "Имя пользователя", "@" + user });
        if (parts[0] != "") rows.Add(new string[] { "О себе", parts[0] });
        if (parts[1] != "") rows.Add(new string[] { "Город", parts[1] });
        int height = 16;
        using (Graphics g = CreateGraphics())
            foreach (string[] row in rows) height += (int)Math.Ceiling(g.MeasureString(row[1], Font, 328).Height) + 30;
        info.Height = height;

        foreach (Control c in fields) c.Visible = editable;
        ServerBox.Parent.Visible = false;   // адрес сервера пользователям не показывается
        Pick.Visible = Drop.Visible = PickBanner.Visible = DropBanner.Visible = Save.Visible = Password.Visible = editable;
        info.Visible = !editable;
        Edit.Visible = own && !editable;
        Gifts.Wait("Загрузка…");
        PlaceGifts();
        hero.Invalidate(); info.Invalidate();
    }

    // подарки стоят под анкетой, а в своём профиле под кнопкой «Сохранить»
    public void PlaceGifts() {
        Edit.Top = info.Bottom + 12;
        Gifts.Top = canEdit ? 770 : (own ? Edit.Bottom : info.Bottom) + 12;
        card.Height = Gifts.Bottom + 20;
        Center();
    }
}

class DarkColors : ProfessionalColorTable {
    static readonly Color Hover = Color.FromArgb(48, 43, 105);
    static readonly Color Gap = Color.FromArgb(37, 33, 84);
    public override Color ToolStripDropDownBackground { get { return Ui.Back; } }
    public override Color ImageMarginGradientBegin { get { return Ui.Back; } }
    public override Color ImageMarginGradientMiddle { get { return Ui.Back; } }
    public override Color ImageMarginGradientEnd { get { return Ui.Back; } }
    public override Color MenuItemSelected { get { return Hover; } }
    public override Color MenuItemBorder { get { return Hover; } }
    public override Color MenuBorder { get { return Ui.Line; } }
    public override Color SeparatorDark { get { return Gap; } }
    public override Color SeparatorLight { get { return Gap; } }
}

class DarkRenderer : ToolStripProfessionalRenderer {
    public DarkRenderer() : base(new DarkColors()) { }

    // скруглённые углы меню
    public static void RoundCorners(ToolStripDropDown menu) {
        menu.SizeChanged += delegate {
            using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, menu.Width, menu.Height), 18)) menu.Region = new Region(p);
        };
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
        if (!e.Item.Selected) return;
        Color ink = e.Item.ForeColor;
        // у обычных пунктов подсветка голубая, у «Удалить» красная
        Color glow = ink.ToArgb() == Ui.Ink.ToArgb() ? Color.FromArgb(55, Ui.Link) : Color.FromArgb(55, ink);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath p = Ui.Round(new Rectangle(6, 1, e.Item.Width - 12, e.Item.Height - 3), 12))
        using (Brush b = new SolidBrush(glow)) e.Graphics.FillPath(b, p);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
        using (Pen line = new Pen(Ui.Soft)) e.Graphics.DrawLine(line, 14, e.Item.Height / 2, e.Item.Width - 14, e.Item.Height / 2);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), 18))
        using (Pen edge = new Pen(Color.FromArgb(66, 58, 140))) e.Graphics.DrawPath(edge, p);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Ui.Muted; base.OnRenderArrow(e); }
}

// значки меню рисуются линиями, без файлов картинок
static class Icons {
    public static Image Draw(string kind, Color color) { return Draw(kind, color, 1); }

    public static Image Draw(string kind, Color color, int scale) {
        Bitmap b = new Bitmap(22 * scale, 22 * scale);
        using (Graphics g = Graphics.FromImage(b))
        using (Pen p = new Pen(color, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(scale, scale);
            switch (kind) {
                case "recent":
                    g.DrawEllipse(p, 3, 3, 16, 16);
                    g.DrawLines(p, new Point[] { new Point(11, 7), new Point(11, 11), new Point(14, 13) });
                    break;
                case "exact":
                    g.DrawBezier(p, 2, 11, 6, 3, 16, 3, 20, 11); g.DrawBezier(p, 2, 11, 6, 19, 16, 19, 20, 11);
                    g.DrawEllipse(p, 8, 8, 6, 6);
                    break;
                case "help":
                    g.DrawEllipse(p, 3, 3, 16, 16);
                    g.DrawBezier(p, 8, 9, 8, 5, 14, 5, 14, 9); g.DrawBezier(p, 14, 9, 14, 11, 11, 11, 11, 13);
                    g.DrawLine(p, 11f, 15.8f, 11f, 16f);
                    break;
                case "daily":
                    g.DrawRectangle(p, 3, 5, 16, 14); g.DrawLine(p, 3, 9, 19, 9);
                    g.DrawLine(p, 7, 3, 7, 6); g.DrawLine(p, 15, 3, 15, 6);
                    g.DrawLines(p, new Point[] { new Point(8, 14), new Point(10, 16), new Point(14, 12) });
                    break;
                case "logout":
                    g.DrawLines(p, new Point[] { new Point(10, 4), new Point(4, 4), new Point(4, 18), new Point(10, 18) });
                    g.DrawLine(p, 9, 11, 19, 11);
                    g.DrawLines(p, new Point[] { new Point(15, 7), new Point(19, 11), new Point(15, 15) });
                    break;
                case "chats":
                    g.DrawArc(p, 3, 3, 16, 15, 140, 330);
                    g.DrawLines(p, new Point[] { new Point(5, 15), new Point(3, 19), new Point(9, 18) });
                    break;
                case "gear":
                    g.DrawEllipse(p, 8, 8, 6, 6); g.DrawEllipse(p, 5, 5, 12, 12);
                    for (int k = 0; k < 8; k++) {
                        float cos = (float)Math.Cos(k * Math.PI / 4), sin = (float)Math.Sin(k * Math.PI / 4);
                        g.DrawLine(p, 11 + 6 * cos, 11 + 6 * sin, 11 + 9 * cos, 11 + 9 * sin);
                    }
                    break;
                case "star":
                    PointF[] star = new PointF[10];
                    for (int k = 0; k < 10; k++) {
                        double a = -Math.PI / 2 + k * Math.PI / 5, far = k % 2 == 0 ? 9 : 4;
                        star[k] = new PointF((float)(11 + far * Math.Cos(a)), (float)(11 + far * Math.Sin(a)));
                    }
                    g.DrawPolygon(p, star);
                    break;
                case "user":
                    g.DrawEllipse(p, 7, 3, 8, 8); g.DrawArc(p, 3, 12, 16, 14, 180, 180);
                    break;
                case "story":
                    for (int k = 0; k < 4; k++) g.DrawArc(p, 3, 3, 16, 16, k * 90 + 12, 66);
                    g.DrawEllipse(p, 8, 8, 6, 6);
                    break;
                case "wall":
                    g.DrawRectangle(p, 3, 4, 16, 14); g.DrawEllipse(p, 6, 7, 3, 3);
                    g.DrawLines(p, new Point[] { new Point(4, 17), new Point(9, 12), new Point(12, 15), new Point(15, 11), new Point(19, 15) });
                    break;
                case "rename":
                    g.DrawPolygon(p, new Point[] { new Point(4, 14), new Point(14, 4), new Point(18, 8), new Point(8, 18), new Point(3, 19) });
                    g.DrawLine(p, 12, 6, 16, 10);
                    break;
                case "window":
                    g.DrawRectangle(p, 7, 7, 12, 10);
                    g.DrawLines(p, new Point[] { new Point(4, 13), new Point(3, 13), new Point(3, 4), new Point(15, 4), new Point(15, 6) });
                    break;
                case "archive":
                    g.DrawRectangle(p, 3, 3, 16, 16); g.DrawLine(p, 11, 7, 11, 14);
                    g.DrawLines(p, new Point[] { new Point(8, 11), new Point(11, 14), new Point(14, 11) });
                    break;
                case "pin":
                    g.DrawPolygon(p, new Point[] { new Point(13, 3), new Point(19, 9), new Point(16, 10), new Point(13, 13), new Point(13, 17), new Point(5, 9), new Point(9, 9), new Point(12, 6) });
                    g.DrawLine(p, 9, 13, 3, 19);
                    break;
                case "mute":
                case "sound":
                    g.DrawPolygon(p, new Point[] { new Point(3, 8), new Point(6, 8), new Point(11, 4), new Point(11, 18), new Point(6, 14), new Point(3, 14) });
                    if (kind == "mute") g.DrawLine(p, 3, 3, 19, 19);
                    g.DrawArc(p, 9, 6, 9, 10, -55, 110);
                    break;
                case "unread":
                    g.DrawArc(p, 3, 4, 15, 14, 10, 290);
                    g.DrawLines(p, new Point[] { new Point(6, 16), new Point(3, 19), new Point(10, 18) });
                    g.DrawEllipse(p, 15, 3, 4, 4);
                    break;
                case "block":
                    g.DrawEllipse(p, 3, 3, 16, 16); g.DrawLine(p, 6, 6, 16, 16);
                    break;
                case "clear":
                    g.DrawLine(p, 18, 3, 11, 10);
                    g.DrawPolygon(p, new Point[] { new Point(9, 8), new Point(14, 13), new Point(10, 19), new Point(3, 13) });
                    g.DrawLine(p, 7, 16, 9, 13);
                    break;
                case "mac":
                    g.DrawEllipse(p, 2, 2, 18, 18);
                    g.DrawLines(p, new Point[] { new Point(7, 15), new Point(7, 7), new Point(11, 12), new Point(15, 7), new Point(15, 15) });
                    break;
                case "gift":
                    g.DrawRectangle(p, 3, 7, 16, 4); g.DrawRectangle(p, 5, 11, 12, 8); g.DrawLine(p, 11, 7, 11, 19);
                    g.DrawBezier(p, 11, 7, 3, 4, 8, -1, 11, 7); g.DrawBezier(p, 11, 7, 19, 4, 14, -1, 11, 7);
                    break;
                case "delete":
                    g.DrawLine(p, 3, 6, 19, 6);
                    g.DrawLines(p, new Point[] { new Point(8, 5), new Point(9, 3), new Point(13, 3), new Point(14, 5) });
                    g.DrawLines(p, new Point[] { new Point(5, 7), new Point(6, 19), new Point(16, 19), new Point(17, 7) });
                    g.DrawLine(p, 9, 10, 9, 16); g.DrawLine(p, 13, 10, 13, 16);
                    break;
            }
        }
        return b;
    }
}

class Rail : Glass {
    public Chat Me = new Chat { Name = "?" };
    public bool Archive, Mac;
    readonly Image logo = AppIcon.Load(128).ToBitmap();
    public int ChatsUnread, ArchiveUnread;
    public event Action ShowChats, ShowArchive, ShowProfile, ShowWall, ShowMac, ShowStory;
    Rectangle storyArea = new Rectangle(8, 344, 56, 58);
    Rectangle chatsArea = new Rectangle(8, 80, 56, 58), archiveArea = new Rectangle(8, 146, 56, 58), macArea = new Rectangle(8, 212, 56, 58), wallArea = new Rectangle(8, 278, 56, 58);
    Rectangle ProfileArea { get { return new Rectangle(8, Height - 82, 56, 74); } }

    public Rail() { Dock = DockStyle.Left; Width = 72; Tint = Color.FromArgb(255, 10, 14, 17); Cursor = Cursors.Hand; }

    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        if (chatsArea.Contains(e.Location)) ShowChats();
        else if (archiveArea.Contains(e.Location)) ShowArchive();
        else if (macArea.Contains(e.Location)) ShowMac();
        else if (wallArea.Contains(e.Location)) ShowWall();
        else if (storyArea.Contains(e.Location)) ShowStory();
        else if (ProfileArea.Contains(e.Location)) ShowProfile();
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawImage(logo, 14, 16, 44, 44);
        Item(g, chatsArea, "chats", "Чаты", !Archive && !Mac, ChatsUnread);
        Item(g, archiveArea, "archive", "Архив", Archive && !Mac, ArchiveUnread);
        Item(g, macArea, "mac", "Кошелёк", Mac, 0);
        Item(g, wallArea, "gear", "Настройки", false, 0);
        Item(g, storyArea, "story", "Истории", false, 0);
        Ui.Avatar(g, Me, new Rectangle(16, Height - 76, 40, 40));
        Caption(g, "Меню", Height - 32, Ui.Muted);
    }

    void Item(Graphics g, Rectangle r, string icon, string text, bool active, int count) {
        Color color = active ? Ui.Link : Ui.Muted;
        if (active)
            using (GraphicsPath p = Ui.Round(r, 22))
            using (Brush b = new SolidBrush(Color.FromArgb(55, 49, 120))) g.FillPath(b, p);
        using (Image image = Icons.Draw(icon, color)) g.DrawImage(image, r.X + 17, r.Y + 9, 22, 22);
        Caption(g, text, r.Y + 35, color);
        if (count <= 0) return;
        Rectangle badge = new Rectangle(r.Right - 22, r.Y + 1, 22, 18);
        using (GraphicsPath p = Ui.Round(badge, 17))
        using (Brush b = new SolidBrush(Ui.Accent)) g.FillPath(b, p);
        using (Font f = new Font("Segoe UI Semibold", 7.5f))
        using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(count > 99 ? "99+" : count.ToString(), f, Brushes.White, badge, mid);
    }

    void Caption(Graphics g, string text, int y, Color color) {
        using (Font f = new Font("Segoe UI", 8f))
        using (Brush b = new SolidBrush(color))
        using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center })
            g.DrawString(text, f, b, new RectangleF(0, y, Width, 18), mid);
    }
}

partial class Messenger : Form {
    readonly string myToken = LoadToken();
    bool registered, busy;
    long ack;
    System.Windows.Forms.Timer typing = new System.Windows.Forms.Timer();
    string myName, myUser, myBio;
    static byte[] myPhoto, myBanner;
    ProfilePanel profile = new ProfilePanel();
    Panel left;
    Button send, giftButton;
    MacPanel mac = new MacPanel();
    long macBalance = -1;
    Panel bottom;
    ListBox list = new GlassList();
    ChatView view = new ChatView();
    Pane header = new Pane();
    Font title = new Font("Segoe UI Semibold", 11.5f);
    TextBox input = new TextBox();
    TextBox search = new TextBox();
    List<Chat> chats = new List<Chat>();
    bool filtering;
    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    Chat saved = new Chat { Id = "saved", Name = "Избранное", Pinned = true };
    bool showArchive, canSave = true;
    Rail rail = new Rail();
    Glass top;
    int hover = -1;
    ContextMenuStrip menu = new ContextMenuStrip();

    Messenger(string name, string user, string bio) {
        myName = name; myUser = user; myBio = bio;
        Text = "macans"; BackColor = Ui.ChatBack;
        Font = new Font("Segoe UI", 10.5f);
        Size = new Size(1160, 740); Icon = AppIcon.Load(48); MinimumSize = new Size(860, 560);
        StartPosition = FormStartPosition.CenterScreen;

        list.Dock = DockStyle.Left; list.Width = 290; list.BorderStyle = BorderStyle.None;
        list.DrawMode = DrawMode.OwnerDrawFixed; list.ItemHeight = 74; list.IntegralHeight = false;
        list.DrawItem += DrawChat;
        list.BackColor = Ui.Back;
        list.SelectedIndexChanged += delegate { if (!filtering) Open((Chat)list.SelectedItem); };

        header.Dock = DockStyle.Top; header.Height = 72; header.Padding = new Padding(0); header.BackColor = Ui.Back;
        header.Paint += DrawHeader;

        bottom = new Glass { Dock = DockStyle.Bottom, Height = 62, Padding = new Padding(14, 12, 14, 10) };
        input.MaxLength = 2000; Ui.Placeholder(input, "Сообщение…");
        send = SendButton();
        send.Click += delegate { SendText(); };
        AcceptButton = send;
        Panel gap = new Panel { Dock = DockStyle.Right, Width = 10, BackColor = Color.Transparent };
        giftButton = GiftButton();
        giftButton.Click += delegate { SendGift(view.Chat, giftButton); };
        bottom.Controls.Add(Ui.Pill(input));
        bottom.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 10, BackColor = Color.Transparent });
        bottom.Controls.Add(giftButton); bottom.Controls.Add(gap); bottom.Controls.Add(send);
        InitVoice();

        view.Dock = DockStyle.Fill;
        Panel right = new Panel { Dock = DockStyle.Fill };
        right.Controls.Add(view); right.Controls.Add(header); right.Controls.Add(bottom);
        top = new Glass { Dock = DockStyle.Top, Height = 62, Padding = new Padding(62, 12, 14, 8) };
        top.Paint += delegate(object o, PaintEventArgs e) {
        };
        Ui.Placeholder(search, "Поиск");
        top.Controls.Add(Ui.Pill(search));
        top.Tint = Color.FromArgb(24, 21, 58);
        Button burger = RoomButton("≡", 10, 12, 42);
        burger.Font = new Font("Segoe UI", 16f);
        burger.Click += delegate { ShowDrawer(); };
        top.Controls.Add(burger); burger.BringToFront();
        Ui.Flat(burger, Ui.Back, Ui.Muted);

        typing.Interval = 400;
        typing.Tick += delegate { typing.Stop(); Search(); };
        search.TextChanged += delegate { typing.Stop(); typing.Start(); Filter(); };
        left = new Panel { Dock = DockStyle.Left, Width = 320, Padding = new Padding(0, 0, 1, 0), BackColor = Ui.Line };
        list.Dock = DockStyle.Fill;
        list.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left && (profile.Visible || mac.Visible)) Open((Chat)list.SelectedItem); };
        list.MouseUp += delegate(object o, MouseEventArgs e) {
            if (e.Button != MouseButtons.Right) return;
            int i = list.IndexFromPoint(e.Location);
            if (i >= 0 && i < list.Items.Count && list.GetItemRectangle(i).Contains(e.Location)) ShowMenu((Chat)list.Items[i], e.Location);
        };
        rail.ShowChats += delegate { if (mac.Visible) Open(view.Chat); showArchive = false; ShowRooms(null); };
        rail.ShowArchive += delegate { if (mac.Visible) Open(view.Chat); showArchive = true; ShowRooms(null); };
        rail.ShowMac += delegate { ShowMac(); };
        rail.ShowStory += delegate { ShowStories(); };
        rail.ShowProfile += delegate { ShowDrawer(); };
        rail.ShowWall += delegate { if (myUser == "") ShowMine(); else ShowSettings(); };
        ToolTip tips = new ToolTip { InitialDelay = 300 };
        tips.SetToolTip(send, "Отправить (Enter)");
        tips.SetToolTip(giftButton, "Отправить подарок");
        tips.SetToolTip(header, "Открыть профиль");
        KeyPreview = true;
        KeyDown += delegate(object o, KeyEventArgs e) {
            if (e.KeyCode == Keys.Escape && (profile.Visible || mac.Visible)) { CloseProfile(); e.SuppressKeyPress = true; }
            else if (e.Control && e.KeyCode == Keys.F) { search.Focus(); e.SuppressKeyPress = true; }
        };
        LoadWall();
        list.MouseMove += delegate(object o, MouseEventArgs e) {
            int i = list.IndexFromPoint(e.Location);
            SetHover(i >= 0 && i < list.Items.Count && list.GetItemRectangle(i).Contains(e.Location) ? i : -1);
        };
        list.MouseLeave += delegate { SetHover(-1); };
        list.HandleCreated += delegate { DarkScroll(list); };
        view.HandleCreated += delegate { DarkScroll(view); };
        menu.Renderer = new DarkRenderer();
        menu.ImageScalingSize = new Size(22, 22);
        menu.Font = Font;
        menu.Opacity = 0.93;
        menu.Padding = new Padding(0, 7, 0, 7);
        DarkRenderer.RoundCorners(menu);
        right.Controls.Add(profile);
        right.Controls.Add(mac);
        mac.Back.Click += delegate { Open(view.Chat); };
        view.React += React;
        view.MessageMenu += ShowMessageMenu;
        profile.Back.Click += delegate { CloseProfile(); };
        profile.Edit.Click += delegate { EditMine(); };
        profile.Save.Click += delegate { SaveProfile(); };
        profile.Password.Click += delegate { SetPassword(); };
        Ui.Flat(profile.Password, Ui.Soft, Ui.Link);
        Rounded(profile.Password, 18);
        profile.Pick.Click += delegate {
            using (OpenFileDialog o = new OpenFileDialog { Filter = "Картинки|*.jpg;*.jpeg;*.png;*.bmp;*.gif" }) {
                if (o.ShowDialog() != DialogResult.OK) return;
                try { byte[] data = MakeAvatar(o.FileName); profile.SetPhoto(data, ToImage(data)); }
                catch (Exception) { Toast.Show("Не удалось открыть эту картинку."); }
            }
        };
        profile.Drop.Click += delegate { profile.SetPhoto(null, null); };
        profile.PickBanner.Click += delegate {
            using (OpenFileDialog o = new OpenFileDialog { Filter = "Картинки|*.jpg;*.jpeg;*.png;*.bmp;*.gif" }) {
                if (o.ShowDialog() != DialogResult.OK) return;
                try { byte[] data = MakeBanner(o.FileName); profile.SetBanner(data, ToImage(data)); }
                catch (Exception) { Toast.Show("Не удалось открыть эту картинку."); }
            }
        };
        profile.DropBanner.Click += delegate { profile.SetBanner(null, null); };
        profile.Gifts.Sell += SellGift;
        header.Click += delegate { ShowProfile(view.Chat); };
        header.Cursor = Cursors.Hand;
        Ui.Flat(profile.Save, Ui.Accent, Color.White);
        Ui.Flat(profile.Edit, Ui.Accent, Color.White);
        foreach (Button b in new Button[] { profile.Back, profile.Pick, profile.Drop, profile.PickBanner, profile.DropBanner }) Ui.Flat(b, Ui.Soft, Ui.Link);
        left.Controls.Add(list); left.Controls.Add(BuildRoomsBar()); left.Controls.Add(banner); left.Controls.Add(BuildArchiveRow()); left.Controls.Add(top); left.Controls.Add(BuildGrip());
        Controls.Add(right); Controls.Add(left);

        foreach (Button b in new Button[] { profile.Back, profile.Pick, profile.Drop, profile.PickBanner, profile.DropBanner, profile.Save, profile.Edit }) Rounded(b, 18);
        if (myBanner != null) saved.Banner = ToImage(myBanner);
        RefreshMe();
        chats.Add(saved); LoadHistory(); Filter();
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int dark = 1;
        try { DwmSetWindowAttribute(Handle, 20, ref dark, 4); }
        catch (DllNotFoundException) { }
    }

    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        Open(saved); Filter();
        if (myUser == "") ShowMine();
        timer.Interval = 2000;
        timer.Tick += delegate { Sync(); };
        timer.Start();
        Sync();
    }

    static string LoadToken() {
        string file = Path.Combine(Path.GetDirectoryName(ProfilePath), "token.txt");
        if (File.Exists(file)) return File.ReadAllText(file).Trim();
        string token = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, token);
        return token;
    }

    static string Hash(byte[] d) {
        if (d == null) return "";
        using (MD5 md5 = MD5.Create()) return Convert.ToBase64String(md5.ComputeHash(d));
    }

    static string Str(object map, string key) { return Convert.ToString(((Dictionary<string, object>)map)[key]); }

    string server = LoadServer();
    Label banner = new Label { Dock = DockStyle.Top, Height = 56, Visible = false, TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.FromArgb(110, 58, 52), ForeColor = Color.White };

    static string Normalize(string address) {
        string a = address.Trim().Trim('"');
        if (a != "" && !a.Contains("://")) a = "https://" + a;
        Uri uri;
        bool ok = Uri.TryCreate(a, UriKind.Absolute, out uri) && (uri.Scheme == "https" || uri.Scheme == "http")
            && (uri.Host.Contains(".") || uri.Host == "localhost");
        // страницы управления Render и GitHub — это не адрес сервера
        if (ok && (uri.Host == "dashboard.render.com" || uri.Host == "render.com" || uri.Host == "github.com")) ok = false;
        return ok ? uri.GetLeftPart(UriPartial.Authority) : "";
    }

    static string ServerPath { get { return Path.Combine(Path.GetDirectoryName(ProfilePath), "server.txt"); } }

    static string LoadServer() {
        return Normalize(Config.Server);
    }

    Dictionary<string, object> Req(string action) {
        Dictionary<string, object> r = new Dictionary<string, object>();
        r["action"] = action; r["user"] = myUser; r["token"] = myToken;
        return r;
    }

    // Запрос идёт в фоне, ответ возвращается в поток окна
    void Call(Dictionary<string, object> req, Action<Dictionary<string, object>> ok, Action<int, string> fail) {
        string address = server;
        if (address == "") { fail(0, "Укажите адрес сервера в разделе «Мой профиль»"); return; }
        ThreadPool.QueueUserWorkItem(delegate {
            Dictionary<string, object> answer = null; int code = 0; string error = "Нет связи с сервером";
            JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 10000000 };
            try {
                using (WebClient web = new WebClient()) {
                    web.Encoding = Encoding.UTF8;
                    web.Headers[HttpRequestHeader.ContentType] = "application/json";
                    answer = json.Deserialize<Dictionary<string, object>>(web.UploadString(address, json.Serialize(req)));
                }
            } catch (WebException ex) {
                HttpWebResponse r = ex.Response as HttpWebResponse;
                if (r != null) {
                    code = (int)r.StatusCode;
                    try { error = Str(json.DeserializeObject(new StreamReader(r.GetResponseStream(), Encoding.UTF8).ReadToEnd()), "error"); }
                    catch (Exception) {
                        error = code == 404 ? "404: по этому адресу нет сервера. Проверьте, что на Render статус Live, и скопируйте адрес оттуда" : "Ошибка сервера " + code;
                    }
                }
            } catch (Exception ex) { error = ex.Message; }
            try {
                BeginInvoke((MethodInvoker)delegate {
                    if (answer != null) ok(answer); else fail(code, error);
                });
            } catch (InvalidOperationException) { }
        });
    }

    void Status(string error) { banner.Text = error; banner.Visible = error != ""; }

    // Сервер знает только поле photo, поэтому баннер едет внутри него:
    // [аватарка][баннер][длина баннера, 4 байта]["BNR1"]
    static byte[] Pack(byte[] photo, byte[] banner) {
        if (banner == null) return photo;
        using (MemoryStream m = new MemoryStream()) {
            if (photo != null) m.Write(photo, 0, photo.Length);
            m.Write(banner, 0, banner.Length);
            m.Write(BitConverter.GetBytes(banner.Length), 0, 4);
            m.Write(Encoding.ASCII.GetBytes("BNR1"), 0, 4);
            return m.ToArray();
        }
    }

    static void Unpack(byte[] data, out byte[] photo, out byte[] banner) {
        photo = data; banner = null;
        int n = data.Length;
        if (n < 8 || Encoding.ASCII.GetString(data, n - 4, 4) != "BNR1") return;
        int size = BitConverter.ToInt32(data, n - 8);
        if (size <= 0 || size > n - 8) return;
        banner = new byte[size]; Array.Copy(data, n - 8 - size, banner, 0, size);
        photo = null;
        if (n - 8 - size > 0) { photo = new byte[n - 8 - size]; Array.Copy(data, photo, photo.Length); }
    }

    static byte[] MakeBanner(string file) {
        using (Image src = Image.FromFile(file))
        using (Bitmap small = new Bitmap(480, 160))
        using (MemoryStream m = new MemoryStream()) {
            float scale = Math.Max(480f / src.Width, 160f / src.Height);
            float w = 480 / scale, h = 160 / scale;
            using (Graphics g = Graphics.FromImage(small)) {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, new Rectangle(0, 0, 480, 160), new RectangleF((src.Width - w) / 2, (src.Height - h) / 2, w, h), GraphicsUnit.Pixel);
            }
            small.Save(m, System.Drawing.Imaging.ImageFormat.Jpeg);
            return m.ToArray();
        }
    }

        // свой звук уведомления: две мягкие ноты
        static void PlayDing()
        {
            int rate = 22050, n = rate * 60 / 100;
            var ms = new System.IO.MemoryStream();
            var w = new System.IO.BinaryWriter(ms);
            w.Write("RIFF".ToCharArray()); w.Write(36 + n * 2); w.Write("WAVEfmt ".ToCharArray());
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(n * 2);
            for (int k = 0; k < n; k++)
            {
                double t = (double)k / rate, f = t < 0.09 ? 659.25 : t < 0.18 ? 830.6 : 1244.5, local = t < 0.09 ? t : t < 0.18 ? t - 0.09 : t - 0.18;
                w.Write((short)(System.Math.Sin(2 * System.Math.PI * f * t) * System.Math.Exp(-9 * local) * 9000));
            }
            ms.Position = 0;
            new System.Media.SoundPlayer(ms).Play();
        }

    Dictionary<string, object> ProfileReq(string name, string user, string about, string city, byte[] photo, byte[] banner) {
        byte[] packed = Pack(photo, banner);
        Dictionary<string, object> r = Req("profile");
        r["user"] = user; r["name"] = name; r["about"] = about; r["city"] = city;
        r["photo"] = packed == null ? "" : Convert.ToBase64String(packed); r["hash"] = Hash(packed);
        return r;
    }

    void Sync() {
        if (myUser != "") PollRooms();
        if (busy || myUser == "") return;
        busy = true;
        Action<int, string> fail = delegate(int code, string error) {
            busy = false; if (code == 401) registered = false; Status(error);
        };
        if (!registered) {
            string[] info = (myBio + "\n").Split('\n');
            Call(ProfileReq(myName, myUser, info[0], info[1], myPhoto, myBanner), delegate { busy = false; registered = true; Status(""); if (mac.Visible) RefreshMac(); }, fail);
            return;
        }
        Dictionary<string, object> req = Req("sync");
        List<string> watch = new List<string>();
        foreach (Chat c in chats) if (c != saved && c.Rid == null) watch.Add(c.Id);
        req["watch"] = watch; req["ack"] = ack;
        Call(req, delegate(Dictionary<string, object> a) {
            busy = false; Status("");
            role = a.ContainsKey("role") ? Str(a, "role") : "";
            if (a.ContainsKey("premiumUntil")) {
                premiumUntil = Convert.ToInt64(a["premiumUntil"]);
                Dictionary<string, object> look = (Dictionary<string, object>)a["look"];
                myBadge = look.ContainsKey("badge") ? Str(look, "badge") : "";
                myColor = look.ContainsKey("color") ? Convert.ToInt32(look["color"]) : 0;
                myHidden = look.ContainsKey("hidden") && (bool)look["hidden"];
                input.MaxLength = PremiumActive ? 4000 : 2000;
            }
            bool firstBatch = ack == 0, received = false, ring = false;
            if (a.ContainsKey("balance")) SetBalance(Convert.ToInt64(a["balance"]));
            foreach (Chat c in chats) c.IsOnline = false;
            foreach (object u in (System.Collections.IEnumerable)a["users"]) Upsert(u);
            foreach (object o in (System.Collections.IEnumerable)a["messages"]) {
                Dictionary<string, object> m = (Dictionary<string, object>)o;
                long id = Convert.ToInt64(m["id"]);
                if (id <= ack) continue;
                ack = id;
                Chat c = Upsert(m["from"]);
                if (c.Blocked) continue;
                c.Added = true;
                string text = Str(m, "text");
                // после перезапуска сервер может прислать ещё раз то, что уже сохранено
                if (firstBatch && c.Messages.FindIndex(Math.Max(0, c.Messages.Count - 20), delegate(Msg x) { return !x.Mine && x.Id == id && x.Text == text; }) >= 0) continue;
                c.Messages.Add(new Msg { Id = id, Author = c.Name, Text = text, Gift = m.ContainsKey("gift") ? Str(m, "gift") : null, Media = m.ContainsKey("media") ? Str(m, "media") : null });
                received = true;
                if (!IsOnScreen(c)) c.Unread++;
                RefreshViews(c);
                if (!c.IsMuted) ring = true;
            }
            if (a.ContainsKey("premiums")) {
                Dictionary<string, object> all = (Dictionary<string, object>)a["premiums"];
                bool changed = false;
                foreach (Chat c in chats) {
                    if (c == saved || !all.ContainsKey(c.Id)) continue;
                    Dictionary<string, object> x = (Dictionary<string, object>)all[c.Id];
                    bool on = (bool)x["premium"]; string badge = Str(x, "badge"); int color = Convert.ToInt32(x["color"]);
                    if (on != c.Premium || badge != c.Badge || color != c.NameColor) changed = true;
                    c.Premium = on; c.Badge = badge; c.NameColor = color;
                }
                if (changed) { SaveHistory(); view.Invalidate(); }
            }
            rail.Me.Premium = PremiumActive; rail.Me.Badge = myBadge; rail.Invalidate();
            // пишем на диск сразу, до того как следующий запрос подтвердит получение
            if (received) SaveHistory();
            if (ring && Form.ActiveForm == null) { PlayDing(); FlashWindow(Handle, true); }
            // перерисовываем только если на экране правда что-то изменилось
            string now = Snapshot();
            if (now != shownState) { shownState = now; Filter(); UpdateHeader(); }
        }, fail);
    }

    string shownState = "";

    string Snapshot() {
        StringBuilder s = new StringBuilder(DateTime.Today.Ticks.ToString());
        foreach (Chat c in chats)
            s.Append('|').Append(c.Id).Append(c.Title).Append(c.User).Append(c.IsOnline).Append(c.Premium).Append(c.Badge).Append(c.NameColor).Append(c.Unread).Append(c.Pinned)
             .Append(c.Archived).Append(c.Blocked).Append(c.IsMuted).Append(c.Added).Append(c.PhotoHash).Append(c.Messages.Count);
        return s.ToString();
    }

    Chat Upsert(object u) {
        string id = Str(u, "user").ToLowerInvariant();
        Chat c = chats.Find(delegate(Chat x) { return x != saved && x.Id == id; });
        if (c == null) { c = new Chat { Id = id }; chats.Add(c); }
        c.User = Str(u, "user"); c.Name = Str(u, "name"); c.Bio = Str(u, "about") + "\n" + Str(u, "city");
        c.Premium = ((Dictionary<string, object>)u).ContainsKey("premium") && (bool)((Dictionary<string, object>)u)["premium"];
        c.Badge = ((Dictionary<string, object>)u).ContainsKey("badge") ? Str(u, "badge") : "";
        c.NameColor = ((Dictionary<string, object>)u).ContainsKey("color") ? Convert.ToInt32(((Dictionary<string, object>)u)["color"]) : 0;
        c.IsOnline = (bool)((Dictionary<string, object>)u)["online"];
        c.Seen = ((Dictionary<string, object>)u).ContainsKey("seen") ? Convert.ToInt64(((Dictionary<string, object>)u)["seen"]) : 0;
        string hash = Str(u, "hash");
        if (hash != c.PhotoHash) {
            c.PhotoHash = hash;
            if (hash == "") { c.Photo = null; c.Banner = null; }
            else {
                Dictionary<string, object> req = Req("photo"); req["to"] = id;
                Call(req, delegate(Dictionary<string, object> a) {
                    try {
                        byte[] photo, banner;
                        Unpack(Convert.FromBase64String(Str(a, "photo")), out photo, out banner);
                        c.Photo = photo == null ? null : ToImage(photo);
                        c.Banner = banner == null ? null : ToImage(banner);
                        list.Invalidate(); header.Invalidate(); profile.Gifts.Invalidate();
                    }
                    catch (Exception) { }
                }, delegate { c.PhotoHash = ""; });
            }
        }
        return c;
    }

    void Search() {
        string q = search.Text.Trim().TrimStart('@');
        if (q.Length < 3 || !registered) return;
        Dictionary<string, object> req = Req("search"); req["q"] = q;
        Call(req, delegate(Dictionary<string, object> a) {
            foreach (object u in (System.Collections.IEnumerable)a["users"]) Upsert(u);
            Filter();
        }, delegate(int code, string error) { Status(error); });
    }

    static Image ToImage(byte[] d) {
        using (MemoryStream m = new MemoryStream(d))
        using (Image i = Image.FromStream(m)) return new Bitmap(i);
    }

    static byte[] MakeAvatar(string file) {
        using (Image src = Image.FromFile(file))
        using (Bitmap small = new Bitmap(128, 128))
        using (MemoryStream m = new MemoryStream()) {
            int side = Math.Min(src.Width, src.Height);
            using (Graphics g = Graphics.FromImage(small)) {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, new Rectangle(0, 0, 128, 128), new Rectangle((src.Width - side) / 2, (src.Height - side) / 2, side, side), GraphicsUnit.Pixel);
            }
            small.Save(m, System.Drawing.Imaging.ImageFormat.Jpeg);
            return m.ToArray();
        }
    }

    void Filter() {
        string q = search.Text.Trim().TrimStart('@');
        filtering = true;
        int scroll = list.TopIndex;
        List<Chat> shown = new List<Chat>();
        foreach (Chat c in chats) {
            bool contact = c == saved || c.Added;
            contact = contact || c.Rid != null;
            bool match = q == "" ? contact && c.Archived == showArchive && (roomsOnly == null || c.Kind == roomsOnly)
                : c.User.StartsWith(q, StringComparison.OrdinalIgnoreCase)
                  || (contact && (c.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || c.Alias.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0));
            if (match) shown.Add(c);
        }
        rail.Archive = showArchive; rail.ChatsUnread = rail.ArchiveUnread = 0;
        foreach (Chat c in chats) {
            if (c.Archived) rail.ArchiveUnread += c.Unread; else rail.ChatsUnread += c.Unread;
        }
        rail.Invalidate(); top.Invalidate();
        if (archiveRow != null) { archiveRow.Visible = q == "" && (showArchive || chats.Exists(delegate(Chat x) { return x.Archived; })); archiveRow.Invalidate(); }

        // закреплённые сверху, дальше по времени последнего сообщения
        List<Chat> order = new List<Chat>(shown);
        shown.Sort(delegate(Chat a, Chat b) {
            if (a.Pinned != b.Pinned) return a.Pinned ? -1 : 1;
            int byTime = LastTime(b).CompareTo(LastTime(a));
            return byTime != 0 ? byTime : order.IndexOf(a).CompareTo(order.IndexOf(b));
        });
        bool same = shown.Count == list.Items.Count;
        for (int k = 0; same && k < shown.Count; k++) same = list.Items[k] == shown[k];
        if (!same) {
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(shown.ToArray());
            list.EndUpdate();
        }
        if (view.Chat == null || !list.Items.Contains(view.Chat)) list.SelectedIndex = -1;
        else if (list.SelectedItem != view.Chat) list.SelectedItem = view.Chat;
        if (!same && scroll < list.Items.Count) list.TopIndex = scroll;
        list.Invalidate();
        filtering = false;
    }

    static bool Online(Chat c) { return c.IsOnline; }
    internal static string SeenText(Chat c) {
        if (c.IsOnline) return "в сети";
        if (c.Seen <= 0) return "был(а) недавно";
        return "был(а) в сети " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(c.Seen).ToLocalTime().ToString("dd.MM HH:mm");
    }

    void Open(Chat c) {
        if (c == null) return;
        CloseProfile();
        bool fresh = c != saved && c.Rid == null && !c.Added;
        if (fresh) { c.Added = true; c.AddedAt = DateTime.Now.Ticks; SaveHistory(); }
        if (c.Unread > 0) { c.Unread = 0; view.Chat = c; SaveHistory(); Filter(); }
        view.Chat = c; giftButton.Visible = c != saved && c.Rid == null; mic.Visible = c.Rid == null; bottom.Visible = CanWrite(c); view.ToBottom(); UpdateHeader(); list.Invalidate(); input.Focus();
        if (fresh) { Filter(); list.TopIndex = 0; }
    }

    void UpdateHeader() { header.Invalidate(); }

    void DrawHeader(object s, PaintEventArgs e) {
        Chat c = view.Chat;
        if (c == null) return;
        Graphics g = e.Graphics;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Wall.Paint(g, header, header.ClientRectangle);
        Rectangle capsule = new Rectangle(10, 8, Math.Max(80, header.Width - 20), 56);
        using (GraphicsPath p = Ui.Round(capsule, 40)) {
            if (c.Banner != null) {
                GraphicsState state = g.Save();
                g.SetClip(p);
                Ui.Banner(g, c, capsule);
                using (Brush shade = new SolidBrush(Color.FromArgb(125, 12, 10, 24))) g.FillRectangle(shade, capsule);
                g.Restore(state);
            } else
                using (Brush b = new SolidBrush(Color.FromArgb(165, 30, 27, 52))) g.FillPath(b, p);
            using (Pen edge = new Pen(Color.FromArgb(40, 255, 255, 255))) g.DrawPath(edge, p);
        }
        Ui.Avatar(g, c, new Rectangle(20, 15, 42, 42));
        string sub = c == saved ? "заметки для себя"
            : c.Rid != null ? (c.Kind == "channel" ? "канал · подписчиков: " : "группа · участников: ") + c.Members + " · @" + c.User
            : c.Blocked ? "@" + c.User + " · заблокирован"
            : "@" + c.User + " · " + SeenText(c);
        g.DrawString(c.Label, title, c.Ink, 74, 15);
        using (Brush b = new SolidBrush(Online(c) ? Color.FromArgb(150, 235, 160) : Color.FromArgb(215, 225, 235))) g.DrawString(sub, Font, b, 74, 37);
    }

    void SendText() {
        if (search.Focused) {
            if (list.Items.Count > 0) { Chat found = (Chat)list.Items[0]; list.SelectedItem = found; Open(found); }
            return;
        }
        Send(view.Chat, input, send);
    }

    void Send(Chat c, TextBox box, Button button) {
        string text = box.Text.Trim();
        if (c == null || text == "") return;
        if (Command(text, box)) return;
        if (c.Rid != null) {
            Dictionary<string, object> post = RoomReq("send", c.Rid); post["text"] = text;
            button.Enabled = false;
            Call(post, delegate(Dictionary<string, object> a) {
                button.Enabled = true;
                if (!box.IsDisposed && box.Text.Trim() == text) box.Clear();
                ApplyRoom(a);
            }, delegate(int code, string error) { button.Enabled = true; Toast.Show("Не отправлено: " + error); });
            return;
        }
        if (c.Blocked) { Toast.Show("Сначала разблокируйте этого пользователя."); return; }
        long sentId = 0;
        string full = (c.ReplyTo ?? "") + text;
        Action done = delegate {
            c.ReplyTo = null;
            if (sentId == 0 || !c.Messages.Exists(delegate(Msg x) { return x.Id == sentId; })) c.Messages.Add(new Msg { Id = sentId, Text = full, Mine = true });
            if (!box.IsDisposed && box.Text.Trim() == text && (box != input || view.Chat == c)) box.Clear();
            button.Enabled = true; SaveHistory(); RefreshViews(c); Filter();
        };
        if (c == saved) { done(); return; }
        Dictionary<string, object> req = Req("send"); req["to"] = c.Id; req["text"] = full;
        button.Enabled = false;
        Call(req, delegate(Dictionary<string, object> a) { sentId = Convert.ToInt64(a["id"]); done(); }, delegate(int code, string error) {
            button.Enabled = true; Toast.Show("Не отправлено: " + error);
        });
    }

    static string AdminKeyPath { get { return Path.Combine(Path.GetDirectoryName(ProfilePath), "admin.txt"); } }

    // /adminkey и /givemac выполняются приложением и никому не отправляются
    bool Command(string text, TextBox box) {
        string[] p = text.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        string name = p[0].ToLowerInvariant();
        if (name == "/adminkey") {
            if (p.Length != 2) { Toast.Show("Формат: /adminkey ключ"); return true; }
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(AdminKeyPath));
                File.WriteAllText(AdminKeyPath, p[1]);
                box.Clear(); Toast.Show("Админ-ключ сохранён на этом компьютере.");
            } catch (Exception ex) { Toast.Show("Ключ не сохранён: " + ex.Message); }
            return true;
        }
        if (name == "/premium") {
            if (p.Length != 3 || (p[2] != "month" && p[2] != "year")) { Toast.Show("Формат: /premium юзернейм month или year"); return true; }
            if (!File.Exists(AdminKeyPath)) { Toast.Show("Сначала введите админ-ключ: /adminkey ключ"); return true; }
            Dictionary<string, object> r = Req("givepremium");
            r["to"] = p[1].TrimStart('@'); r["plan"] = p[2]; r["key"] = File.ReadAllText(AdminKeyPath).Trim();
            box.Clear();
            Call(r, delegate { Toast.Show("macans premium выдан."); if (mac.Visible) RefreshMac(); }, delegate(int code, string error) { Toast.Show("Не выдан: " + error); });
            return true;
        }
        if (name != "/givemac") return false;
        long amount;
        if (p.Length != 3 || !long.TryParse(p[2], out amount) || amount < 1 || amount > 1000000) {
            Toast.Show("Формат: /givemac юзернейм количество\nНапример: /givemac ivan 100"); return true;
        }
        if (!File.Exists(AdminKeyPath)) { Toast.Show("Сначала введите админ-ключ: /adminkey ключ"); return true; }
        Dictionary<string, object> req = Req("givemac");
        req["to"] = p[1].TrimStart('@'); req["amount"] = amount; req["key"] = File.ReadAllText(AdminKeyPath).Trim();
        box.Clear();
        Call(req, delegate(Dictionary<string, object> a) {
            if (mac.Visible) RefreshMac();
            Toast.Show("Выдано " + amount + " Mac пользователю @" + Str(a, "to") + ".\nЕго баланс: " + Str(a, "total") + " Mac");
        }, delegate(int code, string error) { Toast.Show("Mac не выданы: " + error); });
        return true;
    }

    void SendGift(Chat c, Button button) {
        if (c == null || c == saved) return;
        if (c.Blocked) { Toast.Show("Сначала разблокируйте этого пользователя."); return; }
        if (!registered) { Toast.Show("Нет связи с сервером, попробуйте чуть позже."); return; }
        // панель своя в каждом окне: в главном и в отдельном окне чата
        Control bar = button;
        while (bar.Dock != DockStyle.Bottom) bar = bar.Parent;
        Control host = bar.Parent;
        GiftPanel panel = null;
        foreach (Control x in host.Controls) if (x is GiftPanel) panel = (GiftPanel)x;
        if (panel == null) panel = MakeGiftPanel(host, bar, button);
        if (panel.Visible) { panel.CloseIt(); return; }
        panel.Tag = c;
        panel.Height = Math.Min(390, host.Height * 2 / 3);
        panel.Open(macBalance);
    }

    GiftPanel MakeGiftPanel(Control host, Control bar, Button button) {
        GiftPanel panel = new GiftPanel { Font = Font };
        host.Controls.Add(panel);
        host.Controls.SetChildIndex(panel, host.Controls.GetChildIndex(bar));
        panel.Picked += delegate(Gift g) { BuyGift((Chat)panel.Tag, button, g); };
        if (host == view.Parent) {
            // переключили чат: панель закрывается, чтобы подарок не ушёл не тому
            System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 150 };
            watch.Tick += delegate { if (panel.Visible && (view.Chat != (Chat)panel.Tag || !view.Visible || !bar.Visible || profile.Visible || mac.Visible)) panel.CloseIt(); };
            watch.Start();
        }
        return panel;
    }

    void BuyGift(Chat c, Button button, Gift gift) {
        Dictionary<string, object> req = Req("gift"); req["to"] = c.Id; req["gift"] = gift.Id;
        button.Enabled = false;
        Call(req, delegate(Dictionary<string, object> a) {
            button.Enabled = true; c.Added = true;
            c.Messages.Add(new Msg { Text = "Подарок: " + gift.Name, Gift = gift.Id, Mine = true });
            SetBalance(Convert.ToInt64(a["balance"]));
            SaveHistory(); RefreshViews(c); Filter();
        }, delegate(int code, string error) {
            button.Enabled = true;
            Toast.Show("Подарок не отправлен: " + error + (code == 0 ? "\nПроверьте баланс во вкладке Mac, прежде чем отправлять ещё раз." : ""));
        });
    }

    void SetBalance(long value) {
        if (value == macBalance) return;
        macBalance = value;
        if (mac.Visible) RefreshMac();
    }

    void RefreshMac() {
        Call(Req("mac"), delegate(Dictionary<string, object> a) {
            macBalance = Convert.ToInt64(a["balance"]);
            if (a.ContainsKey("premium")) premiumUntil = Convert.ToInt64(a["premium"]);
            mac.SetPremium(a.ContainsKey("premium") ? Convert.ToInt64(a["premium"]) : 0);
            mac.SetData(macBalance, (System.Collections.IEnumerable)a["history"], (bool)a["durable"]);
        }, delegate(int code, string error) { mac.SetError(code == 404 ? "Сервер ещё не обновлён" : error); });
    }

    void ShowMac() {
        if (myUser == "") return;
        ShowPanel(mac);
        AcceptButton = null;
        RefreshMac();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool FlashWindow(IntPtr window, bool invert);

    // отдельные окна чатов
    Dictionary<Chat, ChatView> windows = new Dictionary<Chat, ChatView>();

    bool IsOnScreen(Chat c) {
        if (c == view.Chat && !profile.Visible && !mac.Visible) return true;
        ChatView v;
        return windows.TryGetValue(c, out v) && v.FindForm().WindowState != FormWindowState.Minimized;
    }

    void RefreshViews(Chat c) {
        ChatView v;
        if (view.Chat == c && !profile.Visible && !mac.Visible) view.ToBottom();
        if (windows.TryGetValue(c, out v)) v.ToBottom();
    }

    void CloseWindow(Chat c) {
        ChatView v;
        if (windows.TryGetValue(c, out v)) v.FindForm().Close();
    }

    void OpenWindow(Chat c) {
        ChatView v;
        if (windows.TryGetValue(c, out v)) {
            Form old = v.FindForm(); old.WindowState = FormWindowState.Normal; old.Activate(); return;
        }
        Form window = new Form { Text = c.Title, Font = Font, Icon = Icon, Size = new Size(480, 620), MinimumSize = new Size(360, 320), StartPosition = FormStartPosition.CenterScreen };
        window.HandleCreated += delegate {
            int dark = 1;
            try { DwmSetWindowAttribute(window.Handle, 20, ref dark, 4); }
            catch (DllNotFoundException) { }
        };
        v = new ChatView { Chat = c, Dock = DockStyle.Fill };
        v.MessageMenu += ShowMessageMenu;
        TextBox box = new TextBox { MaxLength = 2000 };
        Ui.Placeholder(box, "Сообщение…");
        Button button = SendButton();
        button.Click += delegate { Send(c, box, button); };
        Panel low = new Glass { Dock = DockStyle.Bottom, Height = 62, Padding = new Padding(14, 12, 14, 10) };
        low.Controls.Add(Ui.Pill(box));
        if (c != saved) {
            Button present = GiftButton();
            present.Click += delegate { SendGift(c, present); };
            low.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 10, BackColor = Color.Transparent });
            low.Controls.Add(present);
        }
        low.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 10, BackColor = Color.Transparent }); low.Controls.Add(button);
        window.Controls.Add(v); window.Controls.Add(low);
        window.AcceptButton = button;
        window.Activated += delegate { if (c.Unread > 0) { c.Unread = 0; SaveHistory(); Filter(); } };
        window.FormClosed += delegate { windows.Remove(c); };
        windows[c] = v;
        Fx.FadeIn(window);
        window.Show();
        v.ToBottom(); box.Focus();
    }

    void DrawChat(object s, DrawItemEventArgs e) {
        if (e.Index < 0 || e.Bounds.Width <= 0 || e.Bounds.Height <= 0) return;
        Chat c = (Chat)list.Items[e.Index];
        bool sel = (e.State & DrawItemState.Selected) != 0;
        Rectangle r = e.Bounds;
        // строка рисуется в буфер, чтобы не мигала при наведении
        using (BufferedGraphics buffer = BufferedGraphicsManager.Current.Allocate(e.Graphics, r)) {
            Graphics g = buffer.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            using (Brush bg = new SolidBrush(Color.FromArgb(24, 21, 58))) g.FillRectangle(bg, r);
            Rectangle card = new Rectangle(r.X + 8, r.Y + 3, r.Width - 16, r.Height - 6);
            using (GraphicsPath p = Ui.Round(card, 26)) {
                if (sel || e.Index == hover)
                    using (Brush b = sel ? (Brush)new LinearGradientBrush(card, Color.FromArgb(214, 76, 96), Color.FromArgb(112, 76, 200), 15f) : new SolidBrush(Color.FromArgb(42, 37, 94))) g.FillPath(b, p);
            }
                        Ui.Avatar(g, c, new Rectangle(card.X + 10, card.Y + 11, 50, 50));
            if (Online(c)) {
                using (Brush ring = new SolidBrush(Ui.Back)) g.FillEllipse(ring, card.X + 46, card.Y + 46, 16, 16);
                g.FillEllipse(Brushes.LimeGreen, card.X + 48, card.Y + 48, 12, 12);
            }
            Msg m = c.Messages.Count > 0 ? c.Messages[c.Messages.Count - 1] : null;
            string last = m != null ? (m.Mine ? "Вы: " : "") + m.Text.Replace('\n', ' ') : c == saved ? "Нет сообщений" : c.Rid != null ? (c.Kind == "channel" ? "канал" : "группа") : Online(c) ? "в сети" : "не в сети";
            Color soft = sel ? Ui.Ink : Ui.Muted;
            using (Font small = new Font("Segoe UI", 8.5f))
            using (Brush gray = new SolidBrush(soft))
            using (StringFormat f = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter }) {
                g.DrawString(c.Label, title, c.Ink, new RectangleF(card.X + 70, card.Y + 13, card.Width - 140, 24), f);
                g.DrawString(last, Font, gray, new RectangleF(card.X + 70, card.Y + 38, card.Width - 118, 22), f);
                if (m != null) g.DrawString(m.Time.ToString("HH:mm"), small, gray, card.Right - 45, card.Y + 16);
                if (c.Pinned) using (Pen pin = new Pen(soft, 2f)) {
                    g.FillEllipse(gray, card.Right - 60, card.Y + 17, 8, 8);
                    g.DrawLine(pin, card.Right - 56, card.Y + 24, card.Right - 56, card.Y + 31);
                }
            }
            if (c.Unread > 0) {
                Rectangle badge = new Rectangle(card.Right - 40, card.Y + 39, 30, 21);
                using (GraphicsPath p = Ui.Round(badge, 20))
                using (Brush b = new SolidBrush(sel ? Color.White : c.IsMuted ? Color.FromArgb(78, 76, 108) : Ui.Accent)) g.FillPath(b, p);
                using (Font small = new Font("Segoe UI Semibold", 8.5f))
                using (Brush ink = new SolidBrush(sel ? Ui.Accent : Color.White))
                using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(c.Unread > 99 ? "99+" : c.Unread.ToString(), small, ink, badge, mid);
            }
            buffer.Render();
        }
    }

    static string WallPath { get { return Path.Combine(Path.GetDirectoryName(ProfilePath), "wallpaper.jpg"); } }

    static void LoadWall() {
        try { if (File.Exists(WallPath)) Wall.Use(ToImage(File.ReadAllBytes(WallPath))); }
        catch (Exception) { }
    }

    void ShowWallMenu() {
        menu.Items.Clear();
        ToolStripMenuItem pick = NewItem("wall", "Выбрать картинку", Ui.Ink);
        pick.Click += delegate {
            using (OpenFileDialog o = new OpenFileDialog { Filter = "Картинки|*.jpg;*.jpeg;*.png;*.bmp;*.gif" }) {
                if (o.ShowDialog() != DialogResult.OK) return;
                try {
                    using (Image src = Image.FromFile(o.FileName)) {
                        float scale = Math.Min(1f, 1920f / Math.Max(src.Width, src.Height));
                        using (Bitmap small = new Bitmap(src, Math.Max(1, (int)(src.Width * scale)), Math.Max(1, (int)(src.Height * scale)))) {
                            Directory.CreateDirectory(Path.GetDirectoryName(WallPath));
                            small.Save(WallPath, System.Drawing.Imaging.ImageFormat.Jpeg);
                        }
                    }
                    LoadWall(); Repaint();
                } catch (Exception) { Toast.Show("Не удалось открыть эту картинку."); }
            }
        };
        ToolStripMenuItem reset = NewItem("clear", "Стандартный фон", Ui.Ink);
        reset.Click += delegate {
            try { File.Delete(WallPath); } catch (Exception) { }
            Wall.Use(null); Repaint();
        };
        menu.Items.Add(pick); menu.Items.Add(reset);
        menu.Show(Cursor.Position);
    }

    static void Repaint() { foreach (Form f in Application.OpenForms) f.Invalidate(true); }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(true); }

    void SetHover(int index) {
        if (index == hover) return;
        int old = hover; hover = index;
        foreach (int i in new int[] { old, index })
            if (i >= 0 && i < list.Items.Count) list.Invalidate(list.GetItemRectangle(i));
    }

    void RefreshMe() {
        rail.Me.Name = myName == "" ? "?" : myName;
        rail.Me.Photo = myPhoto == null ? null : ToImage(myPhoto);
        rail.Invalidate();
    }

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr window, string app, string ids);

    static void DarkScroll(Control c) {
        try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); }
        catch (DllNotFoundException) { }
    }

    // круглая кнопка 40×40 по центру; назначается после Ui.Flat и заменяет его скругление
    static void Circle(Button b) {
        b.Resize += delegate {
            using (GraphicsPath dot = new GraphicsPath()) { dot.AddEllipse((b.Width - 40) / 2, (b.Height - 40) / 2, 40, 40); b.Region = new Region(dot); }
        };
    }

    static Button SendButton() {
        Button button = new Button { Dock = DockStyle.Right, Width = 40, AccessibleName = "Отправить" };
        Ui.Flat(button, Ui.Accent, Color.White);
        Circle(button);
        button.Paint += delegate(object o, PaintEventArgs e) {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int top_ = (button.Height - 40) / 2;
            Rectangle all = new Rectangle(0, top_, 40, 40);
            using (LinearGradientBrush b = new LinearGradientBrush(all, Color.FromArgb(255, 134, 84), Color.FromArgb(123, 92, 240), 45f))
                e.Graphics.FillRectangle(b, 0, 0, button.Width, button.Height);
            e.Graphics.FillPolygon(Brushes.White, new Point[] { new Point(11, top_ + 11), new Point(31, top_ + 20), new Point(11, top_ + 29), new Point(15, top_ + 20) });
        };
        return button;
    }

    static Button GiftButton() {
        Button button = new Button { Dock = DockStyle.Right, Width = 40, AccessibleName = "Подарить" };
        Ui.Flat(button, Ui.Soft, Ui.Ink);
        GraphicsPath dot = new GraphicsPath(); dot.AddEllipse(0, 0, 40, 40); button.Region = new Region(dot);
        button.Image = Icons.Draw("gift", Ui.Link);
        return button;
    }

    // свой профиль выглядит как у других; поля открываются кнопкой «Изменить профиль»
    void ShowMine() { ShowMine(myUser == ""); }

    void EditMine() { ShowMine(true); }

    void ShowMine(bool edit) {
        string status = (registered ? "в сети" : "нет связи") + (PremiumActive ? " · ★ premium" : "");
        profile.Fill(myName, myUser, myBio, myPhoto == null ? null : ToImage(myPhoto), myBanner == null ? null : ToImage(myBanner), edit ? "" : status, edit, true);
        profile.ServerBox.Text = server;
        profile.UserBox.ReadOnly = true;
        profile.Password.Text = File.Exists(AuthPath) ? "Сменить пароль" : "Создать пароль";
        profile.Mark(PremiumActive, myBadge, myColor);
        profile.Photo = myPhoto; profile.Banner = myBanner;
        profile.Gifts.CanSell = true;
        LoadGifts(myUser, "Нажмите на подарок, чтобы продать.");
        bool first = myUser == "";
        profile.Back.Visible = !first; left.Enabled = !first;
        if (first) ShowPanel(profile); else FloatProfile();
        AcceptButton = edit ? profile.Save : null;
    }

    void ShowProfile(Chat c) {
        if (c == null || c.User == "") return;
        if (c.Rid != null) { RoomMenu(c, header, new Point(20, header.Height - 6)); return; }
        profile.Fill(c.Title, c.User, c.Bio, c.Photo, c.Banner, SeenText(c) + (c.Premium ? " · ★ premium" : "") + (c.Alias == "" ? "" : " · в профиле: " + c.Name), false);
        profile.Gifts.CanSell = false;
        profile.Mark(c.Premium, c.Badge, c.NameColor);
        LoadGifts(c.User, c.Title + " получил(а) эти подарки.");
        profile.Back.Visible = true;
        ShowPanel(profile);
        AcceptButton = null;
    }

    void SellGift(ReceivedGift item) {
        if (MessageBox.Show("Продать «" + item.Gift.Name + "» за " + item.Sell + " Mac? Подарок исчезнет из профиля.", "macans", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Dictionary<string, object> req = Req("sell"); req["gift"] = item.Gift.Id; req["time"] = item.Time;
        Call(req, delegate(Dictionary<string, object> a) {
            SetBalance(Convert.ToInt64(a["balance"]));
            if (profile.Visible && profile.Gifts.CanSell) LoadGifts(myUser, "Нажмите на подарок, чтобы продать.");
        }, delegate(int code, string error) { Toast.Show("Не продано: " + error); });
    }

    Chat Self() {
        return new Chat { Name = myName == "" ? "?" : myName, Photo = rail.Me.Photo, Premium = PremiumActive, Badge = myBadge };
    }

    void ShowDrawer() {
        if (myUser == "") { ShowMine(); return; }
        OpenDrawer();
    }

    void ShowCard() {
        Sheet s = new Sheet("Мой профиль");
        s.Person(Self(), registered ? "в сети" : "нет связи");
        s.Row("wall", "Установить фото", "", delegate { EditMine(); profile.Pick.PerformClick(); });
        s.Row("rename", "Изменить", "", EditMine);
        s.Gap();
        s.Row("chats", "Имя пользователя", "@" + myUser, ShowMine);
        s.Row("gift", "Мои подарки", "", ShowMine);
        s.Open(this, false);
    }

    void ShowSettings() {
        Sheet s = new Sheet("Настройки");
        s.Person(Self(), "@" + myUser);
        s.Gap();
        s.Row("wall", "Фон чатов", "", ShowWallMenu);
        s.Row("recent", "Был(а) в сети: недавно", "", delegate { SetRecent(true); });
        s.Row("exact", "Был(а) в сети: точно", "", delegate { SetRecent(false); });
        s.Row("help", "Поддержка", "", OpenSupport);
        s.Row("mac", "Купить Mac", "", BuyMac);
        s.Row("daily", "Ежедневный бонус +50 Mac", "", DailyBonus);
        s.Row("logout", "Выйти из аккаунта", "", Logout);
        s.Gap();
        s.Row("gift", "Отправить подарок", "", delegate {
            if (view.Chat == null || view.Chat == saved || view.Chat.Rid != null) Toast.Show("Сначала откройте чат с другом.");
            else { if (profile.Visible || mac.Visible) Open(view.Chat); SendGift(view.Chat, giftButton); }
        });
        s.Open(this, false);
    }

    long premiumUntil;
    string myBadge = "";
    int myColor;
    bool myHidden;
    static readonly string[] Badges = { "★", "♥", "♦", "♛", "☀", "☾" };
    static readonly string[] ColorNames = { "белый", "бирюзовый", "голубой", "розовый", "золотой", "зелёный" };

    static bool Ask(string question) {
        return MessageBox.Show(question, "macans premium", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }

    bool PremiumActive {
        get { return premiumUntil > (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }
    }

    public void ShowPremium() {
        Sheet s = new Sheet("★ macans premium");
        DateTime end = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(premiumUntil).ToLocalTime();
        s.Note(PremiumActive ? "Активен до " + end.ToString("d MMMM yyyy") : "Больше возможностей в macans", 36);
        s.Row("star", "Год за Mac", "7000 Mac", delegate { BuyPremium("year", 7000); }, "Выгоднее помесячной оплаты");
        s.Row("star", "Месяц за Mac", "1000 Mac", delegate { BuyPremium("month", 1000); }, "30 дней");
        s.Row("mac", "Оплата рублями", "", delegate { Toast.Show("Напишите администратору. Месяц 200 ₽, год 1500 ₽."); }, "200 ₽ в месяц или 1500 ₽ в год");
        s.Note("Ваши привилегии", 34);
        s.Row("star", "Значок у имени", myBadge == "" ? "★" : myBadge, delegate {
            SetLook(Badges[(Array.IndexOf(Badges, myBadge == "" ? "★" : myBadge) + 1) % Badges.Length], myColor, myHidden);
        }, "Нажмите, чтобы сменить");
        s.Row("wall", "Цвет имени", ColorNames[myColor], delegate { SetLook(myBadge, (myColor + 1) % ColorNames.Length, myHidden); }, "Виден вашим собеседникам");
        s.Row("user", "Невидимка", myHidden ? "вкл" : "выкл", delegate { SetLook(myBadge, myColor, !myHidden); }, "Другие не видят, что вы в сети");
        s.Row("chats", "Длинные сообщения", "4000", ShowPremium, "Вдвое больше обычных 2000 знаков");
        s.Open(this, false);
    }

    void BuyPremium(string plan, int price) {
        if (!Ask("Купить premium за " + price + " Mac?")) return;
        Dictionary<string, object> req = Req("buypremium"); req["plan"] = plan;
        Call(req, delegate { Toast.Show("macans premium подключён!"); Sync(); },
            delegate(int code, string error) { Toast.Show(error); });
    }

    void SetLook(string badge, int color, bool hidden) {
        if (!PremiumActive) { Toast.Show("Сначала подключите macans premium."); return; }
        Dictionary<string, object> req = Req("look"); req["badge"] = badge; req["color"] = color; req["hidden"] = hidden;
        Call(req, delegate { myBadge = badge; myColor = color; myHidden = hidden; ShowPremium(); },
            delegate(int code, string error) { Toast.Show(error); });
    }

    string role = "";

    void ShowAdmin() {
        string key = File.Exists(AdminKeyPath) ? File.ReadAllText(AdminKeyPath).Trim() : "";
        AdminPanel panel = new AdminPanel(role == "owner", key, delegate(Dictionary<string, object> data) {
            if (data.ContainsKey("key")) {
                try { File.WriteAllText(AdminKeyPath, (string)data["key"]); } catch (Exception) { }
            }
            Dictionary<string, object> req = Req((string)data["action"]);
            foreach (KeyValuePair<string, object> x in data) req[x.Key] = x.Value;
            Call(req, delegate { Toast.Show("Готово."); }, delegate(int code, string error) { Toast.Show(error); });
        });
        Pretty(panel);
        Embed(this, panel, null);
    }

    int giftsRequest;

    void LoadGifts(string user, string caption) {
        int number = ++giftsRequest;
        if (user == "") { profile.Gifts.Wait("Появятся после регистрации"); profile.PlaceGifts(); return; }
        Dictionary<string, object> req = Req("gifts"); req["to"] = user;
        Call(req, delegate(Dictionary<string, object> a) {
            if (number != giftsRequest) return;   // уже открыт другой профиль
            foreach (object u in (System.Collections.IEnumerable)a["users"]) Upsert(u);
            List<ReceivedGift> received = new List<ReceivedGift>();
            foreach (object o in (System.Collections.IEnumerable)a["gifts"]) {
                Gift gift = Gift.Find(Str(o, "gift"));
                if (gift == null) continue;
                string id = Str(o, "from").ToLowerInvariant();
                Chat from = chats.Find(delegate(Chat x) { return x != saved && x.Id == id; });
                if (from == null) from = new Chat { Id = id, Name = Str(o, "name") };
                received.Add(new ReceivedGift { Gift = gift, From = from, Time = Convert.ToInt64(((Dictionary<string, object>)o)["time"]), Sell = Convert.ToInt64(((Dictionary<string, object>)o)["sell"]), No = ((Dictionary<string, object>)o).ContainsKey("no") ? Convert.ToInt64(((Dictionary<string, object>)o)["no"]) : 0 });
            }
            profile.Gifts.Set(received, caption); profile.PlaceGifts();
        }, delegate(int code, string error) {
            if (number != giftsRequest) return;
            profile.Gifts.Wait(code == 401 ? "Нет связи, откройте профиль ещё раз" : code == 404 || code == 400 ? "Сервер ещё не обновлён" : "Не удалось загрузить подарки");
            profile.PlaceGifts();
        });
    }

    void ShowPanel(Control panel) {
        DockProfile();
        header.Visible = bottom.Visible = false;
        profile.Visible = mac.Visible = false;
        panel.Visible = true; panel.BringToFront();
        rail.Mac = panel == mac; rail.Invalidate();
    }

    static void Rounded(Control c, int d) {
        using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, c.Width, c.Height), d)) c.Region = new Region(p);
    }

    void CloseProfile() {
        if (myUser == "") return;
        DockProfile();
        profile.Visible = mac.Visible = false; left.Enabled = true;
        rail.Mac = false; rail.Invalidate();
        header.Visible = true; bottom.Visible = CanWrite(view.Chat);
        AcceptButton = send;
    }

    void SaveProfile() {
        string name = profile.NameBox.Text.Trim(), user = profile.UserBox.Text.Trim().TrimStart('@');
        string about = profile.AboutBox.Text.Trim(), city = profile.CityBox.Text.Trim();
        if (name == "" || !Regex.IsMatch(user, "^[A-Za-z0-9_]{3,20}$")) {
            Toast.Show("Введите имя и @username: 3–20 латинских букв, цифр или _"); return;
        }
        string address = Normalize(profile.ServerBox.Text);
        if (address == "") { Toast.Show("Неверный адрес сервера. Пример: https://my-chat.onrender.com"); return; }
        server = address; registered = false;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath));
            File.WriteAllText(ServerPath, address);
        } catch (Exception ex) { Toast.Show("Адрес не сохранён: " + ex.Message); }
        byte[] photo = profile.Photo, banner = profile.Banner;
        profile.Save.Enabled = false; profile.Save.Text = "Подключение…";
        Action restore = delegate { profile.Save.Enabled = true; profile.Save.Text = "Сохранить"; };
        Call(ProfileReq(name, user, about, city, photo, banner), delegate {
            restore();
            if (!string.Equals(myUser, user, StringComparison.OrdinalIgnoreCase)) ack = 0;
            myName = name; myUser = user; myBio = about + "\n" + city; myPhoto = photo; myBanner = banner; registered = true;
            saved.Banner = banner == null ? null : ToImage(banner); RefreshMe(); header.Invalidate(); list.Invalidate();
            try {
                File.WriteAllLines(ProfilePath, new string[] { name, user, about, city });
                if (photo != null) File.WriteAllBytes(PhotoPath, photo); else File.Delete(PhotoPath);
                if (banner != null) File.WriteAllBytes(BannerPath, banner); else File.Delete(BannerPath);
            } catch (Exception ex) { Toast.Show("Профиль не сохранён: " + ex.Message); }
            Status(""); CloseProfile();
        }, delegate(int code, string error) { restore(); Toast.Show(error); });
    }

    static DateTime LastTime(Chat c) {
        DateTime t = c.Messages.Count > 0 ? c.Messages[c.Messages.Count - 1].Time : DateTime.MinValue;
        return c.AddedAt > t.Ticks ? new DateTime(c.AddedAt) : t;
    }

    void ShowMenu(Chat c, Point at) {
        if (c.Rid != null) { RoomMenu(c, list, at); return; }
        menu.Items.Clear();
        AddItem(c, "window", "Открыть в отдельном окне", delegate {
            c.Unread = 0; OpenWindow(c);
        });
        menu.Items.Add(new ToolStripSeparator());
        if (c != saved) AddItem(c, "archive", c.Archived ? "Вернуть из архива" : "Архивировать", delegate {
            c.Archived = !c.Archived;
            if (c.Archived) c.Pinned = false;
        });
        if (c != saved) AddItem(c, "rename", "Переименовать", delegate { Rename(c); });
        AddItem(c, "pin", c.Pinned ? "Открепить" : "Закрепить", delegate { c.Pinned = !c.Pinned; });
        if (c != saved) {
            if (c.IsMuted) AddItem(c, "sound", "Включить уведомления", delegate { c.MutedUntil = 0; });
            else {
                ToolStripMenuItem mute = NewItem("mute", "Выключить уведомления", Ui.Ink);
                ((ToolStripDropDownMenu)mute.DropDown).ShowImageMargin = false;
                mute.DropDown.Renderer = menu.Renderer;
                mute.DropDown.Font = Font;
                mute.DropDown.Opacity = 0.93;
                mute.DropDown.Padding = new Padding(0, 7, 0, 7);
                DarkRenderer.RoundCorners(mute.DropDown);
                AddMute(mute, c, "На 1 час", 1);
                AddMute(mute, c, "На 8 часов", 8);
                AddMute(mute, c, "Навсегда", 0);
                menu.Items.Add(mute);
            }
        }
        AddItem(c, "unread", c.Unread > 0 ? "Пометить как прочитанное" : "Пометить как непрочитанное", delegate { c.Unread = c.Unread > 0 ? 0 : 1; });
        if (c != saved) AddItem(c, "block", c.Blocked ? "Разблокировать" : "Заблокировать", delegate {
            if (!c.Blocked && !Confirm("Заблокировать «" + c.Title + "»? Новые сообщения от этого пользователя не будут приходить.")) return;
            c.Blocked = !c.Blocked;
            header.Invalidate();
        });
        AddItem(c, "clear", "Очистить историю", delegate {
            if (!Confirm("Удалить все сообщения в чате «" + c.Title + "»?")) return;
            c.Messages.Clear(); c.Unread = 0;
            RefreshViews(c);
        });
        if (c != saved) AddItem(c, "delete", "Удалить чат", delegate {
            if (!Confirm("Удалить чат «" + c.Title + "» вместе с перепиской?\nУ собеседника она останется." + (c.Blocked ? "\nБлокировка тоже снимется." : ""))) return;
            CloseWindow(c);
            chats.Remove(c);
            if (view.Chat == c) Open(saved);
        });
        menu.Show(list, at);
    }

    void Rename(Chat c) {
        using (Form box = new Form { Text = "Переименовать", Font = Font, BackColor = Ui.Back, ForeColor = Ui.Ink, ClientSize = new Size(360, 156), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent }) {
            Label hint = new Label { Text = "Имя видите только вы. Пустое поле вернёт прежнее.", Bounds = new Rectangle(16, 14, 330, 40) };
            TextBox name = new TextBox { Text = c.Title, MaxLength = 30, Bounds = new Rectangle(16, 62, 328, 26), BackColor = Ui.Soft, ForeColor = Ui.Ink, BorderStyle = BorderStyle.FixedSingle };
            Button ok = new Button { Text = "Сохранить", Bounds = new Rectangle(224, 106, 120, 34), DialogResult = DialogResult.OK };
            Button cancel = new Button { Text = "Отмена", Bounds = new Rectangle(96, 106, 120, 34), DialogResult = DialogResult.Cancel };
            Ui.Flat(ok, Ui.Accent, Color.White); Ui.Flat(cancel, Ui.Soft, Ui.Ink);
            box.Controls.AddRange(new Control[] { hint, name, ok, cancel });
            box.AcceptButton = ok; box.CancelButton = cancel;
            Fx.FadeIn(box);
            if (box.ShowDialog(this) != DialogResult.OK) return;
            string text = name.Text.Trim();
            c.Alias = text == c.Name ? "" : text;
        }
        header.Invalidate(); view.Invalidate();
        ChatView v;
        if (windows.TryGetValue(c, out v)) { v.FindForm().Text = c.Title; v.Invalidate(); }
        if (profile.Visible && view.Chat == c) ShowProfile(c);
    }

    static ToolStripMenuItem NewItem(string icon, string text, Color color) {
        ToolStripMenuItem item = new ToolStripMenuItem(text, icon == null ? null : Icons.Draw(icon, color));
        item.ForeColor = color; item.Padding = new Padding(0, 6, 0, 6);
        return item;
    }

    void AddItem(Chat c, string icon, string text, Action action) {
        ToolStripMenuItem item = NewItem(icon, text, icon == "delete" ? Color.FromArgb(236, 57, 66) : Ui.Ink);
        item.Click += delegate { Apply(c, action); };
        menu.Items.Add(item);
    }

    void AddMute(ToolStripMenuItem parent, Chat c, string text, int hours) {
        ToolStripMenuItem item = NewItem(null, text, Ui.Ink);
        item.Click += delegate {
            Apply(c, delegate { c.MutedUntil = hours == 0 ? DateTime.MaxValue.Ticks : DateTime.Now.AddHours(hours).Ticks; });
        };
        parent.DropDownItems.Add(item);
    }

    void Apply(Chat c, Action action) {
        if (c != saved && !c.Added) { c.Added = true; c.AddedAt = DateTime.Now.Ticks; }
        action(); SaveHistory(); Filter();
    }

    static bool Confirm(string question) {
        return MessageBox.Show(question, "macans", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
    }

    static string HistoryPath {
        get { return Path.Combine(Path.GetDirectoryName(ProfilePath), "history.json"); }
    }

    static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }

    void SaveHistory() {
        if (!canSave) return;
        List<object> all = new List<object>();
        foreach (Chat c in chats) {
            if (c.Rid != null || (c != saved && !c.Added)) continue;   // группы хранятся на сервере
            List<object> messages = new List<object>();
            foreach (Msg m in c.Messages) {
                Dictionary<string, object> x = new Dictionary<string, object>();
                x["id"] = m.Id; x["author"] = m.Author; x["text"] = m.Text; x["mine"] = m.Mine; x["time"] = m.Time.Ticks;
                if (m.Gift != null) x["gift"] = m.Gift;
                if (m.Media != null) x["media"] = m.Media;
                messages.Add(x);
            }
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = c.Id; d["name"] = c.Name; d["user"] = c.User; d["bio"] = c.Bio; d["unread"] = c.Unread;
            d["pinned"] = c.Pinned; d["archived"] = c.Archived; d["blocked"] = c.Blocked; d["muted"] = c.MutedUntil; d["alias"] = c.Alias; d["added"] = c.AddedAt; d["premium"] = c.Premium; d["badge"] = c.Badge; d["color"] = c.NameColor; d["messages"] = messages;
            all.Add(d);
        }
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(HistoryPath));
            string temp = HistoryPath + ".tmp";
            File.WriteAllText(temp, Json().Serialize(all), Encoding.UTF8);
            if (File.Exists(HistoryPath)) File.Replace(temp, HistoryPath, HistoryPath + ".bak");
            else File.Move(temp, HistoryPath);
        } catch (Exception ex) { Status("История не сохранена: " + ex.Message); }
    }

    void LoadHistory() {
        if (!File.Exists(HistoryPath)) return;
        try {
            foreach (object o in (System.Collections.IEnumerable)Json().DeserializeObject(File.ReadAllText(HistoryPath, Encoding.UTF8))) {
                Dictionary<string, object> d = (Dictionary<string, object>)o;
                string id = Str(d, "id");
                Chat c = id == saved.Id && Str(d, "user") == "" ? saved : new Chat { Id = id, Added = true };
                c.Name = Str(d, "name"); c.User = Str(d, "user"); c.Bio = Str(d, "bio");
                c.Unread = Convert.ToInt32(d["unread"]); c.Pinned = (bool)d["pinned"]; c.Archived = (bool)d["archived"];
                c.Blocked = d.ContainsKey("blocked") && (bool)d["blocked"];
                c.MutedUntil = d.ContainsKey("muted") ? Convert.ToInt64(d["muted"]) : 0;
                c.Alias = d.ContainsKey("alias") ? Str(d, "alias") : "";
                c.AddedAt = d.ContainsKey("added") ? Convert.ToInt64(d["added"]) : 0;
                c.Premium = d.ContainsKey("premium") && (bool)d["premium"];
                c.Badge = d.ContainsKey("badge") ? Str(d, "badge") : "";
                c.NameColor = d.ContainsKey("color") ? Convert.ToInt32(d["color"]) : 0;
                foreach (object item in (System.Collections.IEnumerable)d["messages"]) {
                    Dictionary<string, object> m = (Dictionary<string, object>)item;
                    c.Messages.Add(new Msg { Media = m.ContainsKey("media") ? Str(m, "media") : null, Id = Convert.ToInt64(m["id"]), Author = Str(m, "author"), Text = Str(m, "text"),
                        Mine = (bool)m["mine"], Time = new DateTime(Convert.ToInt64(m["time"])),
                        Gift = m.ContainsKey("gift") ? Str(m, "gift") : null });
                }
                if (c != saved) chats.Add(c);
            }
        } catch (Exception ex) {
            // повреждённый файл не затираем
            canSave = false;
            Toast.Show("Не удалось прочитать историю, в этот запуск она не будет сохраняться.\n" + HistoryPath + "\n" + ex.Message);
        }
    }

    static string ProfilePath {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Messenger", "profile.txt"); }
    }

    static string BannerPath {
        get { return Path.Combine(Path.GetDirectoryName(ProfilePath), "banner.jpg"); }
    }

    static string PhotoPath {
        get { return Path.Combine(Path.GetDirectoryName(ProfilePath), "avatar.jpg"); }
    }

    [STAThread]
    static void Main() {
        if (!Application.RenderWithVisualStyles) Application.EnableVisualStyles();
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
        string name = Environment.UserName, user = "", bio = "";
        try {
            string[] l = File.ReadAllLines(ProfilePath);
            if (l.Length >= 3) { name = l[0]; user = l[1]; bio = l[2] + "\n" + (l.Length > 3 ? l[3] : ""); }
            if (l.Length > 4) File.WriteAllLines(ProfilePath, new string[] { l[0], l[1], l[2], l[3] });
            if (File.Exists(PhotoPath)) myPhoto = File.ReadAllBytes(PhotoPath);
            if (File.Exists(BannerPath)) myBanner = File.ReadAllBytes(BannerPath);
        } catch (IOException) { }
        if (!File.Exists(AuthPath) && user == "") {
            using (AuthForm auth = new AuthForm(name, user)) {
                Fx.FadeIn(auth);
                if (auth.ShowDialog() != DialogResult.OK) return;
            }
            Main();   // перечитываем сохранённый профиль
            return;
        }
        Application.Run(new Messenger(name, user, bio));
    }
}
