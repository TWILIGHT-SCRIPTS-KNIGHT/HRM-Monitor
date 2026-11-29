"""Modernise: bubbly bundled font + picker, 7 tabs in one row, roomier spacing."""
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


# ------------------------------------------------------------- 1. ship the font
def csproj(t):
    if "Quicksand.ttf" in t:
        print("ok  : font already referenced")
        return t
    must("</Project>" in t, "project end")
    t = t.replace("</Project>",
                  '  <ItemGroup>\n    <Resource Include="resources\\fonts\\Quicksand.ttf" />\n  </ItemGroup>\n</Project>', 1)
    print("ok  : Quicksand embedded as a WPF resource")
    return t


rw("HRMMonitor.csproj", csproj)


# ---------------------------------------------------------- 2. merge to 7 tabs
def take_tab(t, header):
    start = t.index('<TabItem Header="%s">' % header)
    end = t.index("</TabItem>", start) + len("</TabItem>")
    block = t[start:end]
    i = block.index('<StackPanel Margin="0,16,0,28">') + len('<StackPanel Margin="0,16,0,28">')
    j = block.rindex("</StackPanel>")
    return t[:start] + t[end:], block[i:j]


def xaml(t):
    t, viewer = take_tab(t, "\U0001f441  Viewer")
    print("ok  : Viewer tab dissolved")
    t, legacy = take_tab(t, "\U0001f9e9  Legacy")
    print("ok  : Legacy tab dissolved")

    # viewer cards join Sharing
    a = t.index('<TabItem Header="\U0001f91d  Sharing">')
    b = t.index('<TabItem Header="\u2699  Settings">')
    chunk = t[a:b]
    cut = chunk.rindex("</StackPanel>")
    t = t[:a] + chunk[:cut] + viewer + "\n          " + chunk[cut:] + t[b:]
    print("ok  : Viewer cards folded into Sharing")

    # legacy cards join Settings, under a clear heading
    a = t.index('<TabItem Header="\u2699  Settings">')
    b = t.index('<TabItem Header="\u2753  Help">')
    chunk = t[a:b]
    cut = chunk.rindex("</StackPanel>")
    banner = ('\n            <TextBlock Text="LEGACY" Style="{StaticResource SectionHeader}" '
              'Margin="0,10,0,10" />\n')
    t = t[:a] + chunk[:cut] + banner + legacy + "\n          " + chunk[cut:] + t[b:]
    print("ok  : Legacy cards folded into Settings")

    # font picker
    must('Name="GlassOpacityValue"' in t, "appearance tail")
    idx = t.index("</Grid>", t.index('Name="GlassOpacityValue"')) + len("</Grid>")
    font_ui = '''

                <TextBlock Text="FONT" Style="{StaticResource SectionHeader}" Margin="0,18,0,10" />
                <ComboBox Name="FontBox" Height="34" SelectionChanged="Font_Changed">
                  <ComboBoxItem Content="Quicksand" />
                  <ComboBoxItem Content="Segoe UI Variable Display" />
                  <ComboBoxItem Content="Century Gothic" />
                  <ComboBoxItem Content="Trebuchet MS" />
                  <ComboBoxItem Content="Candara" />
                  <ComboBoxItem Content="Bahnschrift" />
                  <ComboBoxItem Content="Segoe UI" />
                  <ComboBoxItem Content="Consolas" />
                </ComboBox>'''
    t = t[:idx] + font_ui + t[idx:]
    print("ok  : font picker added")

    must('Text="GLASS OPACITY  (0 = fully clear)"' in t, "opacity label")
    return t


rw("HRMMonitor.Views/MainWindow.xaml", xaml)


# ----------------------------------------------------------------- 3. spacing
def styles(t):
    for old, new in [
        ('<Setter Property="FontSize" Value="13" />\n  </Style>\n  <Style x:Key="{x:Type Button}"',
         '<Setter Property="FontSize" Value="14" />\n  </Style>\n  <Style x:Key="{x:Type Button}"'),
        ('<Setter Property="Padding" Value="18,12,18,18" />', '<Setter Property="Padding" Value="20,16,20,22" />'),
        ('<Setter Property="Margin" Value="0,0,0,18" />', '<Setter Property="Margin" Value="0,0,0,22" />'),
        ('<Setter Property="Padding" Value="18,10" />', '<Setter Property="Padding" Value="15,10" />'),
        ('<Setter Property="Padding" Value="8,5" />', '<Setter Property="Padding" Value="10,7" />'),
        ('<Setter Property="Margin" Value="0,0,0,8" />', '<Setter Property="Margin" Value="0,0,0,10" />'),
    ]:
        t = t.replace(old, new, 1)
    print("ok  : spacing opened up (cards, tabs, inputs, checkboxes)")
    return t


rw("resources/styles.xaml", styles)


# -------------------------------------------------------------------- 4. code
def code(t):
    anchor = "\tprivate bool _opacityGuard;"
    must(anchor in t, "opacity guard")
    methods = '''\tprivate bool _fontGuard;

\tprivate void Font_Changed(object sender, SelectionChangedEventArgs e)
\t{
\t\tif (_fontGuard || FontBox == null || FontBox.SelectedItem is not ComboBoxItem item)
\t\t{
\t\t\treturn;
\t\t}

\t\tApplyFont(item.Content as string ?? "Segoe UI");
\t}

\tprivate void ApplyFont(string name)
\t{
\t\tFontFamily family;
\t\ttry
\t\t{
\t\t\tfamily = string.Equals(name, "Quicksand", StringComparison.OrdinalIgnoreCase)
\t\t\t\t? new FontFamily(new Uri("pack://application:,,,/"), "./resources/fonts/#Quicksand")
\t\t\t\t: new FontFamily(name);
\t\t}
\t\tcatch (Exception)
\t\t{
\t\t\tfamily = new FontFamily("Segoe UI");
\t\t}

\t\tif (family.FamilyNames.Count == 0)
\t\t{
\t\t\tfamily = new FontFamily("Segoe UI");
\t\t}

\t\t// Set on the window: every control that does not name its own family inherits it.
\t\tFontFamily = family;
\t\tAppSettings.Instance.UiFont = name;

\t\t_fontGuard = true;
\t\ttry
\t\t{
\t\t\tforeach (object entry in FontBox.Items)
\t\t\t{
\t\t\t\tif (entry is ComboBoxItem choice && string.Equals(choice.Content as string, name, StringComparison.OrdinalIgnoreCase))
\t\t\t\t{
\t\t\t\t\tFontBox.SelectedItem = choice;
\t\t\t\t\tbreak;
\t\t\t\t}
\t\t\t}
\t\t}
\t\tfinally
\t\t{
\t\t\t_fontGuard = false;
\t\t}
\t}

'''
    t = t.replace(anchor, methods + anchor, 1)
    print("ok  : font applied to the window and persisted")

    must("ApplyInterfaceScale(AppSettings.Instance.UiScalePercent, updateSlider: true);" in t, "startup anchor")
    t = t.replace("ApplyInterfaceScale(AppSettings.Instance.UiScalePercent, updateSlider: true);",
                  "ApplyFont(AppSettings.Instance.UiFont);\n\t\t\tApplyInterfaceScale(AppSettings.Instance.UiScalePercent, updateSlider: true);", 1)
    print("ok  : saved font restored at startup")
    return t


rw("HRMMonitor.Views/MainWindow.xaml.cs", code)


def settings(t):
    anchor = "\tpublic double UiScalePercent"
    must(anchor in t, "settings anchor")
    prop = '''\tpublic string UiFont
\t{
\t\tget
\t\t{
\t\t\treturn Get("UiFont", "Quicksand");
\t\t}
\t\tset
\t\t{
\t\t\tSet("UiFont", value);
\t\t}
\t}

'''
    t = t.replace(anchor, prop + anchor, 1)
    print("ok  : UiFont persisted (default Quicksand)")
    return t


rw("HRMMonitor.Models/AppSettings.cs", settings)
print("\nDONE")
