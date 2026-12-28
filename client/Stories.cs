using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

// истории: публикуют только с premium, смотрят все
partial class Messenger {
    static string S(object map, string key) { return Convert.ToString(((Dictionary<string, object>)map)[key]); }

    void ShowStories() {
        if (!registered) { Toast.Show("Нет связи с сервером, попробуйте чуть позже."); return; }
        if (loadingStories) return;
        loadingStories = true;
        Call(Req("stories"), delegate(Dictionary<string, object> a) {
            loadingStories = false;
            // истории одного автора идут подряд, от старых к новым
            List<StoryGroup> groups = new List<StoryGroup>();
            foreach (object o in (System.Collections.IEnumerable)a["stories"]) {
                string from = S(o, "user").ToLowerInvariant();
                if (chats.Find(delegate(Chat c) { return c.Id == from && c.Blocked; }) != null) continue;
                StoryGroup g = groups.Find(delegate(StoryGroup x) { return x.User == from; });
                if (g == null) { g = new StoryGroup { User = from, Who = StoryAuthor(from, S(o, "name")) }; groups.Add(g); }
                g.Items.Insert(0, (Dictionary<string, object>)o);
            }
            // сначала те, где есть непросмотренное
            List<StoryGroup> order = groups.FindAll(delegate(StoryGroup g) { return !g.Seen; });
            order.AddRange(groups.FindAll(delegate(StoryGroup g) { return g.Seen; }));

            int start = -1; bool create = false;
            using (StoryList menu = new StoryList(order, PremiumActive, Self())) {
                Fx.FadeIn(menu);
                menu.ShowDialog(this);
                start = menu.Chosen; create = menu.Create;
            }
            if (create) NewStory();
            else if (start >= 0) Watch(order, start);
        }, delegate(int code, string error) { loadingStories = false; Toast.Show(error); });
    }

    bool loadingStories;

    Chat StoryAuthor(string user, string name) {
        if (user == myUser.ToLowerInvariant()) return Self();
        Chat known = chats.Find(delegate(Chat c) { return c != saved && c.Id == user; });
        return known ?? new Chat { Id = user, Name = name == "" ? user : name };
    }

    static Control Player(string file, Action ended) {
        System.Windows.Controls.MediaElement media = new System.Windows.Controls.MediaElement { LoadedBehavior = System.Windows.Controls.MediaState.Manual, Source = new Uri(file) };
        media.MediaEnded += delegate { ended(); };
        System.Windows.Forms.Integration.ElementHost host = new System.Windows.Forms.Integration.ElementHost { Child = media, BackColor = Color.Black };
        media.Play();
        return host;
    }

    // фон из цветов самого фото: сверху средний цвет верхней строки, снизу нижней
    static Bitmap Frame(Image picture) {
        Bitmap frame = new Bitmap(360, 640);
        using (Graphics g = Graphics.FromImage(frame)) {
            Color top = Color.FromArgb(240, 104, 70), low = Color.FromArgb(120, 52, 100);
            if (picture != null)
                using (Bitmap tiny = new Bitmap(picture, 1, 8)) { top = tiny.GetPixel(0, 0); low = tiny.GetPixel(0, 7); }
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, 360, 640), top, low, 90f)) g.FillRectangle(b, 0, 0, 360, 640);
            if (picture != null) {
                float k = Math.Min(360f / picture.Width, 640f / picture.Height);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(picture, (360 - picture.Width * k) / 2, (640 - picture.Height * k) / 2, picture.Width * k, picture.Height * k);
            }
        }
        return frame;
    }

    // качество снижается, пока картинка не поместится в запрос
    static byte[] Jpeg(Bitmap frame) {
        ImageCodecInfo jpeg = Array.Find(ImageCodecInfo.GetImageEncoders(), delegate(ImageCodecInfo c) { return c.MimeType == "image/jpeg"; });
        for (long quality = 85; ; quality -= 15)
            using (MemoryStream m = new MemoryStream())
            using (EncoderParameters p = new EncoderParameters(1)) {
                p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                frame.Save(m, jpeg, p);
                if (m.Length <= 65000 || quality <= 10) return m.ToArray();
            }
    }

    void NewStory() {
        if (!PremiumActive) { ShowPremium(); return; }
        string file;
        using (OpenFileDialog o = new OpenFileDialog { Title = "Фото или видео (отмена — только текст)", Filter = "Фото и видео|*.jpg;*.jpeg;*.png;*.bmp;*.mp4;*.wmv" }) file = o.ShowDialog() == DialogResult.OK ? o.FileName : "";
        bool video = file.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".wmv", StringComparison.OrdinalIgnoreCase);
        byte[] clip = null; Bitmap frame = null;
        try {
            if (video) {
                if (new FileInfo(file).Length > 4000000) { Toast.Show("Видео должно быть не больше 4 МБ (это несколько секунд)."); return; }
                clip = File.ReadAllBytes(file);
            } else frame = Frame(file == "" ? null : ToImage(File.ReadAllBytes(file)));
        } catch (Exception) { Toast.Show("Не удалось открыть файл."); return; }

        using (Form box = new Form { Text = "Новая история", Font = Font, BackColor = Ui.Back, ForeColor = Ui.Ink, ClientSize = new Size(392, 676), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen }) {
            Control preview;
            bool drawing = false;
            Point last = Point.Empty;
            if (video) preview = Player(file, delegate { });
            else {
                PictureBox picture = new PictureBox { Image = frame, SizeMode = PictureBoxSizeMode.Zoom };
                picture.MouseDown += delegate(object o, MouseEventArgs e) { last = e.Location; };
                picture.MouseMove += delegate(object o, MouseEventArgs e) {
                    if (!drawing || e.Button != MouseButtons.Left) return;
                    float k = 640f / picture.Height, left = (picture.Width - 360 / k) / 2;
                    using (Graphics g = Graphics.FromImage(frame))
                    using (Pen pen = new Pen(Ui.Link, 6) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(pen, (last.X - left) * k, last.Y * k, (e.X - left) * k, e.Y * k);
                    last = e.Location; picture.Invalidate();
                };
                preview = picture;
            }
            preview.Bounds = new Rectangle(16, 12, 360, 500);
            TextBox caption = new TextBox { MaxLength = 120, Bounds = new Rectangle(16, 524, 286, 28), BackColor = Ui.Soft, ForeColor = Ui.Ink, BorderStyle = BorderStyle.FixedSingle };
            Ui.Placeholder(caption, file == "" ? "Текст истории…" : "Добавить подпись…");
            int hours = 24;
            Button time = new Button { Text = "24 ч", Bounds = new Rectangle(310, 522, 66, 30) };
            time.Click += delegate { hours = hours == 24 ? 48 : 24; time.Text = hours + " ч"; };
            Button flip = new Button { Text = "Отразить", Bounds = new Rectangle(16, 566, 116, 36), Enabled = !video };
            Button turn = new Button { Text = "Повернуть", Bounds = new Rectangle(138, 566, 116, 36), Enabled = !video };
            Button brush = new Button { Text = "Кисть", Bounds = new Rectangle(260, 566, 116, 36), Enabled = !video };
            flip.Click += delegate { frame.RotateFlip(RotateFlipType.RotateNoneFlipX); preview.Invalidate(); };
            turn.Click += delegate {
                Bitmap old = frame;
                old.RotateFlip(RotateFlipType.Rotate90FlipNone);
                frame = Frame(old); ((PictureBox)preview).Image = frame; old.Dispose();
            };
            brush.Click += delegate { drawing = !drawing; brush.BackColor = drawing ? Ui.Accent : Ui.Soft; };
            Button cancel = new Button { Text = "Отмена", Bounds = new Rectangle(16, 618, 116, 42), DialogResult = DialogResult.Cancel };
            Button ok = new Button { Text = "Опубликовать", Bounds = new Rectangle(138, 618, 238, 42), DialogResult = DialogResult.OK };
            foreach (Button b in new Button[] { time, flip, turn, brush, cancel }) Ui.Flat(b, Ui.Soft, Ui.Ink);
            Ui.Flat(ok, Ui.Accent, Color.White);
            box.Controls.AddRange(new Control[] { preview, caption, time, flip, turn, brush, cancel, ok });
            box.AcceptButton = ok; box.CancelButton = cancel;
            Fx.FadeIn(box);
            DialogResult answer = box.ShowDialog(this);
            if (video) {
                System.Windows.Controls.MediaElement shown = (System.Windows.Controls.MediaElement)((System.Windows.Forms.Integration.ElementHost)preview).Child;
                shown.Stop(); shown.Close();
            }
            if (answer != DialogResult.OK) return;
            string text = caption.Text.Trim();
            if (file == "") {
                if (text == "") { Toast.Show("Напишите текст истории."); return; }
                using (Graphics g = Graphics.FromImage(frame))
                using (Font f = new Font("Segoe UI Semibold", 20f))
                using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(text, f, Brushes.White, new RectangleF(24, 60, 312, 520), mid);
                text = "";
            }
            Dictionary<string, object> req = Req("story_post");
            req["photo"] = Convert.ToBase64String(video ? clip : Jpeg(frame));
            req["video"] = video; req["text"] = text; req["hours"] = hours;
            Call(req, delegate { Toast.Show("История опубликована."); }, delegate(int code, string error) { Toast.Show(error); });
        }
    }

    void Watch(List<StoryGroup> groups, int start) {
        using (StoryViewer viewer = new StoryViewer(this, groups, start)) { Fx.FadeIn(viewer); viewer.ShowDialog(this); }
    }

    // окно просмотра: одно на все истории, листается без переоткрытия
    class StoryViewer : Form {
        const int W = 380, H = 716, Duration = 7000;
        readonly Messenger app;
        readonly List<StoryGroup> groups;
        int group, item, ticket, likes, views, elapsed, lastTick, hover = -1;
        bool loaded, held, paused, liked, canDelete, busy;
        string failure = "", caption = "", temp = "";
        Bitmap picture;
        Control video;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 30 };

        static readonly Rectangle CloseArea = new Rectangle(W - 46, 26, 34, 34);
        static readonly Rectangle LikeArea = new Rectangle(12, 658, 112, 44);
        static readonly Rectangle DeleteArea = new Rectangle(134, 658, 112, 44);
        static readonly Rectangle NextArea = new Rectangle(256, 658, 112, 44);

        public StoryViewer(Messenger app, List<StoryGroup> groups, int start) {
            this.app = app; this.groups = groups; group = start;
            item = FirstNew(groups[start]);
            Text = "Истории"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; KeyPreview = true;
            StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(W, H);
            BackColor = Ui.ChatBack; ForeColor = Ui.Ink; Font = app.Font;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, W, H), 32)) Region = new Region(p);
            timer.Tick += delegate { Step(); };
        }

        static int FirstNew(StoryGroup g) {
            int i = g.Items.FindIndex(delegate(Dictionary<string, object> x) { return !(bool)x["seen"]; });
            return i < 0 ? 0 : i;
        }

        Dictionary<string, object> Current { get { return groups[group].Items[item]; } }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Load_(); lastTick = Environment.TickCount; timer.Start(); }

        System.Windows.Controls.MediaElement Media {
            get { return (System.Windows.Controls.MediaElement)((System.Windows.Forms.Integration.ElementHost)video).Child; }
        }

        // короткий щелчок листает, удержание ставит на паузу
        int pressed;
        void Press() {
            held = true; pressed = Environment.TickCount;
            if (video != null) Media.Pause();
        }

        void Release(int x) {
            if (!held) return;
            held = false; lastTick = Environment.TickCount;
            if (video != null && !paused) Media.Play();
            if (lastTick - pressed < 250) { if (x < W / 3) Back(); else Next(); }
        }

        void Clear() {
            if (video != null) {
                Media.Stop(); Media.Close();
                Controls.Remove(video); video.Dispose(); video = null;
            }
            if (temp != "") { try { File.Delete(temp); } catch (Exception) { } temp = ""; }
            if (picture != null) { picture.Dispose(); picture = null; }
        }

        Rectangle MediaArea { get { return new Rectangle(8, 74, W - 16, caption == "" ? 572 : 522); } }

        void Load_() {
            Clear();
            loaded = false; liked = false; canDelete = false; paused = false; held = false; busy = false;
            elapsed = 0; failure = ""; caption = S(Current, "text");
            likes = Convert.ToInt32(Current["likes"]); views = 0;
            Invalidate();
            int mine = ++ticket;
            Dictionary<string, object> story = Current;
            Dictionary<string, object> req = app.Req("story"); req["sid"] = S(story, "id");
            app.Call(req, delegate(Dictionary<string, object> a) {
                // пока грузилось, могли перелистнуть или закрыть окно
                if (mine != ticket || IsDisposed) return;
                try {
                    byte[] data = Convert.FromBase64String(S(a, "photo"));
                    likes = Convert.ToInt32(a["likes"]); views = Convert.ToInt32(a["views"]);
                    canDelete = (bool)a["canDelete"];
                    if (a.ContainsKey("video") && (bool)a["video"]) {
                        temp = Path.Combine(Path.GetTempPath(), "macans_" + Guid.NewGuid().ToString("N") + ".mp4");
                        File.WriteAllBytes(temp, data);
                        video = Player(temp, delegate { BeginInvoke((MethodInvoker)delegate {
                            if (mine != ticket) return;
                            // пока открыт вопрос или пауза, не листаем, а крутим видео заново
                            if (busy || held || paused) { Media.Position = TimeSpan.Zero; if (paused) Media.Pause(); else Media.Play(); }
                            else Next();
                        }); });
                        Media.MouseLeftButtonDown += delegate { Press(); };
                        Media.MouseLeftButtonUp += delegate { Release(PointToClient(MousePosition).X); };
                        video.Bounds = MediaArea;
                        Controls.Add(video);
                    } else using (Image image = ToImage(data)) picture = Compose(image, MediaArea.Size);
                    story["seen"] = true; loaded = true; lastTick = Environment.TickCount;
                } catch (Exception) { failure = "Не удалось показать историю"; }
                Invalidate();
            }, delegate(int code, string error) {
                if (mine != ticket || IsDisposed) return;
                failure = error; Invalidate();
            });
        }

        // фото целиком, а пустые поля заполнены его же размытой копией
        static Bitmap Compose(Image image, Size size) {
            Bitmap result = new Bitmap(size.Width, size.Height);
            using (Graphics g = Graphics.FromImage(result)) {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (Bitmap tiny = new Bitmap(image, 9, 16))
                using (ImageAttributes edges = new ImageAttributes()) {
                    edges.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(tiny, new Rectangle(0, 0, size.Width, size.Height), 0, 0, tiny.Width, tiny.Height, GraphicsUnit.Pixel, edges);
                }
                using (Brush shade = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillRectangle(shade, 0, 0, size.Width, size.Height);
                float k = Math.Min((float)size.Width / image.Width, (float)size.Height / image.Height);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(image, (size.Width - image.Width * k) / 2, (size.Height - image.Height * k) / 2, image.Width * k, image.Height * k);
            }
            return result;
        }

        void Step() {
            int now = Environment.TickCount, passed = now - lastTick;
            lastTick = now;
            if (!loaded || held || paused || busy) return;
            if (video != null) {
                System.Windows.Controls.MediaElement media = Media;
                if (media.NaturalDuration.HasTimeSpan)
                    elapsed = (int)(Duration * media.Position.TotalMilliseconds / Math.Max(1, media.NaturalDuration.TimeSpan.TotalMilliseconds));
            } else {
                elapsed += passed;
                if (elapsed >= Duration) { Next(); return; }
            }
            Invalidate(new Rectangle(0, 0, W, 24));
        }

        void Next() {
            if (item + 1 < groups[group].Items.Count) item++;
            else if (group + 1 < groups.Count) { group++; item = FirstNew(groups[group]); }
            else { Close(); return; }
            Load_();
        }

        void Back() {
            if (item > 0) item--;
            else if (group > 0) { group--; item = groups[group].Items.Count - 1; }
            Load_();
        }

        void Like() {
            if (!loaded) return;
            int mine = ticket, before = likes;
            Dictionary<string, object> story = Current;
            Dictionary<string, object> req = app.Req("story_like"); req["sid"] = S(story, "id");
            app.Call(req, delegate(Dictionary<string, object> a) {
                int count = Convert.ToInt32(a["likes"]);
                story["likes"] = count;
                if (mine != ticket || IsDisposed) return;
                liked = count > before; likes = count; Invalidate();
            }, delegate { });
        }

        void Delete() {
            if (!loaded || !canDelete || busy) return;
            busy = true;
            // запоминаем историю до вопроса
            int mine = ticket;
            StoryGroup owner = groups[group];
            Dictionary<string, object> story = Current;
            if (video != null) Media.Pause();
            bool sure = MessageBox.Show(this, "Удалить эту историю?", "Истории", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            lastTick = Environment.TickCount;
            if (mine != ticket) return;
            if (!sure) { busy = false; if (video != null && !paused) Media.Play(); return; }
            Dictionary<string, object> req = app.Req("story_del"); req["sid"] = S(story, "id");
            app.Call(req, delegate {
                if (mine != ticket || IsDisposed) return;
                owner.Items.Remove(story);
                if (owner.Items.Count == 0) { groups.Remove(owner); item = 0; }
                if (group >= groups.Count) { Close(); return; }
                if (item >= groups[group].Items.Count) {
                    if (group + 1 >= groups.Count) { Close(); return; }
                    group++; item = 0;
                }
                Load_();
            }, delegate(int code, string error) {
                if (IsDisposed) return;
                busy = false; Toast.Show(error);
            });
        }

        int ButtonAt(Point p) {
            if (CloseArea.Contains(p)) return 0;
            if (LikeArea.Contains(p)) return 1;
            if (canDelete && DeleteArea.Contains(p)) return 2;
            if (NextArea.Contains(p)) return 3;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            int now = ButtonAt(e.Location);
            if (now == hover) return;
            hover = now; Cursor = now < 0 ? Cursors.Default : Cursors.Hand; Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && MediaArea.Contains(e.Location)) Press();
        }

        protected override void OnMouseUp(MouseEventArgs e) {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (held) { Release(e.X); return; }
            int button = ButtonAt(e.Location);
            if (button == 0) Close();
            else if (button == 1) Like();
            else if (button == 2) Delete();
            else if (button == 3) Next();
        }

        // стрелки и пробел, Esc закрывает
        protected override bool ProcessCmdKey(ref Message msg, Keys key) {
            if (key == Keys.Escape) { Close(); return true; }
            if (key == Keys.Right) { Next(); return true; }
            if (key == Keys.Left) { Back(); return true; }
            if (key == Keys.Space) {
                paused = !paused;
                if (video != null) { if (paused) Media.Pause(); else Media.Play(); }
                return true;
            }
            return base.ProcessCmdKey(ref msg, key);
        }

        protected override void OnFormClosed(FormClosedEventArgs e) {
            ticket++; timer.Stop(); timer.Dispose(); Clear();
            base.OnFormClosed(e);
        }

        protected override void OnPaint(PaintEventArgs e) {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            StoryGroup owner = groups.Count > group ? groups[group] : null;
            if (owner == null || item >= owner.Items.Count) return;

            // полоски: по одной на каждую историю автора
            int count = owner.Items.Count;
            float step = (W - 24f) / count, gap = count > 1 ? 4 : 0;
            for (int i = 0; i < count; i++) {
                float x = 12 + i * step, width = step - gap;
                float done = i < item ? 1 : i > item ? 0 : Math.Min(1f, (float)elapsed / Duration);
                using (Brush back = new SolidBrush(Color.FromArgb(55, 255, 255, 255))) g.FillRectangle(back, x, 12, width, 3);
                if (done > 0) using (Brush fill = new SolidBrush(Ui.Link)) g.FillRectangle(fill, x, 12, width * done, 3);
            }

            Ui.Avatar(g, owner.Who, new Rectangle(12, 24, 40, 40));
            using (Font f = new Font("Segoe UI Semibold", 11f)) StoryArt.Write(g, owner.Who.Title, f, Ui.Ink, new Rectangle(62, 24, 190, 22), StringAlignment.Near);
            using (Font f = new Font("Segoe UI", 8.5f)) {
                StoryArt.Write(g, "осталось " + S(Current, "left") + " ч", f, Ui.Muted, new Rectangle(62, 46, 130, 18), StringAlignment.Near);
                if (loaded) {
                    StoryArt.Eye(g, new Rectangle(266, 37, 18, 12), Ui.Muted);
                    StoryArt.Write(g, views.ToString(), f, Ui.Muted, new Rectangle(288, 34, 40, 18), StringAlignment.Near);
                }
            }
            if (hover == 0) using (Brush b = new SolidBrush(Ui.Soft)) g.FillEllipse(b, CloseArea);
            using (Pen pen = new Pen(Ui.Ink, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                g.DrawLine(pen, CloseArea.X + 11, CloseArea.Y + 11, CloseArea.Right - 11, CloseArea.Bottom - 11);
                g.DrawLine(pen, CloseArea.Right - 11, CloseArea.Y + 11, CloseArea.X + 11, CloseArea.Bottom - 11);
            }

            Rectangle media = MediaArea;
            using (GraphicsPath card = Ui.Round(media, 32)) {
                if (picture != null)
                    using (TextureBrush t = new TextureBrush(picture, WrapMode.Clamp)) { t.TranslateTransform(media.X, media.Y); g.FillPath(t, card); }
                else using (Brush b = new SolidBrush(Ui.Back)) g.FillPath(b, card);
            }
            if (!loaded)
                using (Font f = new Font("Segoe UI", 11f)) StoryArt.Write(g, failure == "" ? "Загрузка…" : failure, f, Ui.Muted, new Rectangle(32, media.Y + media.Height / 2 - 30, W - 64, 60), StringAlignment.Center);

            if (caption != "") {
                Rectangle box = new Rectangle(8, 602, W - 16, 46);
                using (GraphicsPath p = Ui.Round(box, 20))
                using (Brush b = new SolidBrush(Ui.Back)) g.FillPath(b, p);
                using (Font f = new Font("Segoe UI", 10f)) StoryArt.Write(g, caption, f, Ui.Ink, new Rectangle(box.X + 10, box.Y + 4, box.Width - 20, 38), StringAlignment.Center);
            }

            Pill(g, LikeArea, hover == 1, liked ? Color.FromArgb(150, 45, 72) : Ui.Soft);
            StoryArt.Heart(g, new Rectangle(LikeArea.X + 30, LikeArea.Y + 13, 20, 18), liked ? Color.FromArgb(255, 108, 138) : Ui.Ink, liked);
            using (Font f = new Font("Segoe UI Semibold", 11f)) {
                StoryArt.Write(g, likes.ToString(), f, Ui.Ink, new Rectangle(LikeArea.X + 58, LikeArea.Y + 11, 50, 24), StringAlignment.Near);
                if (canDelete) {
                    Pill(g, DeleteArea, hover == 2, Ui.Soft);
                    StoryArt.Write(g, "Удалить", f, Color.FromArgb(255, 128, 128), new Rectangle(DeleteArea.X, DeleteArea.Y + 11, DeleteArea.Width, 24), StringAlignment.Center);
                }
                Pill(g, NextArea, hover == 3, Ui.Accent);
                StoryArt.Write(g, "Дальше ›", f, Color.White, new Rectangle(NextArea.X, NextArea.Y + 11, NextArea.Width, 24), StringAlignment.Center);
            }
        }

        static void Pill(Graphics g, Rectangle r, bool over, Color color) {
            using (GraphicsPath p = Ui.Round(r, r.Height - 2))
            using (Brush b = new SolidBrush(over ? ControlPaint.Light(color, 0.25f) : color)) g.FillPath(b, p);
        }
    }
}

class StoryGroup {
    public string User;
    public Chat Who;
    public List<Dictionary<string, object>> Items = new List<Dictionary<string, object>>();
    public bool Seen { get { return Items.TrueForAll(delegate(Dictionary<string, object> x) { return (bool)x["seen"]; }); } }
}

// значки рисуются сами: эмодзи в старых окнах превращаются в квадратики
static class StoryArt {
    public static void Write(Graphics g, string s, Font f, Color color, Rectangle r, StringAlignment align) {
        using (Brush b = new SolidBrush(color))
        using (StringFormat fmt = new StringFormat { Alignment = align, Trimming = StringTrimming.EllipsisCharacter })
            g.DrawString(s, f, b, r, fmt);
    }

    public static void Eye(Graphics g, Rectangle r, Color color) {
        using (Pen pen = new Pen(color, 1.5f))
        using (Brush b = new SolidBrush(color)) {
            float mid = r.Y + r.Height / 2f;
            g.DrawBezier(pen, r.X, mid, r.X + r.Width * 0.3f, r.Y - 2, r.X + r.Width * 0.7f, r.Y - 2, r.Right, mid);
            g.DrawBezier(pen, r.X, mid, r.X + r.Width * 0.3f, r.Bottom + 2, r.X + r.Width * 0.7f, r.Bottom + 2, r.Right, mid);
            g.FillEllipse(b, r.X + r.Width / 2f - 3, mid - 3, 6, 6);
        }
    }

    public static void Heart(Graphics g, Rectangle r, Color color, bool filled) {
        float x = r.X, y = r.Y, w = r.Width, h = r.Height;
        using (GraphicsPath p = new GraphicsPath()) {
            p.AddBezier(x + w / 2, y + h * 0.25f, x + w * 0.35f, y - h * 0.1f, x, y, x, y + h * 0.35f);
            p.AddBezier(x, y + h * 0.35f, x, y + h * 0.6f, x + w * 0.3f, y + h * 0.75f, x + w / 2, y + h);
            p.AddBezier(x + w / 2, y + h, x + w * 0.7f, y + h * 0.75f, x + w, y + h * 0.6f, x + w, y + h * 0.35f);
            p.AddBezier(x + w, y + h * 0.35f, x + w, y, x + w * 0.65f, y - h * 0.1f, x + w / 2, y + h * 0.25f);
            p.CloseFigure();
            if (filled) using (Brush b = new SolidBrush(color)) g.FillPath(b, p);
            else using (Pen pen = new Pen(color, 1.8f)) g.DrawPath(pen, p);
        }
    }

    // кольцо вокруг аватарки: цветное у новых историй, серое у просмотренных
    public static void Ring(Graphics g, Chat who, Rectangle r, bool fresh) {
        if (fresh)
            using (LinearGradientBrush b = new LinearGradientBrush(Rectangle.Inflate(r, 2, 2), Color.FromArgb(255, 170, 130), Color.FromArgb(170, 70, 140), 45f))
            using (Pen pen = new Pen(b, 3)) g.DrawEllipse(pen, r);
        else using (Pen pen = new Pen(Color.FromArgb(78, 70, 150), 2)) g.DrawEllipse(pen, r);
        Ui.Avatar(g, who, Rectangle.Inflate(r, -5, -5));
    }
}

// меню историй: своя история сверху, ниже новые и просмотренные
class StoryList : Form {
    public int Chosen = -1;
    public bool Create;
    const int W = 380;

    public StoryList(List<StoryGroup> groups, bool premium, Chat me) {
        Text = "Истории"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; KeyPreview = true;
        StartPosition = FormStartPosition.CenterParent; BackColor = Ui.Back; ForeColor = Ui.Ink;
        Font = new Font("Segoe UI", 10.5f);
        ClientSize = new Size(W, 600);
        using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, W, 600), 32)) Region = new Region(p);
        KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

        Pane top = new Pane { Bounds = new Rectangle(0, 0, W, 64) };
        top.Paint += delegate(object o, PaintEventArgs e) {
            using (Font f = new Font("Segoe UI Semibold", 17f)) StoryArt.Write(e.Graphics, "Истории", f, Ui.Ink, new Rectangle(20, 16, 240, 36), StringAlignment.Near);
        };
        Point from = Point.Empty;
        top.MouseDown += delegate(object o, MouseEventArgs e) { from = e.Location; };
        top.MouseMove += delegate(object o, MouseEventArgs e) {
            if (e.Button == MouseButtons.Left) Location = new Point(Left + e.X - from.X, Top + e.Y - from.Y);
        };
        Button close = new Button { Text = "×", Font = new Font("Segoe UI", 15f), Bounds = new Rectangle(W - 52, 14, 36, 36) };
        Ui.Flat(close, Ui.Back, Ui.Muted); close.Click += delegate { Close(); };
        top.Controls.Add(close);

        FlowLayoutPanel body = new FlowLayoutPanel { Bounds = new Rectangle(0, 64, W, 524), FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        Controls.Add(top); Controls.Add(body);

        Card(body, me, "Новая история", premium ? "Фото, видео или текст" : "Нужен macans premium", -1, false, true, delegate { Create = true; Close(); });
        if (groups.Count == 0) Title(body, "Пока никто ничего не опубликовал");
        bool newTitle = false, seenTitle = false;
        for (int i = 0; i < groups.Count; i++) {
            int index = i;
            StoryGroup g = groups[i];
            if (!g.Seen && !newTitle) { Title(body, "Новые"); newTitle = true; }
            if (g.Seen && !seenTitle) { Title(body, "Просмотренные"); seenTitle = true; }
            int hearts = 0;
            foreach (Dictionary<string, object> x in g.Items) hearts += Convert.ToInt32(x["likes"]);
            string sub = "@" + Convert.ToString(g.Items[0]["user"]) + " · ещё " + Convert.ToString(g.Items[g.Items.Count - 1]["left"]) + " ч"
                + (g.Items.Count > 1 ? " · историй: " + g.Items.Count : "");
            Card(body, g.Who, g.Who.Title, sub, hearts, !g.Seen, false, delegate { Chosen = index; Close(); });
        }
    }

    static void Title(Control body, string text) {
        Pane p = new Pane { Size = new Size(W - 24, 34), Margin = new Padding(0) };
        p.Paint += delegate(object o, PaintEventArgs e) {
            using (Font f = new Font("Segoe UI Semibold", 9.5f)) StoryArt.Write(e.Graphics, text, f, Ui.Muted, new Rectangle(20, 10, p.Width - 24, 22), StringAlignment.Near);
        };
        body.Controls.Add(p);
    }

    static void Card(Control body, Chat who, string title, string sub, int hearts, bool fresh, bool add, Action click) {
        Pane p = new Pane { Size = new Size(W - 24, 72), Margin = new Padding(0, 0, 0, 6), Cursor = Cursors.Hand };
        bool over = false;
        p.Paint += delegate(object o, PaintEventArgs e) {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle area = new Rectangle(12, 0, p.Width - 13, 70);
            using (GraphicsPath card = Ui.Round(area, 28))
            using (Brush b = new SolidBrush(over ? Color.FromArgb(55, 49, 120) : Ui.Soft)) g.FillPath(b, card);
            Rectangle face = new Rectangle(22, 9, 52, 52);
            StoryArt.Ring(g, who, face, fresh);
            if (add) {
                Rectangle plus = new Rectangle(56, 43, 22, 22);
                using (Brush b = new SolidBrush(Ui.Accent)) g.FillEllipse(b, plus);
                using (Pen pen = new Pen(Color.White, 2)) {
                    g.DrawLine(pen, plus.X + 6, plus.Y + 11, plus.Right - 6, plus.Y + 11);
                    g.DrawLine(pen, plus.X + 11, plus.Y + 6, plus.X + 11, plus.Bottom - 6);
                }
            }
            using (Font f = new Font("Segoe UI Semibold", 11f)) StoryArt.Write(g, title, f, Ui.Ink, new Rectangle(88, 14, p.Width - 160, 24), StringAlignment.Near);
            using (Font f = new Font("Segoe UI", 8.5f)) StoryArt.Write(g, sub, f, add ? Ui.Link : Ui.Muted, new Rectangle(88, 40, p.Width - 150, 20), StringAlignment.Near);
            if (hearts >= 0) {
                StoryArt.Heart(g, new Rectangle(p.Width - 56, 28, 16, 14), Color.FromArgb(255, 108, 138), true);
                using (Font f = new Font("Segoe UI", 9.5f)) StoryArt.Write(g, hearts.ToString(), f, Ui.Ink, new Rectangle(p.Width - 36, 25, 34, 22), StringAlignment.Near);
            }
        };
        p.MouseEnter += delegate { over = true; p.Invalidate(); };
        p.MouseLeave += delegate { over = false; p.Invalidate(); };
        p.Click += delegate { click(); };
        body.Controls.Add(p);
    }
}
