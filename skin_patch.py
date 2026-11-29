"""One-shot skin patch: spacing scale, toggles, accent/theme persistence, overlay palette.

Every anchor is checked; the script aborts before writing if any is missing.
"""
import pathlib
import re
import sys

ROOT = pathlib.Path(r"C:\Users\imp4n\source\repos\HeartixOSC\HeartixMonitor")


def load(rel):
    raw = (ROOT / rel).read_bytes()
    bom = raw.startswith(b"\xef\xbb\xbf")
    return raw.decode("utf-8-sig").replace("\r\n", "\n"), bom


def save(rel, txt, bom):
    (ROOT / rel).write_bytes((b"\xef\xbb\xbf" if bom else b"") + txt.replace("\n", "\r\n").encode("utf-8"))


def need(txt, s, label):
    if s not in txt:
        print("MISS:", label)
        sys.exit(1)
    print("ok  :", label)
    return txt


# ---------------------------------------------------------- MainWindow.xaml spacing
x, xb = load("HRMMonitor.Views/MainWindow.xaml")

for old, new, lbl, count_all in [
    ('Margin="0,0,14,6"', 'Margin="0,0,18,8"', "hw wrap gap", True),
    ('Margin="0,0,0,6"', 'Margin="0,0,0,10"', "stack gutter 6->10", True),
    ('Margin="0,0,16,0"', 'Margin="0,0,20,0"', "row gap 16->20", True),
    ('Margin="0,12,0,6"', 'Margin="0,16,0,8"', "in-card header", True),
    ('Margin="0,6,0,0"', 'Margin="0,8,0,0"', "grid row gap", True),
    ('Margin="0,4,0,0"', 'Margin="0,6,0,0"', "tight -> 6", True),
    ('Padding="16,0,16,0"', 'Padding="20,0,20,0"', "scroll padding", True),
    ('Margin="0,10,0,20"', 'Margin="0,16,0,28"', "page margin A", True),
    ('Margin="0,10,0,24"', 'Margin="0,16,0,28"', "page margin B", True),
    ('Margin="16,16,16,16"', 'Margin="20,20,20,20"', "viewer page", True),
    ('<Setter Property="Margin" Value="0,20,0,8" />', '<Setter Property="Margin" Value="0,28,0,12" />', "SectionHeader margin", False),
    ('<Setter Property="Margin" Value="0,0,0,8" />\n        <Setter Property="TextWrapping" Value="Wrap" />',
     '<Setter Property="Margin" Value="0,0,0,12" />\n        <Setter Property="TextWrapping" Value="Wrap" />', "HintText margin", False),
    ('  <Border>\n    <Border.Background>', '  <Border x:Name="GlassShell">\n    <Border.Background>', "name glass shell", False),
]:
    need(x, old, lbl)
    x = x.replace(old, new) if count_all else x.replace(old, new, 1)

save("HRMMonitor.Views/MainWindow.xaml", x, xb)

# ------------------------------------------------------- styles.xaml controls
s, sb = load("resources/styles.xaml")

need(s, '<Setter Property="Margin" Value="0,0,0,16" />', "groupbox margin token")
s = s.replace('<Setter Property="Margin" Value="0,0,0,16" />', '<Setter Property="Margin" Value="0,0,0,18" />', 1)
need(s, '<Setter Property="Padding" Value="16,10,16,16" />', "groupbox padding token")
s = s.replace('<Setter Property="Padding" Value="16,10,16,16" />', '<Setter Property="Padding" Value="18,12,18,18" />', 1)

cb_start = s.index('<Style x:Key="{x:Type CheckBox}"')
cb_end = s.index('<Style x:Key="{x:Type Slider}"')
check_box = '''<Style x:Key="{x:Type CheckBox}" TargetType="{x:Type CheckBox}">
    <Setter Property="Foreground" Value="{StaticResource TextPrimaryBrush}" />
    <Setter Property="FontSize" Value="13" />
    <Setter Property="Margin" Value="0,0,0,8" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="{x:Type CheckBox}">
          <Grid Background="Transparent">
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width="Auto" />
              <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <Border Name="Box" Grid.Column="0" Width="18" Height="18" CornerRadius="5" BorderThickness="1.5" Margin="0,0,10,0" VerticalAlignment="Center" Background="#14FFFFFF" BorderBrush="{StaticResource BorderBrush}" SnapsToDevicePixels="True">
              <Path Name="Check" Data="M3,9 L7,13 L15,5" StrokeThickness="2" Visibility="Collapsed" StrokeLineJoin="Round" StrokeStartLineCap="Round" StrokeEndLineCap="Round" Stroke="{StaticResource AccentBrightBrush}" />
            </Border>
            <ContentPresenter Grid.Column="1" VerticalAlignment="Center" />
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="ToggleButton.IsChecked" Value="True">
              <Setter TargetName="Box" Property="Border.Background" Value="{StaticResource AccentDimBrush}" />
              <Setter TargetName="Box" Property="Border.BorderBrush" Value="{StaticResource AccentBrush}" />
              <Setter TargetName="Check" Property="Visibility" Value="Visible" />
            </Trigger>
            <Trigger Property="UIElement.IsMouseOver" Value="True">
              <Setter TargetName="Box" Property="Border.BorderBrush" Value="{StaticResource AccentBrush}" />
            </Trigger>
            <Trigger Property="UIElement.IsKeyboardFocused" Value="True">
              <Setter TargetName="Box" Property="Border.BorderBrush" Value="{StaticResource AccentBrightBrush}" />
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.45" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  '''
s = s[:cb_start] + check_box + s[cb_end:]
print("ok  : checkbox rebuilt")

radio = '''  <!-- RadioButton had no style at all, so every radio fell back to the stock Aero2
       white circle on a dark glass window - it read as a defect next to the styled
       checkboxes. -->
  <Style x:Key="{x:Type RadioButton}" TargetType="{x:Type RadioButton}">
    <Setter Property="Foreground" Value="{StaticResource TextPrimaryBrush}" />
    <Setter Property="FontSize" Value="13" />
    <Setter Property="Margin" Value="0,0,0,8" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="{x:Type RadioButton}">
          <Grid Background="Transparent">
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width="Auto" />
              <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <Grid Grid.Column="0" Width="18" Height="18" VerticalAlignment="Center" Margin="0,0,10,0">
              <Ellipse Name="Ring" Stroke="{StaticResource BorderBrush}" StrokeThickness="1.5" Fill="#14FFFFFF" />
              <Ellipse Name="Dot" Width="8" Height="8" Fill="{StaticResource AccentBrightBrush}" Visibility="Collapsed" />
            </Grid>
            <ContentPresenter Grid.Column="1" VerticalAlignment="Center" />
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="ToggleButton.IsChecked" Value="True">
              <Setter TargetName="Ring" Property="Stroke" Value="{StaticResource AccentBrush}" />
              <Setter TargetName="Dot" Property="Visibility" Value="Visible" />
            </Trigger>
            <Trigger Property="UIElement.IsMouseOver" Value="True">
              <Setter TargetName="Ring" Property="Stroke" Value="{StaticResource AccentBrush}" />
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.45" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

'''
need(s, "\n</ResourceDictionary>", "resource dictionary end")
s = s.replace("\n</ResourceDictionary>", "\n" + radio + "</ResourceDictionary>", 1)
print("ok  : radiobutton added")
save("resources/styles.xaml", s, sb)

# ------------------------------------------- MainWindow.xaml.cs accent + theme
c, cbo = load("HRMMonitor.Views/MainWindow.xaml.cs")

m = re.search(r"(\t*)ApplyTheme\(instance\.Theme\);", c)
if not m:
    print("MISS: startup theme apply")
    sys.exit(1)
c = c[: m.end()] + "\n" + m.group(1) + "ApplyAccent(instance.AccentColor);" + c[m.end():]
print("ok  : startup accent apply")

a = c.index("\tprivate void ApplyAccent(string hex)")
b = c.index("\tprivate void DevTag_Changed(object sender, RoutedEventArgs e)")

NEW = '''\tprivate void ApplyAccent(string hex)
\t{
\t\tif (!TryParseColor(hex, out Color accent))
\t\t{
\t\t\taccent = Color.FromRgb(0xE0, 0x35, 0x35);
\t\t\thex = "#FFe03535";
\t\t}

\t\t// Mutate the brush instances instead of replacing the dictionary entries.
\t\t// Every style resolved {StaticResource AccentBrush} at load time and holds a
\t\t// reference to that single Brush object, so swapping the entry left them all
\t\t// pointing at the old brush - which is why the previous version changed
\t\t// nothing on screen.
\t\tSetColorResource("AccentColor", accent);
\t\tSetBrushColor("AccentBrush", accent);
\t\tSetBrushColor("AccentBrightBrush", Lighten(accent, 0.38));
\t\tSetBrushColor("AccentDimBrush", WithAlpha(accent, 0x40));

\t\tif (AccentPreview != null)
\t\t{
\t\t\tAccentPreview.Foreground = LookupBrush("AccentBrush");
\t\t}

\t\tHighlightAccentChoice(hex);
\t\tAppSettings.Instance.AccentColor = hex;
\t}

\tprivate void ApplyTheme(string theme)
\t{
\t\tColor background;
\t\tColor surface;
\t\tColor elevated;
\t\tColor border;
\t\tswitch (theme)
\t\t{
\t\tcase "OLED":
\t\t\tbackground = Color.FromRgb(0x00, 0x00, 0x00);
\t\t\tsurface = WithAlpha(background, 0xB3);
\t\t\televated = Color.FromRgb(0x16, 0x16, 0x16);
\t\t\tborder = WithAlpha(Colors.White, 0x22);
\t\t\tbreak;
\t\tcase "Darker":
\t\t\tbackground = Color.FromRgb(0x05, 0x05, 0x0A);
\t\t\tsurface = WithAlpha(Color.FromRgb(0x12, 0x12, 0x1A), 0x99);
\t\t\televated = WithAlpha(Color.FromRgb(0x20, 0x20, 0x2E), 0xB3);
\t\t\tborder = WithAlpha(Colors.White, 0x2E);
\t\t\tbreak;
\t\tdefault:
\t\t\tbackground = Color.FromRgb(0x0F, 0x0F, 0x18);
\t\t\tsurface = WithAlpha(Color.FromRgb(0x1A, 0x1A, 0x2A), 0x99);
\t\t\televated = WithAlpha(Color.FromRgb(0x2C, 0x2C, 0x44), 0xB3);
\t\t\tborder = WithAlpha(Colors.White, 0x33);
\t\t\tbreak;
\t\t}

\t\tSetColorResource("BgColor", background);
\t\tSetBrushColor("BgBrush", background);
\t\tSetColorResource("SurfaceColor", surface);
\t\tSetBrushColor("SurfaceBrush", surface);
\t\tSetColorResource("SurfaceElevatedColor", elevated);
\t\tSetBrushColor("SurfaceElevatedBrush", elevated);
\t\tSetColorResource("BorderColor", border);
\t\tSetBrushColor("BorderBrush", border);

\t\tPaintShell(theme);
\t\tAppSettings.Instance.Theme = theme;
\t}

\t/// <summary>Rebuilds the window's glass gradient so a theme reaches the acrylic shell.</summary>
\tprivate void PaintShell(string theme)
\t{
\t\tif (GlassShell == null)
\t\t{
\t\t\treturn;
\t\t}

\t\tstring top;
\t\tstring mid;
\t\tstring bottom;
\t\tswitch (theme)
\t\t{
\t\tcase "OLED":
\t\t\ttop = "#D9000000";
\t\t\tmid = "#C6000000";
\t\t\tbottom = "#E6000000";
\t\t\tbreak;
\t\tcase "Darker":
\t\t\ttop = "#C205050B";
\t\t\tmid = "#A60A0A12";
\t\t\tbottom = "#CC030308";
\t\t\tbreak;
\t\tdefault:
\t\t\ttop = "#C20D0D17";
\t\t\tmid = "#A6111020";
\t\t\tbottom = "#CC08080F";
\t\t\tbreak;
\t\t}

\t\tLinearGradientBrush gradient = new LinearGradientBrush
\t\t{
\t\t\tStartPoint = new Point(0.0, 0.0),
\t\t\tEndPoint = new Point(0.65, 1.0)
\t\t};
\t\tgradient.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(top), 0.0));
\t\tgradient.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(mid), 0.45));
\t\tgradient.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(bottom), 1.0));
\t\tGlassShell.Background = gradient;
\t}

\tprivate void HighlightAccentChoice(string hex)
\t{
\t\tButton[] buttons =
\t\t{
\t\t\tAccentRedBtn, AccentPurpleBtn, AccentBlueBtn, AccentGreenBtn,
\t\t\tAccentPinkBtn, AccentOrangeBtn, AccentWhiteBtn
\t\t};
\t\tforeach (Button button in buttons)
\t\t{
\t\t\tbool selected = string.Equals(button.Tag?.ToString(), hex, StringComparison.OrdinalIgnoreCase);
\t\t\tbutton.BorderThickness = new Thickness(selected ? 2.0 : 1.0);
\t\t\tbutton.BorderBrush = selected ? Brushes.White : LookupBrush("BorderBrush");
\t\t}
\t}

\tprivate static bool TryParseColor(string hex, out Color color)
\t{
\t\tcolor = default(Color);
\t\tif (string.IsNullOrWhiteSpace(hex))
\t\t{
\t\t\treturn false;
\t\t}
\t\ttry
\t\t{
\t\t\tif (ColorConverter.ConvertFromString(hex) is Color parsed)
\t\t\t{
\t\t\t\tcolor = parsed;
\t\t\t\treturn true;
\t\t\t}
\t\t}
\t\tcatch (FormatException)
\t\t{
\t\t}
\t\treturn false;
\t}

\tprivate static Color Lighten(Color color, double amount)
\t{
\t\tbyte Lift(byte value)
\t\t{
\t\t\treturn (byte)Math.Min(255.0, value + (255 - value) * amount);
\t\t}
\t\treturn Color.FromArgb(color.A, Lift(color.R), Lift(color.G), Lift(color.B));
\t}

\tprivate static Color WithAlpha(Color color, byte alpha)
\t{
\t\treturn Color.FromArgb(alpha, color.R, color.G, color.B);
\t}

\tprivate static Brush LookupBrush(string key)
\t{
\t\tif ((Application.Current.Resources[key] as Brush) is Brush brush)
\t\t{
\t\t\treturn brush;
\t\t}
\t\treturn Brushes.Transparent;
\t}

\tprivate static void SetColorResource(string key, Color color)
\t{
\t\tApplication.Current.Resources[key] = color;
\t}

\tprivate static void SetBrushColor(string key, Color color)
\t{
\t\tif (Application.Current.Resources[key] is SolidColorBrush existing && !existing.IsFrozen)
\t\t{
\t\t\texisting.Color = color;
\t\t\treturn;
\t\t}
\t\tApplication.Current.Resources[key] = new SolidColorBrush(color);
\t}

'''

c = c[:a] + NEW + c[b:]
save("HRMMonitor.Views/MainWindow.xaml.cs", c, cbo)
print("ok  : accent/theme rewritten")

# -------------------------------------------------- OverlayWindow.xaml palette
o, ob = load("HRMMonitor.Views/OverlayWindow.xaml")
for old, new in [
    ("#FF2e2e48", "#33FFFFFF"),
    ("#CC0d0d1a", "#CC101018"),
    ("#FF555566", "#FF7A7A92"),
    ("#FF080010", "#B3080810"),
]:
    need(o, old, "overlay " + old)
    o = o.replace(old, new)
save("HRMMonitor.Views/OverlayWindow.xaml", o, ob)
print("ok  : overlay palette")

print("\nDONE")
