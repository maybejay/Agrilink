using System.Globalization;
using System.Windows.Forms;
namespace AgriLink;

static class Program {
    [STAThread] static void Main() {
        ApplicationConfiguration.Initialize(); Db.Init();
        while (true) {
            var v = Ui.Ask("AgriLink Login", "Username", "Password*"); if (v == null) return;
            var role = Db.Login(v[0], v[1]);
            if (role == null) { Ui.Error("Invalid username or password."); continue; }
            var main = new MainForm(v[0], role); Application.Run(main);
            if (!main.LoggedOut) return;
        }
    }
}
static class Ui {
    // Modal dialog for login and simple data entry. Labels ending in * are masked.
    // Returns the trimmed values, or null when the user cancels. All fields are required.
    public static string[] Ask(string title, params string[] labels) {
        using var f = new Form {
            Text = title, StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, BackColor = Theme.Surface, Font = Theme.Body,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        var body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(24, 20, 24, 20) };
        body.Controls.Add(new Label { Text = title, Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 0, 0, 14) });
        var boxes = new TextBox[labels.Length];
        for (int i = 0; i < labels.Length; i++) {
            body.Controls.Add(new Label { Text = labels[i].TrimEnd('*'), ForeColor = Theme.TextMuted, AutoSize = true, Margin = new Padding(0, 6, 0, 4) });
            boxes[i] = Theme.Input(360);
            boxes[i].UseSystemPasswordChar = labels[i].EndsWith('*');
            body.Controls.Add(boxes[i]);
        }
        var error = new Label { ForeColor = Theme.Danger, AutoSize = true, Visible = false, Margin = new Padding(0, 10, 0, 0) };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, WrapContents = false, Margin = new Padding(0, 16, 0, 0) };
        var ok = Theme.Btn("OK", BtnKind.Primary);
        var cancel = Theme.Btn("Cancel");
        buttons.Controls.Add(ok); buttons.Controls.Add(cancel);
        body.Controls.Add(error); body.Controls.Add(buttons);
        f.Controls.Add(body);

        string[] result = null;
        ok.Click += (s, e) => {
            if (boxes.All(b => b.Text.Trim() != "")) {
                result = boxes.Select(b => b.Text.Trim()).ToArray();
                f.DialogResult = DialogResult.OK;
            } else {
                error.Text = "All fields are required.";
                error.Visible = true;
            }
        };
        cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
        f.AcceptButton = ok; f.CancelButton = cancel;
        return f.ShowDialog() == DialogResult.OK ? result : null;
    }
    public static void Error(string text) => MessageBox.Show(text, "AgriLink", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    public static int Positive(string s) => int.TryParse(s, out var n) && n > 0 ? n : throw new ArgumentException("Enter a positive whole number.");
    public static string Date(string s, string fmt = "yyyy-MM-dd") => DateTime.TryParseExact(s, fmt, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? s : throw new ArgumentException("Use the format " + fmt);
}
