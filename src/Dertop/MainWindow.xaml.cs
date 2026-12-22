using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Dertop.Core;
using static Dertop.Lang;

namespace Dertop
{
    /// <summary>The "İstif" screen. Texts and measures come from the design notes.</summary>
    public partial class MainWindow : Window
    {
        private Organizer _organizer;
        private readonly TileField _tiles;
        private readonly List<Item> _done = new List<Item>(); // of this run, retries included
        private volatile int _moved;
        private RadioButton _place;
        private string _folder; // when another folder is chosen
        private bool _choosing;
        private Action _show; // draws the present screen again, in the new language

        public MainWindow()
        {
            InitializeComponent();
            SetTexts();
            _tiles = new TileField(Field);
            _organizer = CreateOrganizer();
            ShowReady(null);
        }

        private void SetTexts()
        {
            // The icon shows the language in use, its name and tip say what a click does.
            LanguageButton.Content = Categories.Turkish ? "TR" : "EN";
            LanguageButton.ToolTip = T("English", "Türkçe");
            AutomationProperties.SetName(LanguageButton, T("English", "Türkçe"));
            Minimize.SetValue(AutomationProperties.NameProperty, T("Küçült", "Minimize"));
            Quit.SetValue(AutomationProperties.NameProperty, T("Kapat", "Close"));
            Places.SetValue(AutomationProperties.NameProperty, T("Düzenlenecek yer", "Folder to tidy"));
            DesktopPlace.Content = T("Masaüstü", "Desktop");
            DownloadsPlace.Content = T("İndirilenler", "Downloads");
            if (_folder == null) OtherPlace.Content = T("Klasör seç…", "Choose…");
        }

        private void OnLanguage(object sender, RoutedEventArgs e)
        {
            Switch();
            var done = _done.Select(i => new Item(i.Path, _organizer.CategoryOf(i.Path), i.Folder)).ToList();
            _done.Clear();
            _done.AddRange(done);
            SetTexts();
            _show();
        }

        private bool IsDownloads => _place == DownloadsPlace;

        private string ReadError =>
            _place == OtherPlace ? T("Klasör okunamadı.", "Could not read the folder.")
            : IsDownloads ? T("İndirilenler okunamadı.", "Could not read Downloads.")
            : T("Masaüstü okunamadı.", "Could not read the desktop.");

        private Organizer CreateOrganizer()
        {
#if DEBUG
            // Development runs never touch the real folders.
            var root = Environment.GetEnvironmentVariable("DERTOP_TEST_ROOT")
                ?? throw new InvalidOperationException("DERTOP_TEST_ROOT is not set");
            if (_place == OtherPlace) return new Organizer(_folder, null, Path.Combine(root, "journal-" + Organizer.Key(_folder)));
            return IsDownloads
                ? new Organizer(Path.Combine(root, "Downloads"), null, Path.Combine(root, "journal-downloads"), true)
                : new Organizer(Path.Combine(root, "Masaüstü"), Path.Combine(root, "Ortak"), Path.Combine(root, "journal"));
#else
            if (_place == OtherPlace) return Organizer.For(_folder);
            return IsDownloads ? Organizer.Downloads() : Organizer.Desktop();
#endif
        }

        private void OnPlaceChosen(object sender, RoutedEventArgs e)
        {
            _place = (RadioButton)sender;
            if (_tiles == null || _choosing) return; // set from the markup, or put back after "cancel"
            _organizer = CreateOrganizer();
            ShowReady(null);
        }

        // Comes twice for one click (checked, then clicked), and again on a click when it is already chosen.
        private void OnOtherPlace(object sender, RoutedEventArgs e)
        {
            if (_choosing) return;
            _choosing = true;
            Dispatcher.BeginInvoke(new Action(ChooseFolder));
        }

        private void ChooseFolder()
        {
            try
            {
                var path = PickFolder();
                if (path == null)
                {
                    _place.IsChecked = true;
                    return;
                }
                _place = OtherPlace;
                var name = Path.GetFileName(path.TrimEnd('\\'));
                OtherPlace.Content = new TextBlock { Text = name == "" ? path : name, TextTrimming = TextTrimming.CharacterEllipsis };
                OtherPlace.ToolTip = path;
                AutomationProperties.SetName(OtherPlace, path);
                _folder = path;
                _organizer = CreateOrganizer();
                ShowReady(null);
            }
            finally { _choosing = false; }
        }

        private string PickFolder()
        {
#if DEBUG
            if (Environment.GetEnvironmentVariable("DERTOP_TEST_PICK") is string test) return test;
#endif
            return FolderPicker.Show(new WindowInteropHelper(this).Handle, T("Düzenlenecek klasörü seç", "Choose a folder to organize"));
        }

        // ---- States ----

        private void ShowReady(string note)
        {
            _show = () => ShowReady(null);
            Scan scan;
            try
            {
                if (_place == OtherPlace && Organizer.IsProtected(_folder))
                {
                    Header(T("Burası olmaz.", "Not here."), null, T("Bu klasör düzenlenmez.", "This folder is left alone."));
                    Footer(null, T("Windows'a, bir programa ya da projeye ait. Dosyaları taşınırsa çalışmayabilir.", "It belongs to Windows, a program or a project, which could stop working."));
                    _tiles.Clear();
                    Buttons(Primary(T("Başka klasör seç", "Choose another"), () => OnOtherPlace(null, null)));
                    return;
                }
                scan = _organizer.Scan();
            }
            catch (Exception e) when (IsDiskError(e))
            {
                ShowError(ReadError, e, false);
                return;
            }

            _done.Clear();
            Footer(null, note);
            // Also offered after a restart, so an interrupted run can be put back.
            var undo = _organizer.CanUndo ? Secondary(T("Geri Al", "Undo"), Undo) : null;
            if (scan.Items.Count == 0)
            {
                Header(T("Derli toplu.", "All tidy."), null, T("Düzenlenecek dosya yok.", "Nothing to organize."));
                _tiles.ShowEmpty();
                Buttons(undo, Secondary(T("Yeniden tara", "Scan again"), () => ShowReady(null)));
                return;
            }
            Header(scan.Items.Count.ToString(), null, T("dosya düzenlenecek", scan.Items.Count == 1 ? "file to organize" : "files to organize"));
            _tiles.ShowScattered(Counts(scan.Items));
            AutomationProperties.SetName(Field, T($"{scan.Items.Count} dağınık dosya", $"{Files(scan.Items.Count)} scattered around"));
            Buttons(undo, Primary(T("Düzenle", "Organize"), () => Organize(false)));
        }

        private async void Organize(bool retry)
        {
            List<Item> items;
            try { items = _organizer.Scan().Items; }
            catch (Exception e) when (IsDiskError(e))
            {
                ShowError(ReadError, e, false);
                return;
            }
            if (items.Count == 0 && !retry) { ShowReady(null); return; }

            var result = await Run(T("Düzenleniyor", "Organizing"), Counts(items), false,
                report => _organizer.Organize(report, retry));
            if (result == null) return;
            _done.AddRange(result.Done);
            ShowDone(result);
        }

        private void ShowDone(Result result)
        {
            _show = () => ShowDone(result);
            var problems = result.Stays.Where(s => IsProblem(s.Reason)).ToList();
            var stayed = result.Stays.Count - problems.Count;
            Header(_done.Count.ToString(), null, T("dosya düzenlendi", _done.Count == 1 ? "file organized" : "files organized"));
            ShowSorted(_done, problems, OpenFolder);

            var undo = _done.Count > 0 ? Secondary(T("Geri Al", "Undo"), Undo) : null;
            if (problems.Count == 0)
            {
                Footer(stayed == 0 ? null : T($"{stayed} öğe yerinde kaldı", $"{Items(stayed)} left in place"),
                    stayed == 0 ? null : IsDownloads
                        ? T("Klasörlere, programlara ve süren indirmelere dokunulmaz.", "Folders, scripts and running downloads are not touched.")
                        : _place == OtherPlace
                        ? T("Klasör, program ve yarım inen dosyalara dokunulmaz.", "Folders, programs and partial files stay.")
                        : T("Klasör, program, yarım inen ve ortak dosyalara dokunulmaz.", "Folders, programs, partial and shared files stay."));
                Buttons(undo);
                return;
            }

            var rest = stayed == 0 ? "" : T($" {stayed} öğe yerinde kaldı.", $" {Items(stayed)} left in place.");
            if (problems.All(p => p.Reason == StayReason.InUse))
                Footer(T($"{problems.Count} dosya açık olduğu için taşınamadı", $"{Files(problems.Count)} could not be moved: in use"), T("Dosyaları kapatıp yeniden deneyin.", "Close them and try again.") + rest);
            else if (problems.All(p => p.Reason == StayReason.NoPermission))
            {
                Footer(T($"Windows {problems.Count} dosya için izin vermedi", $"Windows denied access to {Files(problems.Count)}"), T("Yerlerinde kaldılar.", "Left in place.") + rest);
                Buttons(undo);
                return;
            }
            else Footer(T($"{problems.Count} dosya taşınamadı", $"{Files(problems.Count)} could not be moved"), T("Yerlerinde duruyorlar.", "Left in place.") + rest);
            Buttons(undo, Primary(T("Yeniden dene", "Try again"), () => Organize(true)));
        }

        private async void Undo()
        {
            List<Item> moves;
            try { moves = _organizer.LastRun(); }
            catch (Exception e) when (IsDiskError(e))
            {
                ShowError(T("Geri alma kaydı okunamadı.", "Could not read the undo record."), e, false);
                return;
            }
            var result = await Run(T("Geri alınıyor", "Undoing"), Counts(moves), true, report => _organizer.Undo(report));
            if (result == null) return;
            ShowUndone(result);
        }

        private void ShowUndone(Result result)
        {
            _show = () => ShowUndone(result);
            var problems = result.Stays.Where(s => IsProblem(s.Reason)).ToList();
            var missing = result.Stays.Count - problems.Count;
            if (problems.Count == 0)
            {
                ShowReady(T($"{result.Done.Count} dosya eski yerine kondu.", $"{Files(result.Done.Count)} put back.") +
                    (missing == 0 ? "" : T($" {missing} dosya bulunamadı, silinmiş ya da taşınmış.", $" {Files(missing)} not found: deleted or moved.")));
                return;
            }
            Header(result.Done.Count.ToString(), null, T("dosya geri alındı", result.Done.Count == 1 ? "file put back" : "files put back"));
            ShowSorted(problems.Select(p => new Item(p.Path, _organizer.CategoryOf(p.Path))), problems, null);
            if (problems.All(p => p.Reason == StayReason.NoPermission))
            {
                Footer(T($"Windows {problems.Count} dosya için izin vermedi", $"Windows denied access to {Files(problems.Count)}"), T("Düzenlendikleri klasörde duruyorlar.", "Still in the folders they were moved to."));
                Buttons(Primary(T("Tamam", "OK"), () => ShowReady(null)));
                return;
            }
            Footer(T($"{problems.Count} dosya geri alınamadı", $"{Files(problems.Count)} could not be put back"), T("Dosyaları kapatıp yeniden deneyin.", "Close them and try again."));
            Buttons(Primary(T("Yeniden dene", "Try again"), Undo));
        }

        private void OpenFolder(string category)
        {
            var folder = _done.Last(i => i.Category == category).Folder;
            // The full path: a file of the same name next to this app must not be started instead.
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            if (Directory.Exists(folder)) Process.Start(explorer, $"\"{folder}\"");
        }

        private void ShowError(string text, Exception e, bool offerUndo)
        {
            _show = () => ShowReady(null);
            Header(T("Olmadı.", "Didn't work."), null, text);
            Footer(null, e.Message);
            _tiles.Clear();
            Buttons(offerUndo ? Secondary(T("Geri Al", "Undo"), Undo) : null, Primary(T("Yeniden dene", "Try again"), () => ShowReady(null)));
        }

        private static bool IsDiskError(Exception e) => e is IOException || e is UnauthorizedAccessException;

        private static bool IsProblem(StayReason r) =>
            r == StayReason.InUse || r == StayReason.NoPermission || r == StayReason.Failed;

        private void ShowSorted(IEnumerable<Item> items, List<Stay> problems, Action<string> open)
        {
            var counts = Counts(items);
            _tiles.ShowSorted(counts, problems.Select(p => Path.GetFileName(p.Path)).ToList(), open);
            AutomationProperties.SetName(Field, string.Join(", ",
                counts.Select((n, i) => new { n, name = Categories.All[i] }).Where(c => c.n > 0).Select(c => $"{c.name} {c.n}")));
        }

        private static int[] Counts(IEnumerable<Item> items)
        {
            var byName = items.GroupBy(i => i.Category).ToDictionary(g => g.Key, g => g.Count());
            return Categories.All.Select(c => byName.TryGetValue(c, out var n) ? n : 0).ToArray();
        }

        // ---- Work with its animation ----

        /// <summary>Returns null when the work failed; the error is already on screen then.</summary>
        private async Task<Result> Run(string caption, int[] counts, bool undo, Func<Action<int, int, string>, Result> work)
        {
            var total = counts.Sum();
            Header("0", $" / {total}", caption);
            Footer(null, null);
            Buttons();
            Places.IsEnabled = LanguageButton.IsEnabled = false;
            Track.Visibility = Bar.Visibility = Visibility.Visible;
            Bar.Width = 0;
            _tiles.BeginFlight(counts, undo);

            _moved = 0;
            var job = Task.Run(() => work((i, n, c) => _moved = i));
            var clock = Stopwatch.StartNew();
            while (!job.IsFaulted && !_tiles.Landed)
            {
                var ready = job.IsCompleted ? total : Math.Min(_moved, total);
                var shown = _tiles.Fly(clock.ElapsedMilliseconds, ready, total);
                BigText.Text = shown.ToString();
                Bar.Width = total == 0 ? 352 : 352.0 * shown / total;
                await Task.Delay(15);
            }
            Places.IsEnabled = LanguageButton.IsEnabled = true;
            try { return await job; }
            catch (Exception e) when (IsDiskError(e))
            {
                ShowError(undo ? T("Geri alma yarıda kaldı.", "Undo was interrupted.") : T("Düzenleme yarıda kaldı.", "Organizing was interrupted."), e, _organizer.CanUndo);
                return null;
            }
        }

        // ---- Parts of the screen ----

        private void Header(string big, string of, string caption)
        {
            Track.Visibility = Bar.Visibility = Visibility.Hidden;
            Big.FontSize = char.IsDigit(big[0]) ? 64 : 44;
            BigText.Text = big;
            BigOf.Text = of ?? "";
            Cap.Text = caption;
            AutomationProperties.SetName(Cap, $"{big}{of} {caption}");
            Motion.To(Head, OpacityProperty, 0, 1, 180);
            Motion.To((TranslateTransform)Head.RenderTransform, TranslateTransform.YProperty, 4, 0, 180);
            UIElementAutomationPeer.CreatePeerForElement(Cap)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        private void Footer(string title, string text)
        {
            FootTitle.Text = title;
            FootTitle.Visibility = title == null ? Visibility.Collapsed : Visibility.Visible;
            FootText.Text = text;
        }

        private Button Primary(string text, Action click)
        {
            var b = Make("Primary", text, click);
            b.IsDefault = true;
            b.Loaded += (s, e) => { if (!Places.IsKeyboardFocusWithin) b.Focus(); };
            return b;
        }

        private Button Secondary(string text, Action click) => Make("Secondary", text, click);

        private Button Make(string style, string text, Action click)
        {
            var b = new Button { Content = text, Style = (Style)FindResource(style), Margin = new Thickness(4, 0, 4, 0) };
            b.Click += (s, e) => click();
            return b;
        }

        private void Buttons(params Button[] buttons)
        {
            Actions.Children.Clear();
            foreach (var b in buttons.Where(b => b != null)) Actions.Children.Add(b);
        }

        private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void OnClose(object sender, RoutedEventArgs e) => Close();

        // ---- Windows 11 frame (ignored by Windows 10) ----

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var handle = new WindowInteropHelper(this).Handle;
            int round = 2, border = 0x2C343D; // #3D342C as BGR
            DwmSetWindowAttribute(handle, 33, ref round, sizeof(int));
            DwmSetWindowAttribute(handle, 34, ref border, sizeof(int));
        }
    }
}
