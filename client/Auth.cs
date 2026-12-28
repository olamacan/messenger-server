using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Окно входа и регистрации по @username и паролю
class AuthForm : Form {
    readonly TextBox name = new TextBox(), user = new TextBox(), pass = new TextBox(), again = new TextBox();
    readonly Label title = new Label(), hint = new Label(), error = new Label();
    readonly Button go = new Button();
    readonly LinkLabel swap = new LinkLabel();
    readonly Panel nameRow, userRow, passRow, againRow;
    readonly string localUser;
    bool signUp;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int dark = 1;
        try { DwmSetWindowAttribute(Handle, 20, ref dark, 4); }
        catch (DllNotFoundException) { }
    }

    public AuthForm(string oldName, string oldUser) {
        localUser = oldUser;
        Text = "macans"; Icon = AppIcon.Load(32);
        Font = new Font("Segoe UI", 10.5f);
        BackColor = Ui.Back; ForeColor = Ui.Ink;
        ClientSize = new Size(400, 650);
        Button qr = new Button { Text = "Войти по QR с телефона", Bounds = new Rectangle(40, 604, 320, 36) };
        Ui.Flat(qr, Ui.Soft, Ui.Ink);
        qr.Click += delegate {
            using (QrForm form = new QrForm()) {
                Fx.FadeIn(form);
                if (form.ShowDialog(this) != DialogResult.OK) return;
                try {
                    var a = form.Account;
                    Messenger.SaveAccount(localUser, Get(a, "user"), Get(a, "token"), Get(a, "name"), Get(a, "about"), Get(a, "city"), Get(a, "photo"));
                    DialogResult = DialogResult.OK;
                } catch (Exception ex) { error.Text = ex.Message; }
            }
        };
        Controls.Add(qr);
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;

        PictureBox logo = new PictureBox { Bounds = new Rectangle(152, 36, 96, 96), SizeMode = PictureBoxSizeMode.Zoom, Image = AppIcon.Load(96).ToBitmap() };
        Controls.Add(logo);
        Put(title, 148, 40); title.Font = new Font("Segoe UI Semibold", 17f);
        Put(hint, 190, 44); hint.ForeColor = Ui.Muted;

        nameRow = Row(name, "Имя", 248, 30);
        userRow = Row(user, "@username", 300, 21);
        passRow = Row(pass, "Пароль", 352, 64);
        againRow = Row(again, "Повторите пароль", 404, 64);
        pass.UseSystemPasswordChar = again.UseSystemPasswordChar = true;

        Ui.Flat(go, Ui.Accent, Color.White);
        go.Font = new Font("Segoe UI Semibold", 11f);
        go.Click += delegate { Submit(); };
        Controls.Add(go);
        AcceptButton = go;

        Put(swap, 0, 26); swap.LinkColor = swap.ActiveLinkColor = Ui.Link; swap.LinkBehavior = LinkBehavior.HoverUnderline;
        swap.LinkClicked += delegate { signUp = !signUp; Arrange(); };
        Put(error, 0, 60); error.ForeColor = Color.FromArgb(255, 130, 120);

        // у кого уже есть аккаунт без пароля, тот начинает с регистрации
        signUp = oldUser != "";
        if (signUp) { name.Text = oldName; user.Text = "@" + oldUser; }
        Arrange();
    }

    void Put(Label label, int top, int height) {
        label.Bounds = new Rectangle(30, top, 340, height);
        label.TextAlign = ContentAlignment.MiddleCenter;
        Controls.Add(label);
    }

    Panel Row(TextBox box, string placeholder, int top, int max) {
        box.MaxLength = max;
        Ui.Placeholder(box, placeholder);
        Panel p = Ui.Pill(box);
        p.Dock = DockStyle.None; p.Bounds = new Rectangle(40, top, 320, 40);
        Controls.Add(p);
        return p;
    }

    void Arrange() {
        title.Text = signUp ? "Регистрация" : "Вход в macans";
        hint.Text = !signUp ? "Введите ваш @username и пароль" : localUser != "" ? "Придумайте пароль для своего аккаунта" : "Придумайте @username и пароль";
        go.Text = signUp ? "Зарегистрироваться" : "Войти";
        swap.Text = signUp ? "Уже есть аккаунт? Войти" : "Нет аккаунта? Регистрация";
        nameRow.Visible = againRow.Visible = signUp;
        int top = signUp ? 248 : 260;
        if (signUp) { nameRow.Top = top; top += 52; }
        userRow.Top = top; top += 52;
        passRow.Top = top; top += 52;
        if (signUp) { againRow.Top = top; top += 52; }
        go.Bounds = new Rectangle(40, top + 8, 320, 44);
        using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, 320, 44), 20)) go.Region = new Region(p);
        swap.Top = top + 62; error.Top = top + 90;
        error.Text = "";
    }

    void Submit() {
        string u = user.Text.Trim().TrimStart('@'), n = name.Text.Trim(), password = pass.Text;
        if (!Regex.IsMatch(u, "^[A-Za-z0-9_]{3,20}$")) { error.Text = "@username: 3–20 латинских букв, цифр или _"; return; }
        if (password.Length < 6) { error.Text = "Пароль: минимум 6 символов"; return; }
        if (signUp && n == "") { error.Text = "Введите имя"; return; }
        if (signUp && password != again.Text) { error.Text = "Пароли не совпадают"; return; }

        // свой прежний токен берём только для прежнего @username, чтобы не потерять Mac и подарки
        bool same = string.Equals(u, localUser, StringComparison.OrdinalIgnoreCase);
        string token = same ? Messenger.SavedToken() : "";
        if (signUp && token == "") token = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

        Dictionary<string, object> req = new Dictionary<string, object>();
        req["action"] = signUp ? "register" : "login";
        req["user"] = u; req["password"] = password;
        if (signUp) req["token"] = token;

        bool registering = signUp;
        go.Enabled = swap.Enabled = false; go.Text = "Подключение…"; error.Text = "";
        ThreadPool.QueueUserWorkItem(delegate {
            Dictionary<string, object> answer = null;
            string problem = "Нет связи с сервером, попробуйте ещё раз";
            JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 10000000 };
            try {
                using (WebClient web = new WebClient()) {
                    web.Encoding = Encoding.UTF8;
                    web.Headers[HttpRequestHeader.ContentType] = "application/json";
                    answer = json.Deserialize<Dictionary<string, object>>(web.UploadString(Config.Server, json.Serialize(req)));
                }
            } catch (WebException ex) {
                HttpWebResponse r = ex.Response as HttpWebResponse;
                if (r != null) {
                    try {
                        Dictionary<string, object> body = json.Deserialize<Dictionary<string, object>>(new StreamReader(r.GetResponseStream(), Encoding.UTF8).ReadToEnd());
                        problem = Convert.ToString(body["error"]);
                    } catch (Exception) { problem = "Ошибка сервера " + (int)r.StatusCode; }
                }
            } catch (Exception ex) { problem = ex.Message; }
            try {
                BeginInvoke((MethodInvoker)delegate {
                    go.Enabled = swap.Enabled = true;
                    go.Text = registering ? "Зарегистрироваться" : "Войти";
                    if (answer == null) { error.Text = problem; return; }
                    try {
                        if (registering) Messenger.SaveAccount(localUser, u, token, n, null, null, null);
                        else Messenger.SaveAccount(localUser, u, Get(answer, "token"), Get(answer, "name") == "" ? u : Get(answer, "name"),
                            Get(answer, "about"), Get(answer, "city"), Get(answer, "photo"));
                        DialogResult = DialogResult.OK;
                    } catch (Exception ex) { error.Text = ex.Message; }
                });
            } catch (InvalidOperationException) { }
        });
    }

    static string Get(Dictionary<string, object> map, string key) {
        return map.ContainsKey(key) ? Convert.ToString(map[key]) : "";
    }
}

// Окошко создания и смены пароля
class PasswordForm : Form {
    readonly TextBox old = new TextBox(), pass = new TextBox(), again = new TextBox();
    readonly Label error = new Label();
    public string Old { get { return old.Text; } }
    public string New { get { return pass.Text; } }

    public PasswordForm(bool change) {
        Text = change ? "Сменить пароль" : "Создать пароль";
        Font = new Font("Segoe UI", 10.5f);
        BackColor = Ui.Back; ForeColor = Ui.Ink;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;

        int top = 20;
        if (change) Row(old, "Текущий пароль", ref top);
        Row(pass, "Новый пароль (от 6 символов)", ref top);
        Row(again, "Повторите пароль", ref top);

        Button ok = new Button { Text = "Сохранить", Bounds = new Rectangle(20, top + 4, 320, 40) };
        Ui.Flat(ok, Ui.Accent, Color.White);
        ok.Click += delegate {
            if (change && old.Text == "") error.Text = "Введите текущий пароль";
            else if (pass.Text.Length < 6) error.Text = "Пароль: минимум 6 символов";
            else if (pass.Text != again.Text) error.Text = "Пароли не совпадают";
            else DialogResult = DialogResult.OK;
        };
        error.Bounds = new Rectangle(20, top + 50, 320, 30);
        error.TextAlign = ContentAlignment.MiddleCenter; error.ForeColor = Color.FromArgb(255, 130, 120);
        Controls.Add(ok); Controls.Add(error);
        AcceptButton = ok;
        ClientSize = new Size(360, top + 90);
    }

    void Row(TextBox box, string placeholder, ref int top) {
        box.MaxLength = 64; box.UseSystemPasswordChar = true;
        Ui.Placeholder(box, placeholder);
        Panel p = Ui.Pill(box);
        p.Dock = DockStyle.None; p.Bounds = new Rectangle(20, top, 320, 40);
        Controls.Add(p);
        top += 52;
    }
}

partial class Messenger {
    static string DataFile(string file) { return Path.Combine(Path.GetDirectoryName(ProfilePath), file); }
    static string AuthPath { get { return DataFile("auth.txt"); } }

    public static string SavedToken() {
        return File.Exists(DataFile("token.txt")) ? File.ReadAllText(DataFile("token.txt")).Trim() : "";
    }

    // about == null при регистрации: фото и «о себе» остаются те, что уже были на этом компьютере
    public static void SaveAccount(string oldUser, string user, string token, string name, string about, string city, string packed) {
        Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath));
        bool same = string.Equals(oldUser, user, StringComparison.OrdinalIgnoreCase);
        // у каждого аккаунта своя история чатов
        if (!same) {
            if (oldUser != "") MoveFile("history.json", "history_" + oldUser.ToLower() + ".json");
            MoveFile("history_" + user.ToLower() + ".json", "history.json");
            File.Delete(PhotoPath); File.Delete(BannerPath);
        }
        if (about == null) {
            about = ""; city = "";
            if (same && File.Exists(ProfilePath)) {
                string[] l = File.ReadAllLines(ProfilePath);
                if (l.Length > 2) about = l[2];
                if (l.Length > 3) city = l[3];
            }
        } else if (packed != "") {
            byte[] photo, banner;
            Unpack(Convert.FromBase64String(packed), out photo, out banner);
            if (photo != null) File.WriteAllBytes(PhotoPath, photo);
            if (banner != null) File.WriteAllBytes(BannerPath, banner);
        }
        File.WriteAllText(DataFile("token.txt"), token);
        File.WriteAllLines(ProfilePath, new string[] { name, user, about, city });
        File.WriteAllText(AuthPath, "1");
    }

    static void MoveFile(string from, string to) {
        if (!File.Exists(DataFile(from))) return;
        File.Delete(DataFile(to));
        File.Move(DataFile(from), DataFile(to));
    }

    void SetPassword() {
        bool has = File.Exists(AuthPath);
        using (PasswordForm form = new PasswordForm(has)) {
            Fx.FadeIn(form);
            if (form.ShowDialog(this) != DialogResult.OK) return;
            Dictionary<string, object> req = Req("password");
            req["old"] = form.Old; req["password"] = form.New;
            profile.Password.Enabled = false;
            Call(req, delegate {
                profile.Password.Enabled = true;
                File.WriteAllText(AuthPath, "1");
                profile.Password.Text = "Сменить пароль";
                Toast.Show("Пароль сохранён. Теперь можно входить по @" + myUser + " и паролю.");
            }, delegate(int code, string error) {
                profile.Password.Enabled = true;
                Toast.Show(code == 401 ? "Нет связи с сервером, попробуйте чуть позже." : error);
            });
        }
    }

    void Logout() {
        if (!File.Exists(AuthPath)) { Toast.Show("Сначала создайте пароль в профиле, иначе вы не сможете войти обратно."); return; }
        if (!Confirm("Выйти из аккаунта @" + myUser + "? Чтобы войти снова, нужен пароль.")) return;
        timer.Stop();
        SaveHistory(); canSave = false;
        MoveFile("history.json", "history_" + myUser.ToLower() + ".json");
        File.Delete(AuthPath); File.Delete(DataFile("token.txt")); File.Delete(ProfilePath);
        File.Delete(PhotoPath); File.Delete(BannerPath);
        Application.Restart();
        Environment.Exit(0);
    }
}
