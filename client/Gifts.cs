using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

// Подарки: цены такие же, как в server.js. Списывает Mac только сервер.
class Gift {
    public readonly string Id, Name;
    public readonly int Price;
    Gift(string id, string name, int price) { Id = id; Name = name; Price = price; }

    public static readonly Gift[] All = {
        new Gift("clover", "Клевер", 100), new Gift("candy", "Леденец", 120), new Gift("donut", "Пончик", 150), new Gift("balloon", "Шарик", 180), new Gift("cookie", "Печенье", 220), new Gift("icecream", "Мороженое", 350), new Gift("fox", "Лисёнок", 450), new Gift("frog", "Лягушонок", 600), new Gift("cactus", "Кактус", 750), new Gift("pumpkin", "Тыква", 900), new Gift("guitar", "Гитара", 1100), new Gift("gamepad", "Геймпад", 1300), new Gift("backpack", "Рюкзак", 1800), new Gift("ghost", "Призрак", 2000), new Gift("octopus", "Осьминог", 2800), new Gift("robot", "Робот", 3200), new Gift("alien", "Пришелец", 3800), new Gift("crystal", "Магический шар", 4500), new Gift("mask", "Маска", 5500), new Gift("lion", "Лев", 7000), new Gift("car", "Гиперкар", 9000), new Gift("saturn", "Планета", 11000), new Gift("phoenix", "Феникс", 13000), new Gift("skull", "Череп", 15000),
        new Gift("cat", "Котик", 200), new Gift("moon", "Луна", 800), new Gift("panda", "Панда", 1200), new Gift("unicorn", "Единорог", 5000), new Gift("crown", "Корона", 8000), new Gift("dragon", "Дракон", 10000),
        new Gift("heart", "Сердечко", 200), new Gift("rocket", "Ракетка", 2500),
        new Gift("bear", "Мишка", 300), new Gift("beer", "Бутылка пива", 250),
        new Gift("box", "Коробка", 400), new Gift("rose", "Роза", 500), new Gift("cake", "Торт", 700), new Gift("bouquet", "Букет", 1000), new Gift("champagne", "Шампанское", 1500), new Gift("trophy", "Кубок", 4000), new Gift("ring", "Кольцо", 6000), new Gift("diamond", "Алмаз", 10000)
    };

    // в магазине от обычных к легендарным
    static Gift() { Array.Sort(All, (a, b) => a.Price.CompareTo(b.Price)); }

    public static Gift Find(string id) {
        foreach (Gift g in All) if (g.Id == id) return g;
        return null;
    }

    // 3D-модель отрендерена в 24 кадра по кругу, все кадры лежат в одной картинке
    const int Side = 192, Frames = 24;
    Bitmap strip;
    static readonly Bitmap[] backs = new Bitmap[3];

    // картинка из самого exe, а если её туда не вшили, то из файла рядом с программой
    static Bitmap Load(string name) {
        Stream data = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (data == null) {
            string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
            if (!File.Exists(file)) return null;
            data = File.OpenRead(file);
        }
        using (data)
        using (Image image = Image.FromStream(data)) return new Bitmap(image);
    }

    public void Draw(Graphics g, Rectangle r, int frame, long no = 0) {
        int tier = Price >= 5000 ? 2 : Price >= 1000 ? 1 : 0;
        if (backs[tier] == null) backs[tier] = Load("bg" + tier + ".png");
        GraphicsState saved = g.Save();
        using (GraphicsPath path = Ui.Round(r, r.Width / 5)) g.SetClip(path, CombineMode.Intersect);
        if (backs[tier] != null) g.DrawImage(backs[tier], r);
        else using (Brush plain = new SolidBrush(tier == 2 ? Color.FromArgb(70, 20, 24) : tier == 1 ? Color.FromArgb(62, 140, 170) : Color.FromArgb(160, 157, 152))) g.FillRectangle(plain, r);
        long supply = (long)Math.Round(2000000.0 / Price) * 10;
        string label = no > 0 ? "#" + no : "1 из " + (supply >= 1000 ? (supply / 1000.0).ToString("0.#") + "K" : supply.ToString());
        g.TranslateTransform(r.Right - r.Width * 0.19f, r.Y + r.Height * 0.19f);
        g.RotateTransform(45);
        using (Brush shade = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillRectangle(shade, -r.Width / 2, -8, r.Width, 16);
        using (Font small = new Font("Segoe UI Semibold", 7f))
        using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(label, small, Brushes.White, new RectangleF(-r.Width / 2, -8, r.Width, 16), mid);
        g.Restore(saved);
        if (strip == null) strip = Load("gift_" + Id + ".png");
        if (strip == null) return;
        InterpolationMode old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(strip, r, new Rectangle((frame % Frames) * Side, 0, Side, Side), GraphicsUnit.Pixel);
        g.InterpolationMode = old;
    }
}

// панель подарков прямо в чате: один холст с двойной буферизацией, поэтому при прокрутке ничего не режется
class GiftPanel : Pane {
    const int CardW = 152, CardH = 150, Step = 8, Head = 40;
    readonly System.Windows.Forms.Timer spin = new System.Windows.Forms.Timer { Interval = 70 };
    int frame, scroll, over = -1, armed = -1;
    long balance;
    public event Action<Gift> Picked;

    public GiftPanel() {
        Dock = DockStyle.Bottom; Height = 390; Visible = false; BackColor = Ui.Back; TabStop = true;
        SetStyle(ControlStyles.Selectable, true);
        spin.Tick += delegate { frame++; Invalidate(); };
    }
    public void Open(long value) {
        balance = value; scroll = 0; over = armed = -1;
        Visible = true; spin.Start(); Focus(); Invalidate();
    }
    public void CloseIt() { spin.Stop(); Visible = false; }

    int Columns { get { return Math.Max(1, (Width - 16) / (CardW + Step)); } }
    int Full { get { return (Gift.All.Length + Columns - 1) / Columns * (CardH + Step) + Step; } }
    int Max { get { return Math.Max(0, Full - (Height - Head)); } }
    Rectangle Card(int i) {
        int left = (Width - Columns * (CardW + Step) + Step) / 2;
        return new Rectangle(left + i % Columns * (CardW + Step), Head + i / Columns * (CardH + Step) - scroll, CardW, CardH);
    }
    int Hit(Point p) {
        if (p.Y < Head) return -1;
        for (int i = 0; i < Gift.All.Length; i++) if (Card(i).Contains(p)) return i;
        return -1;
    }
    void ScrollTo(int value) { scroll = Math.Max(0, Math.Min(Max, value)); Invalidate(); }

    protected override bool IsInputKey(Keys key) { return key == Keys.Escape || base.IsInputKey(key); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Escape) CloseIt(); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); scroll = Math.Min(scroll, Max); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollTo(scroll - e.Delta / 2); }
    void Drag(MouseEventArgs e) { ScrollTo((int)((double)(e.Y - Head) / Math.Max(1, Height - Head) * Full) - (Height - Head) / 2); }
    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left && e.X > Width - 16) { Drag(e); return; }
        over = Hit(e.Location); Cursor = over >= 0 ? Cursors.Hand : Cursors.Default;
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e); Focus();
        if (e.Button != MouseButtons.Left) return;
        if (e.Y < Head && e.X > Width - 48) { CloseIt(); return; }
        if (e.X > Width - 16) { Drag(e); return; }
        int i = Hit(e.Location);
        if (i < 0) return;
        Gift gift = Gift.All[i];
        if (balance >= 0 && balance < gift.Price) { Toast.Show("Не хватает Mac: нужно " + gift.Price + ", у вас " + balance + "."); return; }
        if (armed != i) { armed = i; Invalidate(); return; }   // второй щелчок подтверждает покупку
        CloseIt();
        if (Picked != null) Picked(gift);
    }

    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center })
        using (Brush muted = new SolidBrush(Ui.Muted))
        using (Brush link = new SolidBrush(Ui.Link)) {
            g.SetClip(new Rectangle(0, Head, Width, Height - Head));
            for (int i = 0; i < Gift.All.Length; i++) {
                Rectangle c = Card(i);
                if (c.Bottom < Head || c.Top > Height) continue;
                Gift gift = Gift.All[i];
                using (GraphicsPath p = Ui.Round(c, 28))
                using (Brush b = new SolidBrush(i == over ? Color.FromArgb(55, 49, 120) : Ui.Soft)) g.FillPath(b, p);
                gift.Draw(g, new Rectangle(c.X + 28, c.Y + 4, 96, 96), frame);
                g.DrawString(gift.Name, Font, Ui.TextBrush, new RectangleF(c.X, c.Y + 102, CardW, 22), mid);
                g.DrawString(i == armed ? "Нажмите ещё раз" : gift.Price + " Mac", Font, balance < 0 || balance >= gift.Price ? link : muted, new RectangleF(c.X, c.Y + 125, CardW, 22), mid);
            }
            g.ResetClip();
            g.DrawString(balance < 0 ? "Подарки · баланс загружается…" : "Подарки · ваш баланс: " + balance + " Mac", Font, Ui.TextBrush, 14, 10);
            g.DrawString("✕", Font, muted, Width - 34, 10);
            if (Max > 0) {
                int track = Height - Head, thumb = Math.Max(30, track * track / Full);
                g.FillRectangle(muted, Width - 8, Head + (track - thumb) * scroll / Max, 4, thumb);
            }
        }
    }
}

// вкладка Mac: баланс, история зачислений и история трат
class MacPanel : Panel {
    public Button Back = new Button { Text = "← Назад", Bounds = new Rectangle(20, 10, 100, 30) };
    Button credits = new Button { Text = "Зачисления", Bounds = new Rectangle(20, 232, 176, 34) };
    Button spends = new Button { Text = "Траты", Bounds = new Rectangle(204, 232, 176, 34) };
    Button premium = new Button { Text = "★ macans premium", Bounds = new Rectangle(20, 190, 360, 34) };
    long premiumUntil;
    Pane card = new Pane { Size = new Size(400, 300) };
    Pane hero = new Pane { Bounds = new Rectangle(20, 50, 360, 130) };
    Pane list = new Pane { Location = new Point(20, 278), Size = new Size(360, 60) };
    long balance = -1;
    string status = "Загрузка…", warning = "";
    bool showSpends;
    List<Dictionary<string, object>> history = new List<Dictionary<string, object>>();

    // собирать кадр целиком перед показом, чтобы фон не мигал при прокрутке
    protected override CreateParams CreateParams {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x02000000; return p; }
    }
    public MacPanel() {
        AutoScroll = true; DoubleBuffered = true; BackColor = Ui.Back; ForeColor = Ui.Ink; Visible = false; Dock = DockStyle.Fill;
        card.BackColor = hero.BackColor = list.BackColor = Color.Transparent;
        card.Controls.AddRange(new Control[] { Back, hero, premium, credits, spends, list });
        Controls.Add(card);
        foreach (Button b in new Button[] { Back, premium, credits, spends }) {
            Ui.Flat(b, Ui.Soft, Ui.Ink);
            using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, b.Width, b.Height), 18)) b.Region = new Region(p);
        }
        credits.Click += delegate { showSpends = false; Rebuild(); };
        spends.Click += delegate { showSpends = true; Rebuild(); };
        premium.Click += delegate { ((Messenger)FindForm()).ShowPremium(); };
        hero.Paint += DrawHero;
        list.Paint += DrawList;
        Rebuild();
    }

    public void SetData(long value, System.Collections.IEnumerable items, bool durable) {
        balance = value; status = "";
        warning = durable ? "" : "Сервер без базы: баланс временный";
        history.Clear();
        foreach (object item in items) history.Add((Dictionary<string, object>)item);
        Rebuild();
    }

    static DateTime Date(long ms) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime(); }
    static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }
    public void SetPremium(long until) { premiumUntil = until; premium.Text = until > Now() ? "★ macans premium активен" : "★ Купить macans premium"; }

    public void SetError(string error) { status = error; Rebuild(); }

    List<Dictionary<string, object>> Shown() {
        return history.FindAll(delegate(Dictionary<string, object> x) { return Convert.ToInt64(x["amount"]) < 0 == showSpends; });
    }

    void Rebuild() {
        credits.BackColor = showSpends ? Ui.Soft : Ui.Accent;
        spends.BackColor = showSpends ? Ui.Accent : Ui.Soft;
        list.Height = Math.Max(1, Shown().Count) * 62 + 8;
        card.Height = list.Top + list.Height + 20;
        Center(); hero.Invalidate(); list.Invalidate();
    }

    void Center() { card.Location = new Point(Math.Max(0, (ClientSize.Width - card.Width) / 2), AutoScrollPosition.Y); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Center(); }
    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(true); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(true); }
    protected override void OnPaintBackground(PaintEventArgs e) {
        Wall.Paint(e.Graphics, this, ClientRectangle);
        using (Brush b = new SolidBrush(Color.FromArgb(60, 13, 11, 32))) e.Graphics.FillRectangle(b, ClientRectangle);
    }

    void DrawHero(object s, PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle all = new Rectangle(0, 0, 359, 129);
        using (GraphicsPath p = Ui.Round(all, 32))
        using (LinearGradientBrush b = new LinearGradientBrush(all, Color.FromArgb(240, 104, 70), Color.FromArgb(110, 80, 200), 25f)) g.FillPath(b, p);
        using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center })
        using (Font big = new Font("Segoe UI Semibold", 30f))
        using (Font small = new Font("Segoe UI", 8.5f)) {
            g.DrawString("Ваш баланс", Font, Brushes.White, new RectangleF(0, 14, 360, 22), mid);
            g.DrawString(balance < 0 ? "…" : balance + " Mac", big, Brushes.White, new RectangleF(0, 40, 360, 58), mid);
            g.DrawString(status != "" ? status : warning, small, Brushes.White, new RectangleF(8, 100, 344, 26), mid);
        }
    }

    void DrawList(object s, PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, 359, list.Height - 1), 28))
        using (Brush b = new SolidBrush(Color.FromArgb(205, Ui.Soft))) g.FillPath(b, p);
        List<Dictionary<string, object>> rows = Shown();
        using (Font small = new Font("Segoe UI", 8.5f))
        using (Font bold = new Font("Segoe UI Semibold", 11f))
        using (Brush gray = new SolidBrush(Ui.Muted))
        using (Brush plus = new SolidBrush(Color.FromArgb(150, 235, 160)))
        using (Brush minus = new SolidBrush(Color.FromArgb(255, 140, 140)))
        using (StringFormat one = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
        using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far }) {
            if (rows.Count == 0) g.DrawString(showSpends ? "Трат пока нет" : "Зачислений пока нет", Font, gray, 16, 22);
            int y = 12;
            foreach (Dictionary<string, object> row in rows) {
                long amount = Convert.ToInt64(row["amount"]);
                DateTime time = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Convert.ToDouble(row["time"])).ToLocalTime();
                g.DrawString(Convert.ToString(row["text"]), Font, Ui.TextBrush, new RectangleF(16, y, 250, 24), one);
                g.DrawString(time.ToString("d MMMM yyyy, HH:mm"), small, gray, 16, y + 27);
                g.DrawString((amount > 0 ? "+" : "") + amount, bold, amount > 0 ? plus : minus, new RectangleF(250, y + 10, 96, 26), right);
                y += 62;
            }
        }
    }
}

class ReceivedGift { public Gift Gift; public Chat From; public long Time, Sell, No; }

// сетка полученных подарков в профиле: три в ряд, в углу аватарка отправителя
class GiftGrid : Pane {
    List<ReceivedGift> items = new List<ReceivedGift>();
    string note = "Загрузка…", footer = "";

    public bool CanSell;
    public event Action<ReceivedGift> Sell;
    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e);
        for (int i = 0; CanSell && i < items.Count; i++)
            if (new Rectangle(i % 3 * 122, 34 + i / 3 * 122, 116, 116).Contains(e.Location)) { Sell(items[i]); return; }
    }

    public GiftGrid() { Width = 360; Height = 90; BackColor = Color.Transparent; }

    public void Wait(string text) { items.Clear(); note = text; Fit(); }
    public void Set(List<ReceivedGift> received, string caption) {
        received.Sort((a, b) => b.Gift.Price.CompareTo(a.Gift.Price));   // свои подарки: сначала самые редкие
        items = received; footer = caption; note = received.Count == 0 ? "Подарков пока нет" : ""; Fit();
    }

    void Fit() {
        Height = note != "" ? 90 : 34 + (items.Count + 2) / 3 * 122 + 46;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center })
        using (Font bold = new Font("Segoe UI Semibold", 11f))
        using (Brush gray = new SolidBrush(Ui.Muted)) {
            g.DrawString(items.Count > 0 ? "Подарки · " + items.Count : "Подарки", bold, Ui.TextBrush, 4, 4);
            if (note != "") { g.DrawString(note, Font, gray, new RectangleF(0, 44, 360, 40), mid); return; }
            for (int i = 0; i < items.Count; i++) {
                Rectangle cell = new Rectangle(i % 3 * 122, 34 + i / 3 * 122, 116, 116);
                using (GraphicsPath p = Ui.Round(cell, 24))
                using (Brush b = new SolidBrush(Color.FromArgb(215, Ui.Soft))) g.FillPath(b, p);
                items[i].Gift.Draw(g, cell, 0, items[i].No);
                Ui.Avatar(g, items[i].From, new Rectangle(cell.X + 6, cell.Y + 6, 24, 24));
            }
            g.DrawString(footer, Font, gray, new RectangleF(0, Height - 40, 360, 40), mid);
        }
    }
}
