using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualStudio.Shell;
using SqlAssist.Core.History;
using SqlAssist.History;

namespace SqlAssist.Settings
{
    /// <summary>Options › Query History.</summary>
    internal sealed class HistoryOptionsPage : UserControl
    {
        private readonly CheckBox _enabled = Check("เปิดใช้งาน Query History (เก็บ SQL ที่รันไว้ในเครื่องนี้)");
        private readonly TextBox _maxEntries = Number(), _retention = Number(), _maxSize = Number();
        private readonly CheckBox _failed = Check("บันทึก query ที่ล้มเหลว (Save Failed Queries)"), _cancelled = Check("บันทึก query ที่ถูกยกเลิก (Save Cancelled Queries)");
        private readonly TextBox _servers = Names(), _databases = Names();
        private readonly CheckBox _production = Check("ไม่บันทึก query ที่รันบน Production (Exclude Production Environment)");
        private readonly CheckBox _favorites = Check("ไม่ลบรายการโปรดตอนล้างอัตโนมัติ (Protect Favorites)");
        private readonly CheckBox _redact = Check("ปกปิดรหัสผ่านและข้อมูลลับใน SQL (Sensitive Data Redaction)");
        private readonly TextBlock _size = Note("");
        private readonly NumberField[] _numbers;

        public HistoryOptionsPage(QueryHistoryOptions options)
        {
            _enabled.FontWeight = FontWeights.SemiBold;
            _enabled.IsChecked = options.Enabled;
            _maxEntries.Text = options.MaxEntries.ToString(CultureInfo.InvariantCulture);
            _retention.Text = options.RetentionDays.ToString(CultureInfo.InvariantCulture);
            _maxSize.Text = options.MaxSqlKilobytes.ToString(CultureInfo.InvariantCulture);
            _failed.IsChecked = options.SaveFailed;
            _cancelled.IsChecked = options.SaveCancelled;
            _servers.Text = string.Join(Environment.NewLine, options.ExcludedServers);
            _databases.Text = string.Join(Environment.NewLine, options.ExcludedDatabases);
            _production.IsChecked = options.ExcludeProduction;
            _favorites.IsChecked = options.ProtectFavorites;
            _redact.IsChecked = options.RedactSensitiveData;

            _numbers = new[]
            {
                new NumberField("จำนวนรายการสูงสุด", _maxEntries, QueryHistoryOptions.MinEntries, QueryHistoryOptions.MaxEntriesLimit),
                new NumberField("จำนวนวันที่เก็บ", _retention, 1, QueryHistoryOptions.MaxRetentionDays),
                new NumberField("ขนาด SQL สูงสุด", _maxSize, 1, QueryHistoryOptions.MaxSqlKilobytesLimit),
            };

            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(_enabled);
            panel.Children.Add(Note("เก็บ SQL ที่รันพร้อมเวลา Server Database และสถานะ ไว้ที่ " + QueryHistoryService.Store.FilePath +
                " เท่านั้น ไม่ส่งไปที่ AI Provider หรือบริการภายนอกใด และไม่เก็บ connection string, token หรือรหัสผ่านของ connection"));
            var page = panel;
            panel = new StackPanel();   // what only matters while the history is on
            var label = new Style(typeof(TextBlock));
            // A mask, not Opacity: descriptions carry their own, and must stay fainter than the labels.
            label.Triggers.Add(new Trigger { Property = IsEnabledProperty, Value = false, Setters = { new Setter(OpacityMaskProperty, new SolidColorBrush(Color.FromArgb(150, 0, 0, 0))) } });
            panel.Resources.Add(typeof(TextBlock), label);
            panel.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding(nameof(CheckBox.IsChecked)) { Source = _enabled });
            page.Children.Add(panel);
            panel.Children.Add(Line());
            panel.Children.Add(Field("จำนวนรายการสูงสุด (Maximum History Entries)", _maxEntries, _numbers[0].Hint));
            panel.Children.Add(Field("เก็บไว้กี่วัน (Retention Days)", _retention, _numbers[1].Hint));
            panel.Children.Add(Field("ขนาด SQL สูงสุดต่อรายการ (KB)", _maxSize, _numbers[2].Hint));
            panel.Children.Add(Note("SQL ที่ยาวกว่านี้จะเก็บเฉพาะส่วนต้นและทำเครื่องหมายไว้"));
            panel.Children.Add(_favorites);
            panel.Children.Add(Line());
            panel.Children.Add(_failed);
            panel.Children.Add(_cancelled);
            panel.Children.Add(_production);
            panel.Children.Add(Note("ใช้ Environment ที่ติ๊กว่าเป็น Production ในแท็บ Environment Colors ถ้า Rule ขัดแย้งกันหรือตรวจไม่ได้และอาจเป็น Production จะไม่บันทึกเช่นกัน"));
            panel.Children.Add(Field("ไม่บันทึกจาก Server เหล่านี้ (บรรทัดละชื่อ ใช้ * และ ? ได้)", _servers));
            panel.Children.Add(Field("ไม่บันทึกจาก Database เหล่านี้ (บรรทัดละชื่อ ใช้ * และ ? ได้)", _databases));
            panel.Children.Add(Line());
            panel.Children.Add(_redact);
            panel.Children.Add(Note("เปิด: แทนรหัสผ่านที่ตรวจพบด้วย '***' ก่อนเขียนลงไฟล์ ถ้าไม่แน่ใจว่าปกปิดได้ครบจะไม่บันทึก script นั้น\n" +
                "ปิด: script ที่ตรวจพบข้อมูลลับจะไม่ถูกบันทึกเลย\n" +
                "ตรวจไม่พบ: ค่าลับที่ไม่มีชื่อกำกับ เช่น INSERT INTO Users VALUES ('bob', 'รหัส')"));
            panel = page;
            panel.Children.Add(Line());
            panel.Children.Add(_size);
            var buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            buttons.Children.Add(Button("เปิดโฟลเดอร์ที่เก็บ", OpenFolder));
            buttons.Children.Add(Button("ล้างประวัติทั้งหมด…", Clear));
            panel.Children.Add(buttons);
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Loaded += (s, e) => ShowSize();
            // A warning about a field that cannot be used stops nothing (see Validate), so it is not shown either.
            _enabled.Checked += (s, e) => Quietly("history on", () => { foreach (var number in _numbers) number.Check(); });
            _enabled.Unchecked += (s, e) => Quietly("history off", () => { foreach (var number in _numbers) number.Mark(true); });
        }

        /// <summary>Marks the fields that must be corrected and says what is wrong with each; empty when all is well.</summary>
        /// <remarks>While the history is off its fields cannot be corrected, so they stop nothing; <see cref="Apply"/> then keeps the old number.</remarks>
        public List<string> Validate() => _enabled.IsChecked != true ? new List<string>() : _numbers.Where(n => !n.Check()).Select(n => n.Name + " " + n.Range).ToList();

        /// <summary>Puts the caret in the first field that must be corrected.</summary>
        public void FocusProblem()
        {
            var box = _numbers.FirstOrDefault(n => !n.TryRead(out _))?.Box;
            if (box == null) return;
            box.BringIntoView();
            box.Focus();
            box.SelectAll();
        }

        /// <summary>The page as it stands, valid or not, to tell whether anything was changed.</summary>
        public string State() => string.Join("\n", new object[]
        {
            _enabled.IsChecked, _maxEntries.Text, _retention.Text, _maxSize.Text, _failed.IsChecked, _cancelled.IsChecked, _production.IsChecked,
            _favorites.IsChecked, _redact.IsChecked, _servers.Text, "|", _databases.Text,
        });

        /// <summary>Copies the controls into the settings; false (and nothing copied) while <see cref="Validate"/> finds something.</summary>
        public bool Apply(QueryHistoryOptions options)
        {
            bool on = _enabled.IsChecked == true;
            if (!_numbers[0].TryRead(out int entries)) { if (on) return false; entries = options.MaxEntries; }
            if (!_numbers[1].TryRead(out int days)) { if (on) return false; days = options.RetentionDays; }
            if (!_numbers[2].TryRead(out int size)) { if (on) return false; size = options.MaxSqlKilobytes; }
            options.Enabled = _enabled.IsChecked == true;
            options.MaxEntries = entries;
            options.RetentionDays = days;
            options.MaxSqlKilobytes = size;
            options.SaveFailed = _failed.IsChecked == true;
            options.SaveCancelled = _cancelled.IsChecked == true;
            options.ExcludeProduction = _production.IsChecked == true;
            options.ProtectFavorites = _favorites.IsChecked == true;
            options.RedactSensitiveData = _redact.IsChecked == true;
            foreach (var (box, list) in new[] { (_servers, options.ExcludedServers), (_databases, options.ExcludedDatabases) })
            {
                list.Clear();
                list.AddRange(box.Text.Split('\r', '\n').Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
            }
            return true;
        }

        /// <summary>A number with its allowed range beside it; the same line turns into the warning, so nothing moves.</summary>
        private sealed class NumberField
        {
            private readonly int _min, _max;

            public NumberField(string name, TextBox box, int min, int max)
            {
                Name = name; Box = box; _min = min; _max = max;
                Range = "ต้องเป็นตัวเลข " + min.ToString("N0") + " ถึง " + max.ToString("N0");
                Hint = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
                Mark(true);
                box.LostKeyboardFocus += (s, e) => Quietly("number", () => { if (box.IsEnabled) Check(); });   // disabling it takes the focus as well
                box.TextChanged += (s, e) => Quietly("number", () => { if (TryRead(out _)) Mark(true); });
            }

            public string Name { get; }
            public string Range { get; }
            public TextBox Box { get; }
            public TextBlock Hint { get; }

            public bool TryRead(out int value) =>
                int.TryParse(Box.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= _min && value <= _max;

            public bool Check()
            {
                bool ok = TryRead(out _);
                Mark(ok);
                return ok;
            }

            public void Mark(bool ok)
            {
                Hint.Text = ok ? _min.ToString("N0") + " ถึง " + _max.ToString("N0") : "⚠ " + Range;
                Hint.Opacity = ok ? 0.68 : 1;
                Hint.FontWeight = ok ? FontWeights.Normal : FontWeights.SemiBold;
                System.Windows.Automation.AutomationProperties.SetHelpText(Box, Hint.Text);
            }
        }

        private void ShowSize() => Run("Query History: size", async () =>
        {
            var store = QueryHistoryService.Store;
            long bytes = await Task.Run(() => store.SizeInBytes());
            _size.Text = "ขนาดที่ใช้ตอนนี้: " + (bytes < 1024 * 1024 ? (bytes / 1024.0).ToString("N0") + " KB" : (bytes / 1024.0 / 1024.0).ToString("N1") + " MB");
        });

        private void OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(Log.Directory);
                Process.Start(new ProcessStartInfo(Log.Directory) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Error("Query History: open folder", ex);
                Tell("เปิดโฟลเดอร์ไม่สำเร็จ: " + ex.Message);
            }
        }

        private void Clear()
        {
            if (MessageBox.Show(Window.GetWindow(this), "ลบประวัติทั้งหมด รวมรายการโปรด Note และ Tags?\n\nลบทันทีโดยไม่ต้องกดบันทึก และเรียกคืนไม่ได้", "SqlAssist: Query History",
                    MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            Run("Query History: clear", async () =>
            {
                var store = QueryHistoryService.Store;
                await Task.Run(() => store.Clear());
                QueryHistoryService.NotifyChanged();
                ShowSize();
            });
        }

        private void Tell(string text) => MessageBox.Show(Window.GetWindow(this), text, "SqlAssist: Query History", MessageBoxButton.OK, MessageBoxImage.Warning);

        private void Run(string what, Func<Task> action)
        {
#pragma warning disable VSSDK007
            ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                try { await action(); }
                catch (Exception ex)
                {
                    Log.Error(what, ex);
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    _size.Text = "ทำรายการไม่สำเร็จ: " + ex.Message;
                }
            }).FileAndForget("SqlAssist/QueryHistoryOptions");
#pragma warning restore VSSDK007
        }

        // Shared with the Environment Colors page.
        internal static CheckBox Check(string text) => new CheckBox { Content = text, Margin = new Thickness(0, 0, 0, 6) };
        internal static TextBlock Note(string text) => new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gray, FontSize = 11, Margin = new Thickness(0, 2, 0, 10) };
        internal static UIElement Line() => new Separator { Margin = new Thickness(0, 8, 0, 14) };
        internal static Button Button(string text, Action action)
        {
            var button = new Button { Content = text, Height = 30, MinHeight = 30, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 6, 6) };
            button.Click += (s, e) => Guard(text, action);
            return button;
        }
        /// <summary>A handler that fails is logged and told, and leaves the window open with what was entered.</summary>
        internal static void Guard(string what, Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                Log.Error("Options: " + what, ex);
                MessageBox.Show("ทำรายการไม่สำเร็จ: " + ex.Message, "SqlAssist", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        /// <summary>For handlers that run on every key: logged only, a message each time would be worse than the failure.</summary>
        internal static void Quietly(string what, Action action)
        {
            try { action(); }
            catch (Exception ex) { Log.Error("Options: " + what, ex); }
        }
        internal static UIElement Field(string label, FrameworkElement control, UIElement beside = null)
        {
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            row.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
            System.Windows.Automation.AutomationProperties.SetName(control, label);
            if (beside == null) row.Children.Add(control);
            else
            {
                var line = new WrapPanel();
                line.Children.Add(control);
                line.Children.Add(beside);
                row.Children.Add(line);
            }
            return row;
        }
        private static TextBox Number() => new TextBox { Width = 140, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 9, Height = 32, Padding = new Thickness(8, 0, 8, 0) };
        private static TextBox Names() => new TextBox { AcceptsReturn = true, MinHeight = 58, MaxHeight = 120, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, Width = 420, VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
}
