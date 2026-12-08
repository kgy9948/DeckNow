using System.Drawing;
using System.Windows.Forms;

namespace PcLink.UI
{
    /// <summary>
    /// 기본 WinForms 컨트롤(버튼·입력칸·목록 등)에 지금 테마 색을 입힌다.
    /// 테마를 바꾸면 열린 창 모두 다시 칠한다.
    /// </summary>
    public static class ThemeKit
    {
        public static event System.Action Changed;

        public static void Set(string name)
        {
            T.Cur = Theme.Get(name);
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList())
            {
                if (f is not ThemedForm tf) continue;
                tf.BackColor = T.Cur.Window; tf.ForeColor = T.Cur.Text;
                Apply(tf);
                tf.Restyle();
            }
            Changed?.Invoke();
        }

        public static void Apply(Control root)
        {
            foreach (Control c in root.Controls) { if (Style(c)) Apply(c); }
        }

        static bool InCard(Control x) { for (var p = x.Parent; p != null; p = p.Parent) if (p is TCard || (p.Tag as string) == "card") return true; return false; }

        /// <summary>true = 자식도 칠하기</summary>
        static bool Style(Control x)
        {
            var t = T.Cur;
            if (x.ContextMenuStrip != null) x.ContextMenuStrip.Renderer = new TMenuRenderer();
            switch (x)
            {
                case TButton or TCheck or TCombo or TSegment or TSlider or TProgress or TNav: x.Invalidate(); return false;
                case TInput: x.Invalidate(); return false;
                case TCard card: card.BackColor = TCard.CardFill; card.Body.BackColor = card.BackColor; card.Invalidate(); return true;
                case Button b:
                    b.FlatStyle = FlatStyle.Flat; b.UseVisualStyleBackColor = false;
                    b.BackColor = t.Dark ? t.Surface2 : t.Chrome == Chrome.Win10 ? Color.FromArgb(225, 225, 225) : Color.White;
                    b.ForeColor = t.Text; b.FlatAppearance.BorderColor = t.Dark ? t.Border : t.InputBorder; b.FlatAppearance.BorderSize = 1;
                    b.FlatAppearance.MouseOverBackColor = t.Hover; b.FlatAppearance.MouseDownBackColor = t.Pressed;
                    return false;
                case TextBox tb: tb.BackColor = tb.ReadOnly && tb.Multiline ? (t.Dark ? Theme.Darken(t.Window, 0.25f) : t.Surface2) : t.Input; tb.ForeColor = t.InputText; if (tb.BorderStyle == BorderStyle.Fixed3D) tb.BorderStyle = BorderStyle.FixedSingle; return false;
                case NumericUpDown n: n.BackColor = t.Input; n.ForeColor = t.InputText; n.BorderStyle = BorderStyle.FixedSingle; return false;
                case ComboBox cb: cb.FlatStyle = FlatStyle.Flat; cb.BackColor = t.Input; cb.ForeColor = t.InputText; return false;
                case ListBox lb: lb.BackColor = t.Input; lb.ForeColor = t.InputText; lb.BorderStyle = BorderStyle.FixedSingle; return false;
                case ListView lv: lv.BackColor = TCard.CardFill; lv.ForeColor = t.Text; lv.Invalidate(); return false;
                case LinkLabel ll: ll.LinkColor = t.Accent; ll.ActiveLinkColor = t.AccentHover; ll.ForeColor = t.Text; ll.BackColor = Color.Transparent; return false;
                case Label l: l.ForeColor = (l.Tag as string) == "sub" ? t.SubText : (l.Tag as string) == "accent" ? t.Accent : t.Text; if (l.BackColor.A == 255 && l.BackColor != Color.Black) l.BackColor = Color.Transparent; return false;
                case CheckBox or RadioButton: x.ForeColor = t.Text; x.BackColor = Color.Transparent; return false;
                case GroupBox g: g.ForeColor = t.Text; return true;
                case TabPage tp: tp.BackColor = t.Window; tp.ForeColor = t.Text; return true;
                case PictureBox: return false;
                case Panel or TableLayoutPanel or FlowLayoutPanel or SplitContainer or SplitterPanel or UserControl:
                    if (x.BackColor.A == 255) x.BackColor = (x.Tag as string) == "card" ? TCard.CardFill : (x.Tag as string) == "keep" ? x.BackColor : InCard(x) ? TCard.CardFill : t.Window;
                    x.ForeColor = t.Text;
                    x.Invalidate();
                    return true;
            }
            return true;
        }
    }
}
