using System.Reflection;
using PcLink.UI;

namespace PcLink;

/// <summary>업데이트 로그: 실행 파일에 넣어 둔 CHANGELOG.md 를 테마에 맞춰 보여 준다 (제목 · 굵게 · 목록만 간단히)</summary>
public sealed class ChangelogForm : ThemedForm
{
    public ChangelogForm()
    {
        var t = T.Cur;
        Text = Program.AppName + " 업데이트 로그";
        Subtitle = "v" + Program.Version;
        ShowMinMax = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(T.Dpi(680), T.Dpi(600));
        MinimumSize = new Size(T.Dpi(420), T.Dpi(320));
        Icon = HostWindow.MakeIcon();
        var box = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = t.Window, ForeColor = t.Text,
            Font = t.Font, DetectUrls = true, ScrollBars = RichTextBoxScrollBars.Vertical, Margin = Padding.Empty
        };
        var wrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(T.Dpi(24), T.Dpi(12), T.Dpi(12), T.Dpi(12)), BackColor = t.Window };
        wrap.Controls.Add(box);
        Controls.Add(wrap);
        Render(box, ReadLog());
        box.LinkClicked += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.LinkText!) { UseShellExecute = true }); } catch { } };
    }

    static string ReadLog()
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("CHANGELOG.md");
            if (s != null) using (var r = new StreamReader(s)) return r.ReadToEnd();
        }
        catch { }
        return "# " + Program.AppName + "\n\n(변경 내역을 찾지 못했습니다)";
    }

    public static void Render(RichTextBox box, string md)
    {
        var t = T.Cur;
        Font h1 = new(t.Font.FontFamily, t.Font.Size + 7, FontStyle.Bold), h2 = new(t.Font.FontFamily, t.Font.Size + 3.5f, FontStyle.Bold), h3 = new(t.Font.FontFamily, t.Font.Size + 1, FontStyle.Bold);
        box.Clear();
        foreach (var raw in md.Replace("\r", "").Split('\n'))
        {
            string line = raw.TrimEnd();
            Font f = t.Font; Color c = t.Text;
            if (line.StartsWith("### ")) { line = line[4..]; f = h3; c = t.Text; }
            else if (line.StartsWith("## ")) { line = line[3..]; f = h2; c = t.Accent; }
            else if (line.StartsWith("# ")) { line = line[2..]; f = h1; }
            string indent = "";
            int sp = line.Length - line.TrimStart().Length;
            string body = line.TrimStart();
            if (body.StartsWith("- ")) { indent = new string(' ', sp) + "•  "; body = body[2..]; }
            body = I18n.T(body.Replace("`", ""));
            box.SelectionStart = box.TextLength;
            box.SelectionFont = f; box.SelectionColor = c;
            box.AppendText(indent);
            // **굵게** 구간만 굵게
            var parts = body.Split("**");
            for (int i = 0; i < parts.Length; i++)
            {
                box.SelectionStart = box.TextLength;
                box.SelectionFont = i % 2 == 1 && f == t.Font ? t.Bold : f;
                box.SelectionColor = c;
                box.AppendText(parts[i]);
            }
            box.AppendText("\n");
        }
        box.SelectionStart = 0;
    }
}
