"""Real glass transparency: the slider drives the shell gradient's alpha, not element opacity."""
import pathlib
import sys

R = pathlib.Path(r"C:\Users\imp4n\source\repos\HeartixOSC\HeartixMonitor")


def rw(rel, fn):
    p = R / rel
    raw = p.read_bytes()
    bom = raw.startswith(b"\xef\xbb\xbf")
    t = raw.decode("utf-8-sig").replace("\r\n", "\n")
    t = fn(t)
    p.write_bytes((b"\xef\xbb\xbf" if bom else b"") + t.replace("\n", "\r\n").encode("utf-8"))


def must(c, m):
    if not c:
        print("MISS:", m)
        sys.exit(1)
    print("ok  :", m)


# ------------------------------------------------- 1. slider becomes 0-100
def xaml(t):
    must('Name="GlassOpacitySlider"' in t, "opacity slider")
    t = t.replace('<Slider Name="GlassOpacitySlider" Minimum="55" Maximum="100" Value="90"',
                  '<Slider Name="GlassOpacitySlider" Minimum="0" Maximum="100" Value="65"', 1)
    t = t.replace('Name="GlassOpacityValue" Grid.Column="1" Text="90%"',
                  'Name="GlassOpacityValue" Grid.Column="1" Text="65%"', 1)
    t = t.replace('Text="GLASS OPACITY"', 'Text="GLASS OPACITY  (0 = fully clear)"', 1)
    print("ok  : slider runs 0-100 and says what it does")
    return t


rw("HRMMonitor.Views/MainWindow.xaml", xaml)


# ------------------------------------------------------ 2. real alpha plumbing
def code(t):
    must("\tprivate Color _accent = Color.FromRgb(0xE0, 0x35, 0x35);" in t, "accent field")
    t = t.replace("\tprivate Color _accent = Color.FromRgb(0xE0, 0x35, 0x35);",
                  "\tprivate Color _accent = Color.FromRgb(0xE0, 0x35, 0x35);\n\n"
                  "\t// Backing alpha of the window, 0-100. This is the material's own\n"
                  "\t// transparency: fading GlassShell.Opacity instead washed the text out\n"
                  "\t// without ever letting more of the desktop through.\n"
                  "\tprivate double _glassOpacity = 65.0;", 1)

    must("new GradientStop(TintShell(top), 0.0)" in t, "gradient stops")
    old = '''\t\tgradient.GradientStops.Add(new GradientStop(TintShell(top), 0.0));
\t\tgradient.GradientStops.Add(new GradientStop(TintShell(mid), 0.45));
\t\tgradient.GradientStops.Add(new GradientStop(TintShell(bottom), 1.0));'''
    new = '''\t\tbyte alpha = (byte)Math.Round(255.0 * Math.Clamp(_glassOpacity, 0.0, 100.0) / 100.0);
\t\tgradient.GradientStops.Add(new GradientStop(WithAlpha(TintShell(top), alpha), 0.0));
\t\tgradient.GradientStops.Add(new GradientStop(WithAlpha(TintShell(mid), alpha), 0.45));
\t\tgradient.GradientStops.Add(new GradientStop(WithAlpha(TintShell(bottom), alpha), 1.0));'''
    must(old in t, "gradient stop block")
    t = t.replace(old, new, 1)
    print("ok  : gradient alpha now comes from the slider")

    old_body = '''\t\t\tdouble value = Math.Clamp(percent, 55.0, 100.0);
\t\t\tif (GlassShell != null)
\t\t\t{
\t\t\t\tGlassShell.Opacity = value / 100.0;
\t\t\t}
'''
    new_body = '''\t\t\tdouble value = Math.Clamp(percent, 0.0, 100.0);
\t\t\t_glassOpacity = value;
\t\t\tPaintShell(AppSettings.Instance.Theme);
'''
    must(old_body in t, "opacity body")
    t = t.replace(old_body, new_body, 1)
    print("ok  : opacity repaints the shell instead of fading it")

    must("GetDouble(\"GlassOpacityPercent\", 90.0)" in t, "default setting")
    t = t.replace('GetDouble("GlassOpacityPercent", 90.0)', 'GetDouble("GlassOpacityPercent", 65.0)', 1)
    return t


rw("HRMMonitor.Views/MainWindow.xaml.cs", code)
print("\nDONE")
