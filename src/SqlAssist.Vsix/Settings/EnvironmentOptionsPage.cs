using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using SqlAssist.Core.Environments;
using SqlAssist.Environments;
using static SqlAssist.Settings.HistoryOptionsPage;

namespace SqlAssist.Settings
{
    /// <summary>Options › Environment Colors. Works on its own copy, which <see cref="Result"/> hands over when the user saves.</summary>
    internal sealed class EnvironmentOptionsPage : UserControl
    {
        private const string Caption = "SqlAssist: Environment Colors";

        private static readonly (string Label, IndicatorPosition Value)[] Positions =
        {
            ("ด้านบน", IndicatorPosition.Top), ("ด้านล่าง", IndicatorPosition.Bottom), ("เส้นซ้าย + ชื่อด้านบน", IndicatorPosition.Left),
            ("บน + เส้นซ้าย", IndicatorPosition.Top | IndicatorPosition.Left), ("ล่าง + เส้นซ้าย", IndicatorPosition.Bottom | IndicatorPosition.Left),
            ("บน + ล่าง", IndicatorPosition.Top | IndicatorPosition.Bottom), ("บน + ล่าง + เส้นซ้าย", IndicatorPosition.Top | IndicatorPosition.Bottom | IndicatorPosition.Left),
        };
        private static readonly (string Label, IndicatorStyle Value)[] Styles =
        {
            ("แถบสี + badge", IndicatorStyle.ColorBarAndBadge), ("แถบสี + ชื่อ", IndicatorStyle.ColorBar), ("badge", IndicatorStyle.Badge),
        };

        private EnvironmentSettings _settings;
        private bool _loading, _filling;
        private readonly StackPanel _body = new StackPanel();
        private readonly TextBlock _unreadable = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12),
            Text = "⚠ อ่านการตั้งค่า Environment ที่บันทึกไว้ไม่ได้ ของเดิมจะถูกเก็บไว้ตามเดิมจนกว่าจะเลือก Import หรือ Restore Defaults ที่ปุ่ม Import / Export ระหว่างนี้ทุก Server เป็น UNKNOWN และถ้าเปิด Exclude Production ไว้จะไม่บันทึกประวัติเลย" };
        private readonly CheckBox _enabled = Check("แสดงแถบสี Environment ในหน้า query"), _name = Check("Environment"), _server = Check("Server"),
            _database = Check("Database"), _status = Check("สถานะ");
        private readonly ComboBox _position = new ComboBox { Width = 172 }, _style = new ComboBox { Width = 130 }, _height = new ComboBox { Width = 82 };
        private readonly ObservableCollection<ProfileRow> _profiles = new ObservableCollection<ProfileRow>();
        private readonly ObservableCollection<RuleRow> _rules = new ObservableCollection<RuleRow>();
        private readonly DataGrid _profileGrid, _ruleGrid;
        /// <summary>The buttons that act on the selected rule, each with whether it can act on the one at an index.</summary>
        private readonly List<(Button Button, Func<int, bool> Works, string Tip, string WhenNot)> _ruleButtons = new List<(Button, Func<int, bool>, string, string)>();
        private readonly TextBox _testServer = new TextBox { Width = 140 }, _testDatabase = new TextBox { Width = 110 };
        private readonly TextBlock _testResult = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        private readonly Border _preview = new Border { BorderThickness = new Thickness(1), Margin = new Thickness(0, 4, 0, 0), ToolTip = "ตัวอย่างของ Environment ที่เลือกในตาราง" };
        /// <summary>Rules beside Environments, or above them when the window is narrow.</summary>
        private readonly Grid _lists = new Grid();
        private readonly StackPanel _ruleSide = new StackPanel(), _profileSide = new StackPanel();
        private readonly DockPanel _ruleTools = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 6, 0, 0) };
        private readonly WrapPanel _test = new WrapPanel();

        public EnvironmentOptionsPage(EnvironmentSettings settings)
        {
            _profileGrid = List(_profiles);
            _profileGrid.Columns.Add(Badge(new DataGridLength(1, DataGridLengthUnitType.Star)));
            _profileGrid.Columns.Add(Text("Production", nameof(ProfileRow.Production), new DataGridLength(84)));
            _profileGrid.RowStyle = RowStyle();
            DimWhenOff(_profileGrid.Columns, nameof(ProfileRow.Shown));
            _profileGrid.MouseDoubleClick += (s, e) => { if (OnRow(_profileGrid, e)) Guard("environment", EditProfile); };
            _ruleGrid = List(_rules);
            _ruleGrid.Columns.Add(OnOff());
            _ruleGrid.Columns.Add(Badge(new DataGridLength(125)));
            _ruleGrid.Columns.Add(Text("Server", nameof(RuleRow.Server), new DataGridLength(1, DataGridLengthUnitType.Star)));
            _ruleGrid.Columns.Add(Text("Database", nameof(RuleRow.Database), new DataGridLength(1, DataGridLengthUnitType.Star)));
            _ruleGrid.RowStyle = RowStyle();
            // All but the box that turns the rule on.
            DimWhenOff(_ruleGrid.Columns.Skip(1), nameof(RuleRow.Enabled));
            _ruleGrid.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Space || Keyboard.Modifiers != ModifierKeys.None) return;
                e.Handled = true;
                if (!e.IsRepeat) Guard("rule", ToggleRule);
            };
            _ruleGrid.MouseDoubleClick += (s, e) => { if (OnRow(_ruleGrid, e)) Guard("rule", EditRule); };

            foreach (var (label, _) in Positions) _position.Items.Add(label);
            foreach (var (label, _) in Styles) _style.Items.Add(label);
            for (int px = EnvironmentSettings.MinBarHeight; px <= EnvironmentSettings.MaxBarHeight; px++) _height.Items.Add(px + " px");

            var page = new StackPanel { Margin = new Thickness(12) };
            page.Children.Add(_unreadable);
            // Outside _body: importing and restoring are the ways out when the saved settings cannot be read.
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button files = null;
            files = HistoryOptionsPage.Button("Import / Export ▾", () => ShowFilesMenu(files));
            files.Margin = new Thickness(12, 0, 0, 0);
            files.ToolTip = "Import, Export หรือ Restore Defaults";
            AutomationProperties.SetName(files, "Import / Export");
            DockPanel.SetDock(files, Dock.Right);
            top.Children.Add(files);
            _enabled.FontWeight = FontWeights.SemiBold;
            _enabled.Margin = new Thickness(0);
            _enabled.VerticalAlignment = VerticalAlignment.Center;
            _enabled.ToolTip = "อ่านจาก connection จริงของหน้านั้น ไม่เปิด connection เพิ่มและไม่รัน SQL";
            top.Children.Add(_enabled);
            page.Children.Add(top);
            page.Children.Add(_body);

            _ruleSide.Children.Add(Title("Rules", "ใช้ Rule แรกที่ตรง จากบนลงล่าง ถ้าไม่มีเป็น UNKNOWN"));
            _ruleSide.Children.Add(_ruleGrid);
            var ruleButtons = new WrapPanel();
            ruleButtons.Children.Add(HistoryOptionsPage.Button("เพิ่ม", AddRule));
            void OnRule(string text, Action action, Func<int, bool> works = null, string tip = null, string whenNot = null)
            {
                var button = HistoryOptionsPage.Button(text, action);
                ToolTipService.SetShowOnDisabled(button, true);
                if (tip != null) AutomationProperties.SetName(button, tip);
                _ruleButtons.Add((button, works ?? (i => true), tip, whenNot));
                ruleButtons.Children.Add(button);
            }
            OnRule("แก้ไข", EditRule);
            OnRule("ลบ", DeleteRule);
            OnRule("↑", () => Move(-1), i => i > 0, "เลื่อนขึ้น", "Rule นี้อยู่บนสุดแล้ว");
            OnRule("↓", () => Move(1), i => i < _rules.Count - 1, "เลื่อนลง", "Rule นี้อยู่ล่างสุดแล้ว");
            _test.Children.Add(WithHint(_testServer, "ทดสอบ Server", "Server ที่จะทดสอบ"));
            _test.Children.Add(WithHint(_testDatabase, "Database", "Database ที่จะทดสอบ"));
            var run = HistoryOptionsPage.Button("ทดสอบ", Test);
            run.Margin = new Thickness(0, 0, 0, 6);
            _test.Children.Add(run);
            _ruleTools.Children.Add(_test);
            _ruleTools.Children.Add(ruleButtons);
            _ruleSide.Children.Add(_ruleTools);
            _ruleSide.Children.Add(_testResult);

            _profileSide.Children.Add(Title("Environments"));
            _profileSide.Children.Add(_profileGrid);
            _profileSide.Children.Add(Buttons(("เพิ่ม", AddProfile), ("แก้ไข", EditProfile), ("ลบ", DeleteProfile)));

            _lists.ColumnDefinitions.Add(new ColumnDefinition());
            _lists.ColumnDefinitions.Add(new ColumnDefinition());
            _lists.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _lists.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _lists.Children.Add(_ruleSide);
            _lists.Children.Add(_profileSide);
            Arrange(1000);
            _lists.SizeChanged += (s, e) => { if (e.WidthChanged) Quietly("environment layout", () => Arrange(e.NewSize.Width)); };
            _body.Children.Add(_lists);
            _body.Children.Add(new Separator { Margin = new Thickness(0, 4, 0, 10) });

            var display = new WrapPanel();
            display.Children.Add(new TextBlock { Text = "การแสดงผล", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 6) });
            foreach (var (choice, tip) in new[] { (_position, "ตำแหน่งของแถบ"), (_style, "รูปแบบของแถบ"), (_height, "ความหนาของแถบสี") })
            {
                choice.Margin = new Thickness(0, 0, 8, 6);
                choice.ToolTip = tip;
                AutomationProperties.SetName(choice, tip);
                // The wheel scrolls the page; over a closed list it would change the setting unnoticed.
                choice.PreviewMouseWheel += (s, e) =>
                {
                    if (((ComboBox)s).IsDropDownOpen) return;
                    e.Handled = true;
                    display.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
                };
                display.Children.Add(choice);
            }
            foreach (var box in new[] { _name, _server, _database, _status })
            {
                box.Margin = new Thickness(10, 0, 4, 6);
                box.VerticalAlignment = VerticalAlignment.Center;
                box.ToolTip = "แสดง" + (box == _status ? "สถานะการเชื่อมต่อ" : "ชื่อ " + box.Content) + "บนแถบ" + (box == _name ? " (แสดงเสมอเมื่อไม่มีข้อความอื่น)" : "");
                display.Children.Add(box);
            }
            _body.Children.Add(display);
            _preview.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            _body.Children.Add(_preview);
            Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            foreach (var box in new[] { _enabled, _name, _server, _database, _status })
            {
                box.MinHeight = 22;   // one line of text: level with its box
                box.Click += (s, e) => Changed();
            }
            _position.SelectionChanged += (s, e) => Changed();
            _style.SelectionChanged += (s, e) => Changed();
            _height.SelectionChanged += (s, e) => Changed();
            _profileGrid.SelectionChanged += (s, e) => Quietly("environment preview", ShowPreview);
            _ruleGrid.SelectionChanged += (s, e) => Quietly("rule buttons", UpdateRuleButtons);
            _testServer.KeyDown += TestOnEnter;
            _testDatabase.KeyDown += TestOnEnter;
            Show(settings);
        }

        private void Arrange(double width)
        {
            const double side = 290, gap = 20;
            bool stacked = width < 780;
            _lists.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : new GridLength(side + gap);
            Grid.SetColumn(_profileSide, stacked ? 0 : 1);
            Grid.SetRow(_profileSide, stacked ? 1 : 0);
            _profileSide.Margin = stacked ? new Thickness(0, 10, 0, 0) : new Thickness(gap, 0, 0, 0);
            DockPanel.SetDock(_test, (stacked ? width : width - side - gap) >= 610 ? Dock.Right : Dock.Bottom);
        }

        /// <summary>Enter would press the window's Save button.</summary>
        private void TestOnEnter(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Guard("environment test", Test);
        }

        /// <summary>The settings as edited; <paramref name="problem"/> says what must be corrected first.</summary>
        public EnvironmentSettings Result(out string problem)
        {
            var problems = _settings.Validate();
            problem = problems.Count == 0 ? null : string.Join("\n", problems);
            return _settings;
        }

        private void Show(EnvironmentSettings settings)
        {
            _loading = true;
            _settings = settings;
            _settings.EnsureStates();
            // The stand-in must not be edited: saving it would not keep the edits, and replacing the original is the user's decision.
            _body.IsEnabled = _enabled.IsEnabled = settings.UnreadableText == null;
            _unreadable.Visibility = settings.UnreadableText == null ? Visibility.Collapsed : Visibility.Visible;
            _enabled.IsChecked = settings.Enabled;
            _name.IsChecked = settings.ShowEnvironment;
            _server.IsChecked = settings.ShowServer;
            _database.IsChecked = settings.ShowDatabase;
            _status.IsChecked = settings.ShowStatus;
            _position.SelectedIndex = Math.Max(0, Array.FindIndex(Positions, p => p.Value == settings.Position));
            _style.SelectedIndex = Math.Max(0, Array.FindIndex(Styles, p => p.Value == settings.Style));
            _height.SelectedIndex = Math.Min(Math.Max(0, settings.BarHeight - EnvironmentSettings.MinBarHeight), _height.Items.Count - 1);
            FillLists();
            _loading = false;
            Changed();
        }

        private void Changed()
        {
            if (!_loading) Guard("environment display", ApplyDisplay);
        }

        private void ApplyDisplay()
        {
            _settings.Enabled = _enabled.IsChecked == true;
            _settings.ShowEnvironment = _name.IsChecked == true;
            _settings.ShowServer = _server.IsChecked == true;
            _settings.ShowDatabase = _database.IsChecked == true;
            _settings.ShowStatus = _status.IsChecked == true;
            _settings.Position = Positions[Math.Max(0, _position.SelectedIndex)].Value;
            _settings.Style = Styles[Math.Max(0, _style.SelectedIndex)].Value;
            _settings.BarHeight = EnvironmentSettings.MinBarHeight + Math.Max(0, _height.SelectedIndex);
            ShowPreview();
        }

        private void FillLists(int profile = -1, int rule = -1)
        {
            _testResult.Visibility = Visibility.Collapsed;   // it names a rule by its place, which may have changed
            _filling = true;   // the list is empty for a moment: a button disabled then would lose the keyboard focus
            _profiles.Clear();
            foreach (var p in _settings.Profiles) _profiles.Add(new ProfileRow(p));
            _rules.Clear();
            for (int i = 0; i < _settings.Rules.Count; i++) _rules.Add(new RuleRow(_settings.Rules[i], i + 1, _settings.Find(_settings.Rules[i].Environment)));
            if (profile < 0) profile = _settings.Profiles.FindIndex(p => p.IsProduction);
            _profileGrid.SelectedIndex = Math.Min(Math.Max(0, profile), _profiles.Count - 1);
            _ruleGrid.SelectedIndex = Math.Min(rule, _rules.Count - 1);
            _filling = false;
            UpdateRuleButtons();
            ShowPreview();
        }

        /// <summary>A button that would do nothing is disabled, and its tooltip says why.</summary>
        private void UpdateRuleButtons()
        {
            if (_filling) return;
            int index = _ruleGrid.SelectedIndex;
            bool focused = false;
            foreach (var (button, works, tip, whenNot) in _ruleButtons)
            {
                bool enabled = index >= 0 && works(index);
                focused |= button.IsKeyboardFocused && !enabled;
                button.IsEnabled = enabled;
                button.ToolTip = enabled ? tip : index >= 0 ? whenNot : _rules.Count == 0 ? "ยังไม่มี Rule" : "เลือก Rule ในตารางก่อน";
            }
            if (focused) _ruleGrid.Focus();   // e.g. moved to the top with the keyboard
        }

        private void ShowPreview()
        {
            if (_settings == null) return;
            var profile = (_profileGrid.SelectedItem as ProfileRow)?.Profile ?? _settings.Profiles.First();
            // The real drawing code, for a made-up match with the selected environment.
            var sample = new EnvironmentSettings { Enabled = true, Position = _settings.Position, Style = _settings.Style, BarHeight = _settings.BarHeight,
                ShowEnvironment = _settings.ShowEnvironment, ShowServer = _settings.ShowServer, ShowDatabase = _settings.ShowDatabase, ShowStatus = _settings.ShowStatus };
            sample.Profiles.Add(profile);
            sample.Rules.Add(new EnvironmentRule { Environment = profile.Name });
            bool connected = !string.Equals(profile.Name, EnvironmentSettings.Disconnected, StringComparison.OrdinalIgnoreCase);
            var match = new EnvironmentResolver(sample).Resolve("SAMPLE-SERVER", "SampleDb");
            var state = new Connection.QueryWindowState { IsReadable = true, IsConnected = connected, Servers = connected ? new[] { "SAMPLE-SERVER" } : new string[0], Database = connected ? "SampleDb" : null };
            var view = new DockPanel { MinHeight = 48, Opacity = _settings.Enabled && profile.ShowIndicator ? 1 : 0.35 };
            foreach (var (edge, dock) in new[] { (IndicatorPosition.Top, Dock.Top), (IndicatorPosition.Bottom, Dock.Bottom), (IndicatorPosition.Left, Dock.Left) })
            {
                bool bar = sample.ShowsBar(edge), text = sample.ShowsText(edge);
                if (!bar && !text) continue;
                var part = EnvironmentMargin.Build(sample, match, edge, bar, text, state, connected ? "Connected" : "Disconnected");
                DockPanel.SetDock(part, dock);
                view.Children.Add(part);
            }
            view.Children.Add(new TextBlock { Text = "SELECT * FROM dbo.Employee", FontFamily = new FontFamily("Consolas"), Margin = new Thickness(10, 4, 6, 4) });
            _preview.Child = view;
        }

        // ----- Environments -----

        private void AddProfile()
        {
            var profile = new EnvironmentProfile { Name = "", Color = "#8B5CF6" };
            if (!EditProfile(profile, null)) return;
            _settings.Profiles.Add(profile);
            FillLists(_settings.Profiles.Count - 1, _ruleGrid.SelectedIndex);
        }

        private void EditProfile()
        {
            int index = _profileGrid.SelectedIndex;
            if (index < 0) return;
            var edited = _settings.Profiles[index].Clone();
            string oldName = edited.Name;
            if (!EditProfile(edited, oldName)) return;
            _settings.Profiles[index] = edited;
            foreach (var rule in _settings.Rules.Where(r => Same(r.Environment, oldName))) rule.Environment = edited.Name;
            FillLists(index, _ruleGrid.SelectedIndex);
        }

        private bool EditProfile(EnvironmentProfile profile, string oldName)
        {
            var window = new EnvironmentProfileWindow(profile, name => _settings.Profiles.Any(p => Same(p.Name, name) && !Same(p.Name, oldName))) { Owner = Window.GetWindow(this) };
            return window.ShowDialog() == true;
        }

        private void DeleteProfile()
        {
            int index = _profileGrid.SelectedIndex;
            if (index < 0) return;
            string name = _settings.Profiles[index].Name;
            if (EnvironmentSettings.IsBuiltInState(name)) { Tell(name + " ลบไม่ได้ เพราะใช้แสดงเมื่อระบุ Environment ไม่ได้หรือไม่ได้เชื่อมต่อ"); return; }
            int used = _settings.Rules.Count(r => Same(r.Environment, name));
            if (used > 0 && !Ask("มี " + used + " Rule ที่ใช้ " + name + " จะถูกลบไปด้วย ต่อหรือไม่?")) return;
            _settings.Profiles.RemoveAt(index);
            _settings.Rules.RemoveAll(r => Same(r.Environment, name));
            FillLists(index);
        }

        // ----- Rules -----

        private void AddRule()
        {
            var rule = new EnvironmentRule { ServerPattern = _testServer.Text.Trim().Length > 0 ? _testServer.Text.Trim() : "*", Environment = (_profileGrid.SelectedItem as ProfileRow)?.Name };
            if (!EditRule(rule)) return;
            _settings.Rules.Add(rule);
            FillLists(_profileGrid.SelectedIndex, _settings.Rules.Count - 1);
        }

        private void EditRule()
        {
            int index = _ruleGrid.SelectedIndex;
            if (index < 0) return;
            var edited = _settings.Rules[index].Clone();
            if (!EditRule(edited)) return;
            _settings.Rules[index] = edited;
            FillLists(_profileGrid.SelectedIndex, index);
        }

        private bool EditRule(EnvironmentRule rule) =>
            new EnvironmentRuleWindow(rule, _settings.Profiles.Select(p => p.Name).Where(n => !EnvironmentSettings.IsBuiltInState(n)).ToList(), _testServer.Text, _testDatabase.Text)
            { Owner = Window.GetWindow(this) }.ShowDialog() == true;

        private void DeleteRule()
        {
            int index = _ruleGrid.SelectedIndex;
            if (index < 0) return;
            _settings.Rules.RemoveAt(index);
            FillLists(_profileGrid.SelectedIndex, index);
        }

        private void ToggleRule()
        {
            int index = _ruleGrid.SelectedIndex;
            if (index < 0) return;
            _rules[index].Enabled = !_rules[index].Enabled;   // in place: rebuilding the list would lose the focus
        }

        private void Move(int step)
        {
            int index = _ruleGrid.SelectedIndex, target = index + step;
            if (index < 0 || target < 0 || target >= _settings.Rules.Count) return;
            var rule = _settings.Rules[index];
            _settings.Rules.RemoveAt(index);
            _settings.Rules.Insert(target, rule);
            FillLists(_profileGrid.SelectedIndex, target);
        }

        private void Test()
        {
            string server = _testServer.Text.Trim();
            _testResult.Visibility = Visibility.Visible;
            if (server.Length == 0) { _testResult.Text = "ใส่ชื่อ Server ก่อน"; return; }
            var match = new EnvironmentResolver(_settings).Resolve(server, _testDatabase.Text.Trim());
            _testResult.Text = Describe(match);
            if (match.RuleIndex < 0 || match.RuleIndex >= _rules.Count) { _ruleGrid.UnselectAll(); return; }
            _ruleGrid.SelectedIndex = match.RuleIndex;   // the rows carry no number
            _ruleGrid.ScrollIntoView(_ruleGrid.SelectedItem);
        }

        internal static string Describe(EnvironmentMatch match)
        {
            var text = new StringBuilder("ผล: ").Append(match.Name);
            text.Append(match.RuleIndex >= 0 ? " (Rule ที่ " + (match.RuleIndex + 1) + ")" : match.Problem == null ? " (ไม่มี Rule ที่เปิดใช้และตรงกัน)" : "");
            if (match.Conflicts.Count > 0) text.Append("\n⚠ Rule ขัดแย้งกัน: Rule ลำดับถัดไปให้ผลเป็น ").Append(string.Join(", ", match.Conflicts));
            if (match.Problem != null) text.Append("\n⚠ ").Append(match.Problem);
            return text.ToString();
        }

        // ----- Files -----

        private void ShowFilesMenu(FrameworkElement owner)
        {
            var menu = new ContextMenu { PlacementTarget = owner, Placement = PlacementMode.Bottom, HorizontalOffset = -8, VerticalOffset = -6, MinWidth = owner.ActualWidth + 16 };
            menu.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/SqlAssist;component/Search/SearchDropdownTheme.xaml", UriKind.Relative) });
            menu.SetResourceReference(StyleProperty, typeof(ContextMenu));
            foreach (var (text, action) in new (string, Action)[] { ("Import…", Import), ("Export…", Export), ("Restore Defaults", RestoreDefaults) })
            {
                var item = new MenuItem { Header = text };
                item.Click += (s, e) => Guard(text, action);
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        private void Import()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Import Environment Rules", Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > EnvironmentJson.MaxLength) throw new FormatException("ไฟล์ใหญ่เกินไป");
                var imported = EnvironmentJson.Read(File.ReadAllText(dialog.FileName));
                if (!Ask("แทนที่การตั้งค่า Environment ปัจจุบันด้วยไฟล์นี้ (" + imported.Profiles.Count + " Environments, " + imported.Rules.Count + " Rules)?\n\nมีผลเมื่อกดบันทึก")) return;
                Show(imported);
            }
            catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error("Environment import", ex);
                Tell("Import ไม่สำเร็จ การตั้งค่าเดิมไม่เปลี่ยน:\n" + ex.Message);
            }
        }

        private void Export()
        {
            if (_settings.UnreadableText != null) { Tell("ยังไม่มีการตั้งค่าที่อ่านได้ให้ Export"); return; }
            var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Export Environment Rules", Filter = "JSON files (*.json)|*.json", DefaultExt = ".json", FileName = "sqlassist-environments" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try { File.WriteAllText(dialog.FileName, EnvironmentJson.Write(_settings), new UTF8Encoding(false)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("Environment export", ex); Tell("Export ไม่สำเร็จ:\n" + ex.Message); }
        }

        private void RestoreDefaults()
        {
            if (Ask("กลับไปใช้ค่าเริ่มต้น? Environments และ Rules ที่แก้ไว้จะหายไปเมื่อกดบันทึก")) Show(EnvironmentSettings.CreateDefault());
        }

        // ----- Building blocks -----

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        private bool Ask(string text) => MessageBox.Show(Window.GetWindow(this), text, Caption, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK;
        private void Tell(string text) => MessageBox.Show(Window.GetWindow(this), text, Caption, MessageBoxButton.OK, MessageBoxImage.Warning);

        private static UIElement Title(string text, string note = null)
        {
            var line = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
            line.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 8, 0) });
            if (note != null) line.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Bottom });
            return line;
        }

        /// <summary>A text box that says what goes in it while it is empty.</summary>
        private static UIElement WithHint(TextBox box, string hint, string name)
        {
            box.Height = box.MinHeight = 30;
            box.Padding = new Thickness(8, 0, 8, 0);
            AutomationProperties.SetName(box, name);
            var text = new TextBlock { Text = hint, IsHitTestVisible = false, Opacity = 0.65, Margin = new Thickness(11, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            box.TextChanged += (s, e) => text.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var both = new Grid { Margin = new Thickness(0, 0, 6, 6) };
            both.Children.Add(box);
            both.Children.Add(text);
            return both;
        }

        /// <summary>The tooltip has what the columns leave out or cut off.</summary>
        private static Style RowStyle()
        {
            var style = new Style(typeof(DataGridRow));
            style.Setters.Add(new Setter(ToolTipProperty, new Binding("Tip")));
            return style;
        }

        private static void DimWhenOff(IEnumerable<DataGridColumn> columns, string path)
        {
            var cell = new Style(typeof(DataGridCell));
            var off = new DataTrigger { Binding = new Binding(path), Value = false };
            off.Setters.Add(new Setter(OpacityProperty, 0.65));
            cell.Triggers.Add(off);
            foreach (var column in columns) column.CellStyle = cell;
        }

        private static bool OnRow(DataGrid grid, MouseButtonEventArgs e) => e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(grid, source) != null && !InCheckBox(source);

        /// <summary>Two quick clicks on a row's check box turn it on and off; they are not a double click on the row.</summary>
        private static bool InCheckBox(DependencyObject source)
        {
            for (; source is Visual; source = VisualTreeHelper.GetParent(source))
                if (source is CheckBox) return true;
            return false;
        }

        private static UIElement Buttons(params (string Text, Action Action)[] buttons)
        {
            var panel = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var (text, action) in buttons) panel.Children.Add(HistoryOptionsPage.Button(text, action));
            return panel;
        }

        private static DataGrid List(System.Collections.IEnumerable items)
        {
            var grid = new DataGrid
            {
                ItemsSource = items, AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false, CanUserSortColumns = false,
                CanUserReorderColumns = false, SelectionMode = DataGridSelectionMode.Single, HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.None, BorderThickness = new Thickness(1), RowBackground = Brushes.Transparent, MaxHeight = 270, RowHeight = 24,
            };
            grid.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            grid.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            grid.SetResourceReference(BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            var header = new Style(typeof(DataGridColumnHeader));
            header.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowBackgroundBrushKey)));
            header.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowTextBrushKey)));
            header.Setters.Add(new Setter(BorderBrushProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowBorderBrushKey)));
            header.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
            header.Setters.Add(new Setter(PaddingProperty, new Thickness(6, 2, 6, 2)));
            grid.ColumnHeaderStyle = header;
            // The page scrolls, not a list that cannot scroll any further.
            grid.PreviewMouseWheel += (s, e) =>
            {
                if (!(VisualTreeHelper.GetChildrenCount(grid) > 0 && Find<ScrollViewer>(grid) is ScrollViewer own) || own.ScrollableHeight > 0) return;
                e.Handled = true;
                (grid.Parent as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
            };
            return grid;
        }

        private static T Find<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T found) return found;
                var deeper = Find<T>(child);
                if (deeper != null) return deeper;
            }
            return null;
        }

        private static DataGridColumn Text(string title, string path, DataGridLength width)
        {
            var text = new Style(typeof(TextBlock));
            text.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            text.Setters.Add(new Setter(MarginProperty, new Thickness(3, 0, 3, 0)));
            text.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
            return new DataGridTextColumn { Header = title, Binding = new Binding(path) { Mode = BindingMode.OneWay }, Width = width, ElementStyle = text };
        }

        private DataGridColumn OnOff()
        {
            var box = new FrameworkElementFactory(typeof(CheckBox));
            box.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(RuleRow.Enabled)) { Mode = BindingMode.OneWay });
            box.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(RuleRow.SwitchName)) { Mode = BindingMode.OneWay });
            box.SetValue(MinHeightProperty, 22.0);
            box.SetValue(FocusableProperty, false);   // the arrow keys stay with the rows; Space switches the selected one
            box.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            box.SetValue(ToolTipProperty, "เปิด / ปิด Rule นี้ (หรือเลือกแถวแล้วกด Space)");
            box.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => Guard("rule", () =>
            {
                if (!((s as FrameworkElement)?.DataContext is RuleRow row)) return;
                _ruleGrid.SelectedItem = row;
                row.Enabled = !row.Enabled;
                ((CheckBox)s).GetBindingExpression(ToggleButton.IsCheckedProperty)?.UpdateTarget();
            })));
            return new DataGridTemplateColumn { Header = "เปิดใช้", Width = 56, CellTemplate = new DataTemplate { VisualTree = box } };
        }

        private static DataGridColumn Badge(DataGridLength width)
        {
            var badge = new FrameworkElementFactory(typeof(ContentPresenter));
            badge.SetBinding(ContentPresenter.ContentProperty, new Binding("Badge") { Mode = BindingMode.OneWay });
            badge.SetValue(MarginProperty, new Thickness(3, 1, 3, 1));
            badge.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Left);
            return new DataGridTemplateColumn { Header = "Environment", Width = width, CellTemplate = new DataTemplate { VisualTree = badge } };
        }

        /// <summary>The badge shows the label, which may be cut off in the table.</summary>
        private static string NameAndLabel(string name, EnvironmentProfile profile) => profile == null || profile.DisplayName == name ? name : name + " (" + profile.DisplayName + ")";

        private sealed class ProfileRow
        {
            public ProfileRow(EnvironmentProfile profile) { Profile = profile; Badge = EnvironmentUi.Badge(profile.DisplayName, profile.Color); }
            public EnvironmentProfile Profile { get; }
            public object Badge { get; }
            public string Name => Profile.Name;
            public string Production => Profile.IsProduction ? "✔" : "";
            public bool Shown => Profile.ShowIndicator;
            public string Tip => NameAndLabel(Profile.Name, Profile) + ", สี " + Profile.Color + (Profile.IsProduction ? ", Production" : "") + (Shown ? "" : ", ไม่แสดงแถบสีในหน้า query");
            public override string ToString() => Tip;   // screen readers
        }

        private sealed class RuleRow : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler PropertyChanged;
            private readonly EnvironmentRule _rule;
            private readonly EnvironmentProfile _profile;
            public RuleRow(EnvironmentRule rule, int priority, EnvironmentProfile profile)
            {
                _rule = rule; _profile = profile; Priority = priority;
                Badge = EnvironmentUi.Badge(profile?.DisplayName ?? rule.Environment ?? "?", profile?.Color);
            }
            public int Priority { get; }
            public object Badge { get; }
            public string Server => (_rule.ServerField == ServerField.InstanceName ? "Instance " : "") + Pattern(_rule.ServerKind, _rule.ServerPattern);
            public string Database => Pattern(_rule.DatabaseKind, _rule.DatabasePattern);
            public bool Enabled
            {
                get => _rule.Enabled;
                set { _rule.Enabled = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled))); }
            }
            public string Tip => ToString();
            public string SwitchName => "เปิดใช้ Rule " + Priority;
            public override string ToString() => "Rule " + Priority + ": " + NameAndLabel(_rule.Environment, _profile) + ", Server " + Server + ", Database " + Database;   // screen readers
            private static string Pattern(PatternKind kind, string pattern) => string.IsNullOrWhiteSpace(pattern) ? "*" : kind == PatternKind.Wildcard ? pattern : kind + ": " + pattern;
        }
    }
}
