using System.Drawing;
using System.Windows.Forms;
namespace AgriLink;

// Design system for AgriLink. One palette, one type scale, one set of control factories.
// Every screen takes its colors, fonts and control styles from here so the app stays consistent.
enum BtnKind { Primary, Secondary, Danger }

static class Theme {
    // Palette: one brand green, neutral surfaces, and semantic colors used only to show status.
    public static readonly Color Primary = Color.FromArgb(46, 125, 91);
    public static readonly Color PrimaryDark = Color.FromArgb(33, 98, 71);
    public static readonly Color PrimarySoft = Color.FromArgb(231, 244, 237);
    public static readonly Color Sidebar = Color.FromArgb(24, 36, 30);
    public static readonly Color SidebarHover = Color.FromArgb(38, 56, 47);
    public static readonly Color SidebarText = Color.FromArgb(190, 206, 197);
    public static readonly Color SidebarCaption = Color.FromArgb(111, 137, 124);
    public static readonly Color Canvas = Color.FromArgb(243, 246, 244);
    public static readonly Color Surface = Color.White;
    public static readonly Color SurfaceMuted = Color.FromArgb(248, 250, 249);
    public static readonly Color Border = Color.FromArgb(221, 228, 224);
    public static readonly Color Text = Color.FromArgb(30, 41, 35);
    public static readonly Color TextMuted = Color.FromArgb(105, 118, 111);
    public static readonly Color Danger = Color.FromArgb(180, 45, 45);
    public static readonly Color DangerSoft = Color.FromArgb(252, 236, 236);
    public static readonly Color Warning = Color.FromArgb(150, 98, 8);
    public static readonly Color WarningSoft = Color.FromArgb(253, 243, 221);
    public static readonly Color Info = Color.FromArgb(37, 88, 150);
    public static readonly Color InfoSoft = Color.FromArgb(232, 240, 251);
    public static readonly Color Neutral = Color.FromArgb(78, 90, 84);
    public static readonly Color NeutralSoft = Color.FromArgb(237, 241, 239);

    // Type scale. Segoe UI ships with Windows 10 and later, so nothing needs installing.
    public static readonly Font Body = new("Segoe UI", 9.5f);
    public static readonly Font Semibold = new("Segoe UI Semibold", 9.5f);
    public static readonly Font Small = new("Segoe UI", 8.5f);
    public static readonly Font Caption = new("Segoe UI Semibold", 7.5f);
    public static readonly Font Title = new("Segoe UI Semibold", 15f);
    public static readonly Font Display = new("Segoe UI Semibold", 20f);

    public static Button Btn(string text, BtnKind kind = BtnKind.Secondary) {
        var b = new Button {
            Text = text, FlatStyle = FlatStyle.Flat, Font = Body, Cursor = Cursors.Hand,
            AutoSize = true, Padding = new Padding(10, 2, 10, 2), Margin = new Padding(0, 0, 8, 8),
            UseVisualStyleBackColor = false
        };
        b.FlatAppearance.BorderSize = 1;
        switch (kind) {
            case BtnKind.Primary:
                b.BackColor = Primary; b.ForeColor = Color.White; b.FlatAppearance.BorderColor = Primary;
                b.FlatAppearance.MouseOverBackColor = PrimaryDark; b.FlatAppearance.MouseDownBackColor = PrimaryDark;
                break;
            case BtnKind.Danger:
                b.BackColor = Surface; b.ForeColor = Danger; b.FlatAppearance.BorderColor = Color.FromArgb(230, 190, 190);
                b.FlatAppearance.MouseOverBackColor = DangerSoft; b.FlatAppearance.MouseDownBackColor = DangerSoft;
                break;
            default:
                b.BackColor = Surface; b.ForeColor = Text; b.FlatAppearance.BorderColor = Border;
                b.FlatAppearance.MouseOverBackColor = SurfaceMuted; b.FlatAppearance.MouseDownBackColor = SurfaceMuted;
                break;
        }
        return b;
    }

    public static TextBox Input(int width) =>
        new TextBox { Width = width, Font = Body, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, 8, 8) };

    // A white surface with a hairline border. Padding of 1 keeps children inside the border.
    public static Panel Card() {
        var p = new Panel { BackColor = Surface, Padding = new Padding(1) };
        p.Paint += (s, e) => {
            using var pen = new Pen(Border);
            e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
        };
        return p;
    }

    public static Label Notice(string text) => new Label {
        Text = text, Dock = DockStyle.Fill, AutoSize = true, Font = Body,
        BackColor = WarningSoft, ForeColor = Warning, Padding = new Padding(12, 8, 12, 8),
        Margin = new Padding(0, 0, 0, 12)
    };

    public static void StyleGrid(DataGridView g) {
        g.BackgroundColor = Surface;
        g.BorderStyle = BorderStyle.None;
        g.GridColor = Border;
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersHeight = 40;
        g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle {
            BackColor = SurfaceMuted, ForeColor = TextMuted, Font = Semibold,
            Padding = new Padding(12, 0, 8, 0), SelectionBackColor = SurfaceMuted, SelectionForeColor = TextMuted
        };
        g.DefaultCellStyle = new DataGridViewCellStyle {
            BackColor = Surface, ForeColor = Text, Font = Body, Padding = new Padding(12, 0, 8, 0),
            SelectionBackColor = PrimarySoft, SelectionForeColor = Text
        };
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.RowTemplate.Height = 40;
    }

    // Status badges are subtle tinted cells: soft background, darker text of the same hue.
    public static (Color Back, Color Fore) Badge(string status) {
        switch (status.ToLowerInvariant()) {
            case "pending": case "filed": case "for reschedule": case "reorder": case "in progress": case "unread": case "requested":
                return (WarningSoft, Warning);
            case "reserved": case "scheduled": case "open": case "released":
                return (InfoSoft, Info);
            case "dispatched": case "approved": case "closed": case "active": case "present": case "in stock": case "accepted": case "completed": case "received":
                return (PrimarySoft, PrimaryDark);
            case "cancelled": case "rejected": case "inactive": case "overdue":
                return (DangerSoft, Danger);
            default: // Draft, Read and anything unrecognized
                return (NeutralSoft, Neutral);
        }
    }

    public static bool Confirm(string message) =>
        MessageBox.Show(message, "AgriLink", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
}
