using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// тёмное окно-меню: шапка, строки с значками, разделители
class Sheet : Form {
    readonly FlowLayoutPanel body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
    Action chosen;
    const int W = 340;

    public Sheet(string title) {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; KeyPreview = true;
        Padding = new Padding(2); BackColor = Ui.Back; ForeColor = Ui.Ink; Font = new Font("Segoe UI", 10.5f);
        ClientSize = new Size(W + 20, 600); StartPosition = FormStartPosition.Manual;
        Panel top = new Panel { Dock = DockStyle.Top, Height = 44 };
        Label caption = new Label { Text = title, Font = new Font("Segoe UI Semibold", 12f), Bounds = new Rectangle(16, 11, 260, 26) };
        top.Controls.Add(caption);
        Drag(top); Drag(caption);
        Button close = new Button { Text = "×", Font = new Font("Segoe UI", 14f), Bounds = new Rectangle(W - 24, 6, 34, 34) };
        Ui.Flat(close, Ui.Back, Ui.Muted); close.Click += delegate { Close(); };
        top.Controls.Add(close);
        Panel host = new Panel { Dock = DockStyle.Fill };
        body.Dock = DockStyle.None;
        host.Controls.Add(body);
        host.Resize += delegate { body.SetBounds(0, 0, host.Width + SystemInformation.VerticalScrollBarWidth, host.Height); };
        Controls.Add(host); Controls.Add(top);
        KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
    }

    // окно двигается мышью за шапку
    void Drag(Control handle) {
        Point from = Point.Empty;
        handle.Cursor = Cursors.SizeAll;
        handle.MouseDown += delegate(object o, MouseEventArgs e) { from = e.Location; };
        handle.MouseMove += delegate(object o, MouseEventArgs e) {
            if (e.Button == MouseButtons.Left) Location = new Point(Left + e.X - from.X, Top + e.Y - from.Y);
        };
    }

    Pane Add(int height) {
        Pane p = new Pane { Size = new Size(W, height), Margin = new Padding(0) };
        body.Controls.Add(p); return p;
    }

    static void Text_(Graphics g, string s, float size, Color color, Rectangle r, StringAlignment align) {
        using (Font f = new Font("Segoe UI", size))
        using (Brush b = new SolidBrush(color))
        using (StringFormat fmt = new StringFormat { Alignment = align })
            g.DrawString(s, f, b, r, fmt);
    }

    public void Person(Chat who, string sub) {
        Add(170).Paint += delegate(object o, PaintEventArgs e) {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath band = Ui.Round(new Rectangle(10, 0, W - 20, 104), 28))
            using (Brush wash = new LinearGradientBrush(new Rectangle(10, 0, W - 20, 104), Color.FromArgb(214, 76, 96), Color.FromArgb(132, 70, 190), 25f)) e.Graphics.FillPath(wash, band);
            Ui.Avatar(e.Graphics, who, new Rectangle(W / 2 - 46, 6, 92, 92));
            Text_(e.Graphics, who.Label, 13f, Ui.Ink, new Rectangle(0, 108, W, 28), StringAlignment.Center);
            Text_(e.Graphics, sub, 10f, Ui.Link, new Rectangle(0, 138, W, 24), StringAlignment.Center);
        };
    }

    public void Note(string text, int height) {
        Add(height).Paint += delegate(object o, PaintEventArgs e) {
            Text_(e.Graphics, text, 10f, Ui.Muted, new Rectangle(16, 8, W - 32, height - 8), StringAlignment.Center);
        };
    }

    public void Gap() { Add(10); }

    static readonly Dictionary<string, Color> Tiles = new Dictionary<string, Color> {
        { "user", Color.FromArgb(230, 100, 80) }, { "star", Color.FromArgb(224, 150, 40) }, { "mac", Color.FromArgb(236, 100, 72) },
        { "gift", Color.FromArgb(214, 84, 122) }, { "block", Color.FromArgb(204, 76, 76) }, { "gear", Color.FromArgb(104, 122, 140) },
        { "wall", Color.FromArgb(170, 70, 140) }
    };

    public void Row(string icon, string text, string right, Action action, string desc = null) {
        Pane p = Add(desc == null ? 46 : 62);
        p.Margin = new Padding(0, 0, 0, 4); p.Cursor = Cursors.Hand;
        Image image = Icons.Draw(icon, Color.White);
        Color tile;
        if (!Tiles.TryGetValue(icon, out tile)) tile = Color.FromArgb(176, 70, 110);
        bool over = false;
        p.Paint += delegate(object o, PaintEventArgs e) {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath card = Ui.Round(new Rectangle(10, 0, W - 20, p.Height - 1), 20))
            using (Brush b = new SolidBrush(over ? Color.FromArgb(55, 49, 120) : Ui.Soft)) g.FillPath(b, card);
            int y = p.Height / 2 - 16;
            using (GraphicsPath square = Ui.Round(new Rectangle(20, y, 32, 32), 14))
            using (Brush b = new SolidBrush(tile)) g.FillPath(b, square);
            g.DrawImage(image, 25, y + 5, 22, 22);
            Text_(g, text, 10.5f, Ui.Ink, new Rectangle(62, desc == null ? 13 : 10, W - 90, 22), StringAlignment.Near);
            if (desc != null) Text_(g, desc, 8.5f, Ui.Muted, new Rectangle(62, 34, W - 90, 20), StringAlignment.Near);
            Text_(g, right == "" ? "›" : right, 10.5f, Ui.Link, new Rectangle(W - 150, desc == null ? 13 : 10, 128, 22), StringAlignment.Far);
        };
        p.MouseEnter += delegate { over = true; p.Invalidate(); };
        p.MouseLeave += delegate { over = false; p.Invalidate(); };
        p.Click += delegate { chosen = action; Close(); };
    }

    public void Big(string text, Action action) {
        Button b = new Button { Text = text, Size = new Size(W - 24, 42), Margin = new Padding(12, 12, 0, 8) };
        Ui.Flat(b, Ui.Accent, Color.White);
        b.Click += delegate { chosen = action; Close(); };
        body.Controls.Add(b);
    }

    // скруглённые углы и тонкая рамка, чтобы окно не сливалось с фоном
    protected override void OnResize(EventArgs e) {
        base.OnResize(e);
        using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, Width, Height), 24)) Region = new Region(p);
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), 24))
        using (Pen edge = new Pen(Ui.Accent)) e.Graphics.DrawPath(edge, p);
    }

    // side = выезжает слева во всю высоту окна, иначе по центру
    public void Open(Form owner, bool side) {
        Messenger.Embed(owner, this, delegate { if (chosen != null) chosen(); });
    }
}

// панель владельца; обычный админ видит только бан
class AdminPanel : Form {
    public AdminPanel(bool owner, string savedKey, Action<Dictionary<string, object>> run) {
        Text = "Админ-панель"; Font = new Font("Segoe UI", 10.5f); BackColor = Ui.Back; ForeColor = Ui.Ink;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterParent;
        FlowLayoutPanel body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(16), AutoScroll = true };
        Controls.Add(body);
        ClientSize = new Size(332, owner ? 560 : 200);
        TextBox user = Field(body, "@username пользователя", "");
        TextBox amount = null, key = null;
        if (owner) {
            key = Field(body, "Админ-ключ", savedKey); key.UseSystemPasswordChar = true;
            amount = Field(body, "Сколько Mac", "100");
        }
        Action<string, string, object> add = delegate(string title, string action, object value) {
            Button b = new Button { Text = title, Size = new Size(296, 34) };
            Ui.Flat(b, Ui.Soft, Ui.Ink);
            b.Click += delegate {
                string to = user.Text.Trim().TrimStart('@');
                if (to == "") { Toast.Show("Введите @username."); return; }
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["action"] = action; d["to"] = to;
                if (owner) d["key"] = key.Text.Trim();
                if (action == "givemac") {
                    int n;
                    if (!int.TryParse(amount.Text, out n)) { Toast.Show("Введите число Mac."); return; }
                    d["amount"] = n;
                } else if (action == "givepremium") d["plan"] = value;
                else d["on"] = value;
                if (MessageBox.Show(title + ": @" + to + "?", "macans", MessageBoxButtons.YesNo) == DialogResult.Yes) run(d);
            };
            body.Controls.Add(b);
        };
        if (owner) {
            add("Выдать Mac", "givemac", null);
            add("Premium на месяц", "givepremium", "month");
            add("Premium на год", "givepremium", "year");
            add("Дать админку", "setadmin", true);
            add("Забрать админку", "setadmin", false);
        }
        add("Забанить", "ban", true);
        add("Разбанить", "ban", false);
    }

    static TextBox Field(Control body, string title, string text) {
        body.Controls.Add(new Label { Text = title, AutoSize = true });
        TextBox box = new TextBox { Text = text, Width = 296, BackColor = Ui.Soft, ForeColor = Ui.Ink, BorderStyle = BorderStyle.FixedSingle };
        body.Controls.Add(box); return box;
    }
}
