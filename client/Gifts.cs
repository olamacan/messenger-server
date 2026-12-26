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
        new Gift("cat", "Котик", 200), new Gift("moon", "Луна", 800), new Gift("panda", "Панда", 1200), new Gift("unicorn", "Единорог", 5000), new Gift("crown", "Корона", 8000), new Gift("dragon", "Дракон", 10000),
        new Gift("heart", "Сердечко", 200), new Gift("rocket", "Ракетка", 2500),
        new Gift("bear", "Мишка", 300), new Gift("beer", "Бутылка пива", 250),
        new Gift("box", "Коробка", 400), new Gift("rose", "Роза", 500), new Gift("cake", "Торт", 700), new Gift("bouquet", "Букет", 1000), new Gift("champagne", "Шампанское", 1500), new Gift("trophy", "Кубок", 4000), new Gift("ring", "Кольцо", 6000), new Gift("diamond", "Алмаз", 10000)
    };

    public static Gift Find(string id) {
        foreach (Gift g in All) if (g.Id == id) return g;
        return null;
    }

    // 3D-модель отрендерена в 24 кадра по кругу, все кадры лежат в одной картинке
    const int Side = 192, Frames = 24;
    Bitmap strip;

    public void Draw(Graphics g, Rectangle r, int frame) {
        if (Price >= 1000) {   // фон редких подарков
            Rectangle area = r;
            Color glow = Price >= 4000 ? Color.FromArgb(225, 185, 70) : Color.FromArgb(140, 90, 220);
            using (var path = new System.Drawing.Drawing2D.GraphicsPath()) {
                path.AddEllipse(area);
                using (var shine = new System.Drawing.Drawing2D.PathGradientBrush(path)) {
                    shine.CenterColor = Color.FromArgb(230, glow); shine.SurroundColors = new Color[] { Color.FromArgb(0, glow) };
                    g.FillPath(shine, path);
                }
            }
            using (var star = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                for (int k = 0; k < 8; k++)
                    g.FillEllipse(star, area.X + area.Width / 2 + (int)(Math.Cos(k * Math.PI / 4) * area.Width * 0.42), area.Y + area.Height / 2 + (int)(Math.Sin(k * Math.PI / 4) * area.Height * 0.42), 4, 4);
        }
        if (strip == null)
            using (Stream data = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("gift_" + Id + ".png"))
            using (Image image = Image.FromStream(data)) strip = new Bitmap(image);
        InterpolationMode old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(strip, r, new Rectangle((frame % Frames) * Side, 0, Side, Side), GraphicsUnit.Pixel);
        g.InterpolationMode = old;
    }
}

// окно выбора подарка, подарки в нём вращаются
static class GiftPicker {
    public static Gift Ask(IWin32Window owner, string to, long balance, Font font) {
        Gift chosen = null;
        int frame = 0;
        using (Form box = new Form { Text = "Подарок для " + to, Font = font, BackColor = Ui.Back, ForeColor = Ui.Ink, ClientSize = new Size(1004, 584), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent })
        using (System.Windows.Forms.Timer spin = new System.Windows.Forms.Timer { Interval = 70 }) {
            box.Controls.Add(new Label { Text = balance < 0 ? "Баланс загружается…" : "Ваш баланс: " + balance + " Mac", Bounds = new Rectangle(16, 16, 400, 24) });
            List<Pane> cards = new List<Pane>();
            for (int i = 0; i < Gift.All.Length; i++) {
                Gift gift = Gift.All[i];
                Pane card = new Pane { Bounds = new Rectangle(16 + i % 6 * 164, 50 + i / 6 * 158, 152, 150), Cursor = Cursors.Hand };
                bool enough = balance < 0 || balance >= gift.Price;
                card.Paint += delegate(object o, PaintEventArgs e) {
                    Graphics g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    bool over = card.ClientRectangle.Contains(card.PointToClient(Cursor.Position));
                    using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, 151, 149), 28))
                    using (Brush b = new SolidBrush(over ? Color.FromArgb(40, 58, 64) : Ui.Soft)) g.FillPath(b, p);
                    gift.Draw(g, new Rectangle(28, 2, 96, 96), frame);
                    using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center })
                    using (Brush price = new SolidBrush(enough ? Ui.Link : Ui.Muted)) {
                        g.DrawString(gift.Name, card.Font, Ui.TextBrush, new RectangleF(0, 100, 152, 24), mid);
                        g.DrawString(gift.Price + " Mac", card.Font, price, new RectangleF(0, 124, 152, 22), mid);
                    }
                };
                card.Click += delegate {
                    if (!enough) { MessageBox.Show("Не хватает Mac: нужно " + gift.Price + ", у вас " + balance + "."); return; }
                    if (MessageBox.Show("Подарить «" + gift.Name + "» за " + gift.Price + " Mac пользователю " + to + "?", "macans", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    chosen = gift; box.DialogResult = DialogResult.OK;
                };
                cards.Add(card); box.Controls.Add(card);
            }
            Button cancel = new Button { Text = "Отмена", Bounds = new Rectangle(540, 536, 120, 34), DialogResult = DialogResult.Cancel };
            Ui.Flat(cancel, Ui.Soft, Ui.Ink);
            box.Controls.Add(cancel); box.CancelButton = cancel;
            spin.Tick += delegate { frame++; foreach (Pane c in cards) c.Invalidate(); };
            spin.Start();
            box.ShowDialog(owner);
        }
        return chosen;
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
        using (Brush b = new SolidBrush(Color.FromArgb(60, 8, 11, 14))) e.Graphics.FillRectangle(b, ClientRectangle);
    }

    void DrawHero(object s, PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle all = new Rectangle(0, 0, 359, 129);
        using (GraphicsPath p = Ui.Round(all, 32))
        using (LinearGradientBrush b = new LinearGradientBrush(all, Color.FromArgb(18, 140, 120), Color.FromArgb(20, 100, 120), 25f)) g.FillPath(b, p);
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

class ReceivedGift { public Gift Gift; public Chat From; public long Time, Sell; }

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
                items[i].Gift.Draw(g, new Rectangle(cell.X + 10, cell.Y + 12, 96, 96), 0);
                Ui.Avatar(g, items[i].From, new Rectangle(cell.X + 6, cell.Y + 6, 24, 24));
            }
            g.DrawString(footer, Font, gray, new RectangleF(0, Height - 40, 360, 40), mid);
        }
    }
}
