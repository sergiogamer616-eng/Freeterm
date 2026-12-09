using System;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.Themes;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>The handful of colours Freeterm's own windows use, derived from the active theme.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class FreetermPalette
    {
        public Color Back { get; private set; }
        public Color Surface { get; private set; }
        public Color SurfaceHover { get; private set; }
        public Color Border { get; private set; }
        public Color Text { get; private set; }
        public Color Muted { get; private set; }
        public Color Accent { get; private set; }
        public Color AccentHover { get; private set; }
        public Color AccentText { get; private set; }
        public Color Danger { get; private set; }
        public bool Dark { get; private set; }

        public static FreetermPalette Current()
        {
            ThemeManager themeManager = ThemeManager.getInstance();
            Color back = SystemColors.Window;
            if (themeManager.ActiveAndExtended)
            {
                Color themed = themeManager.ActiveTheme.ExtendedPalette.getColor("Dialog_Background");
                if (!themed.IsEmpty && themed.A != 0) back = themed;
            }

            bool dark = back.GetBrightness() < 0.5f;
            return new FreetermPalette
            {
                Dark = dark,
                Back = back,
                Surface = Shift(back, dark ? 14 : -10),
                SurfaceHover = Shift(back, dark ? 26 : -20),
                Border = Shift(back, dark ? 40 : -44),
                Text = dark ? Color.FromArgb(236, 239, 244) : Color.FromArgb(24, 28, 36),
                Muted = dark ? Color.FromArgb(160, 168, 180) : Color.FromArgb(88, 96, 108),
                Accent = dark ? Color.FromArgb(45, 212, 160) : Color.FromArgb(12, 138, 104),
                AccentHover = dark ? Color.FromArgb(84, 224, 180) : Color.FromArgb(9, 116, 88),
                AccentText = dark ? Color.FromArgb(10, 28, 24) : Color.White,
                Danger = dark ? Color.FromArgb(255, 122, 122) : Color.FromArgb(180, 32, 32),
            };
        }

        public void StyleButton(Button button, bool primary = false)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.BackColor = primary ? Accent : Surface;
            button.ForeColor = primary ? AccentText : Text;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = primary ? Accent : Border;
            button.FlatAppearance.MouseOverBackColor = primary ? AccentHover : SurfaceHover;
            button.FlatAppearance.MouseDownBackColor = primary ? Accent : Surface;
        }

        public void StyleInput(Control control)
        {
            control.BackColor = Surface;
            control.ForeColor = Text;
            if (control is TextBox textBox) textBox.BorderStyle = BorderStyle.FixedSingle;
            if (control is ComboBox comboBox) comboBox.FlatStyle = FlatStyle.Flat;
            if (control is NumericUpDown numeric) numeric.BorderStyle = BorderStyle.FixedSingle;
        }

        private static Color Shift(Color color, int amount) => Color.FromArgb(
            Math.Clamp(color.R + amount, 0, 255),
            Math.Clamp(color.G + amount, 0, 255),
            Math.Clamp(color.B + amount, 0, 255));
    }
}
