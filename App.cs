using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Windows.Shapes.Rectangle;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("ГОВОРИ!")]
[assembly: AssemblyDescription("Расшифровка аудио и видео")]
[assembly: AssemblyFileVersion("1.5.1.0")]

namespace Govori
{
    public sealed class Job : INotifyPropertyChanged
    {
        private UiMessage label;
        private string error;
        public string Id { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }
        public string Model { get; set; }
        public decimal? Cost { get; set; }
        public bool FromMicrophone { get; set; }
        [ScriptIgnore] public bool IsLiveCapture { get; set; }
        [ScriptIgnore] public string Marker { get { return FromMicrophone ? "●" : "≋"; } }
        public string Label { get { return label == null ? null : label.ToString(); } set { SetLabel(value); } }
        public string Error { get { return Diagnostic.Display(error); } set { error = value; Changed("Error"); } }
        internal string RawError { get { return error; } }
        internal void SetLabel(string text, params object[] args) { label = new UiMessage(text, args); Changed("Label"); }
        internal void LanguageChanged() { Changed("Label"); Changed("Error"); }
        public event PropertyChangedEventHandler PropertyChanged;
        private void Changed(string property) { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(property)); }
    }

    internal static class Program
    {
        [STAThread]
        public static void Main(string[] files)
        {
            using (var mutex = new Mutex(false, @"Local\Govori.WhisperDnd"))
            {
                bool owned;
                try { owned = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { owned = true; }
                if (!owned)
                {
                    UiLanguage.Load(Path.Combine(Desktop.DefaultDataDirectory, "ui-language.txt"));
                    MessageBox.Show(UiLanguage.Text("ГОВОРИ! уже запущено. Перетащите файлы в открытое окно."), UiLanguage.AppName);
                    return;
                }
                try
                {
                    var app = new Application();
                    var window = new Desktop(files);
                    app.Run(window.Window);
                }
                catch (Exception error)
                {
                    var failure = error as Diagnostic ?? new Diagnostic("APP-STARTUP", "ГОВОРИ! не смогло открыть окно или продолжить работу. Перезапустите приложение. Если сбой повторится, скопируйте сообщение сочетанием Ctrl+C.", Diagnostic.Details(error));
                    MessageBox.Show(Diagnostic.Display(failure.Message), UiLanguage.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }

    internal sealed class Desktop
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private static readonly Brush DropPaper = MakeBrush("#F1EBDB");
        private static readonly Brush Ink = MakeBrush("#181715");
        private static readonly Brush Lime = MakeBrush("#DAF85A");
        private static readonly Brush Pink = MakeBrush("#FFC2DD");
        private static readonly Brush RecordingPink = MakeBrush("#FFA3BC");
        private static readonly int[] WaveHeights = { 5, 10, 16, 27, 16, 10, 21, 15, 6 };
        private readonly ObservableCollection<Job> queue = new ObservableCollection<Job>();
        private readonly ObservableCollection<Job> history = new ObservableCollection<Job>();
        private readonly ObservableCollection<Job> recordings = new ObservableCollection<Job>();
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly string data;
        private readonly List<Rectangle> bars = new List<Rectangle>();
        private readonly Stopwatch motionTime = new Stopwatch();
        private readonly DispatcherTimer animation;
        private readonly DispatcherTimer recordTimer;
        private readonly Stopwatch recordClock = new Stopwatch();
        private readonly IdleMascot idleMascot;
        private readonly CassetteFilm film = new CassetteFilm();
        private CancellationTokenSource stop;
        private MicrophoneRecording microphone;
        private bool stoppingRecording, closeAfterRecording;
        private CloudModel[] models = new CloudModel[0];
        private bool closing;
        private bool cloudBusy;
        private bool cloudLoaded;
        private UiMessage cloudStatus;
        private UiMessage footer = new UiMessage("Временное аудио хранится только в памяти");
        private string hero = "ГОТОВ К РАБОТЕ";
        private string progressName = "Ход распознавания";
        private string statusDiagnostic;
        private string cloudDiagnostic;
        private GpuInfo gpu;
        private Task<GpuInfo> gpuTask;
        private string historyPath { get { return Path.Combine(data, "history"); } }
        private string queuePath { get { return Path.Combine(data, "queue"); } }
        private string recordingsPath { get { return Path.Combine(data, "recordings"); } }
        private string keyPath { get { return Path.Combine(data, "openai.dpapi"); } }
        private string languagePath { get { return Path.Combine(data, "ui-language.txt"); } }
        internal static string DefaultDataDirectory
        { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Govori"); } }
        internal Window Window { get; private set; }

        internal Desktop(string[] files, string dataDirectory = null)
        {
            data = dataDirectory ?? DefaultDataDirectory;
            UiLanguage.Load(languagePath);
            Window = (Window)Load("Main.xaml");
            UiLanguage.Apply(Window);
            Window.Icon = LogoImage(64);
            Get<ContentControl>("HeaderLogo").Content = Load("Logo.xaml");
            idleMascot = new IdleMascot(film);
            Get<ContentControl>("MascotHost").Content = new Viewbox
            { Child = film, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            foreach (int height in WaveHeights)
            {
                var bar = new Rectangle { Width = 4, Height = height, Fill = Ink, RadiusX = 1.5, RadiusY = 1.5 };
                Canvas.SetLeft(bar, bars.Count * 8 + 1);
                Canvas.SetTop(bar, (30 - bar.Height) / 2);
                Get<Canvas>("Wave").Children.Add(bar);
                bars.Add(bar);
            }
            animation = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(42) };
            animation.Tick += (s, e) => Animate();
            recordTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            recordTimer.Tick += (s, e) => RefreshRecordingTime();

            var languageMenu = Get<Button>("UiLanguageButton");
            languageMenu.Click += (s, e) =>
            {
                languageMenu.ContextMenu.PlacementTarget = languageMenu;
                languageMenu.ContextMenu.IsOpen = true;
            };
            foreach (MenuItem item in languageMenu.ContextMenu.Items)
                item.Click += (s, e) => ChangeInterfaceLanguage((string)((MenuItem)s).Tag);
            RefreshLanguageMenu();
            Get<Button>("MinButton").Click += (s, e) => Window.WindowState = WindowState.Minimized;
            Get<Button>("MaxButton").Click += (s, e) => Window.WindowState = Window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            Get<Button>("CloseButton").Click += (s, e) => Window.Close();
            Get<Button>("OpenButton").Click += (s, e) => PickFiles();
            Get<Grid>("DropBox").MouseLeftButtonUp += (s, e) => PickFiles();
            Get<Grid>("DropBox").KeyDown += (s, e) => { if (e.Key == Key.Space || e.Key == Key.Enter) { PickFiles(); e.Handled = true; } };
            Window.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control) { PickFiles(); e.Handled = true; }
            };
            Window.PreviewDragOver += OnDrag;
            Window.PreviewMouseMove += (s, e) => { if (stop == null && microphone == null) idleMascot.PointAt(e.GetPosition(film)); };
            Window.MouseLeave += (s, e) => { if (stop == null && microphone == null) idleMascot.PointAt(null); };
            Window.DragLeave += (s, e) => BrushDrop(false);
            Window.PreviewDrop += OnDrop;
            Window.Closing += OnClose;
            Get<RadioButton>("QueueTab").Checked += (s, e) => RefreshList();
            Get<RadioButton>("DoneTab").Checked += (s, e) => RefreshList();
            Get<RadioButton>("RecordingsTab").Checked += (s, e) => RefreshList();
            Get<RadioButton>("GpuMode").Checked += (s, e) => RefreshMode();
            Get<RadioButton>("ApiMode").Checked += async (s, e) => { RefreshMode(); if (!cloudLoaded) await ReloadModels(false); };
            Get<Button>("GpuSetup").Click += async (s, e) => ShowGpu(await EnsureGpu());
            Window.Loaded += async (s, e) => { ResumeIdle(); await EnsureGpu(); };
            Get<ComboBox>("ApiModels").SelectionChanged += (s, e) => Refresh();
            Get<ListBox>("JobsList").SelectionChanged += (s, e) => Refresh();
            Get<ListBox>("JobsList").MouseDoubleClick += (s, e) => { if (IsDone && HasText(Selected)) ViewText(); };
            Get<Button>("SettingsButton").Click += async (s, e) => { if (EditKey()) await ReloadModels(true); };
            Get<Button>("RunButton").Click += async (s, e) => await RunQueue();
            Get<Button>("RecordButton").Click += async (s, e) => await RecordAudio();
            Get<Button>("StopRecordingButton").Click += (s, e) => StopRecording();
            Get<Button>("SaveRecordingButton").Click += (s, e) => SaveRecording();
            Get<ListBox>("JobsList").AddHandler(Button.ClickEvent, new RoutedEventHandler(TrashClicked), true);
            Get<Button>("ErrorButton").Click += (s, e) => ShowDiagnostic(Selected.RawError);
            Get<Button>("StatusError").Click += (s, e) => ShowDiagnostic(statusDiagnostic);
            Get<Button>("ViewButton").Click += (s, e) => ViewText();
            Get<Button>("SaveButton").Click += (s, e) => SaveText();
            try { LoadHistory(); }
            catch (Exception error)
            {
                SetFailure(Diagnostic.FileOperation("HISTORY-READ", "Не удалось прочитать историю.", error,
                    "Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\history.").Message);
            }
            Clean();
            LoadQueue();
            try { LoadRecordings(); }
            catch (Exception error)
            {
                SetFailure(Diagnostic.FileOperation("MIC-LIST", "Не удалось открыть сохранённые записи.", error,
                    "Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\recordings.").Message);
            }
            RefreshList();
            AddFiles(files);
        }

        private static object Load(string resource)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                return XamlReader.Load(stream);
        }

        internal static BitmapSource LogoImage(int size)
        {
            var logo = (Viewbox)Load("Logo.xaml");
            logo.Measure(new Size(size, size));
            logo.Arrange(new Rect(0, 0, size, size));
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(logo);
            return bitmap;
        }

        private T Get<T>(string name) where T : class { return (T)Window.FindName(name); }
        private Job Selected { get { return Get<ListBox>("JobsList").SelectedItem as Job; } }
        private bool IsQueue { get { return Get<RadioButton>("QueueTab").IsChecked == true; } }
        private bool IsDone { get { return Get<RadioButton>("DoneTab").IsChecked == true; } }
        private bool IsRecordings { get { return Get<RadioButton>("RecordingsTab").IsChecked == true; } }
        private ObservableCollection<Job> VisibleJobs { get { return IsQueue ? queue : IsRecordings ? recordings : history; } }
        private bool IsApi { get { return Get<RadioButton>("ApiMode").IsChecked == true; } }
        private bool HasText(Job job) { return job != null && File.Exists(TextPath(job)); }
        private string TextPath(Job job) { return Path.Combine(historyPath, job.Id + ".txt"); }
        private string RecordPath(Job job) { return Path.Combine(historyPath, job.Id + ".json"); }
        private string QueuedJobPath(Job job) { return Path.Combine(queuePath, job.Id + ".json"); }
        private static Brush MakeBrush(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
        private void RefreshLanguageMenu()
        {
            var button = Get<Button>("UiLanguageButton");
            button.Content = UiLanguage.Current.ToUpperInvariant() + " ▾";
            foreach (MenuItem item in button.ContextMenu.Items)
                item.IsChecked = (string)item.Tag == UiLanguage.Current;
        }

        private void ChangeInterfaceLanguage(string language)
        {
            if (language != UiLanguage.Current)
            {
                UiLanguage.Select(language);
                UiLanguage.Apply(Window);
                foreach (Job job in queue.Concat(history).Concat(recordings)) job.LanguageChanged();
                foreach (CloudModel model in models) model.LanguageChanged();
                RefreshList();
                RefreshGpuButton();
                SetHero(hero);
                SetProgressName(progressName);
                RefreshFooter();
                try { Store.Write(languagePath, Utf8.GetBytes(language)); }
                catch (Exception error)
                {
                    ShowDiagnostic(new Diagnostic("UI-LANGUAGE-SAVE", "Выбранный язык действует до закрытия приложения. Не удалось сохранить настройку Windows.", Diagnostic.Details(error)).Message);
                }
            }
            RefreshLanguageMenu();
        }

        private void SetStatus(string format, params object[] args) { SetStatus(new UiMessage(format, args)); }

        private void SetStatus(UiMessage message)
        {
            footer = message;
            statusDiagnostic = null;
            RefreshFooter();
        }

        private void SetFailure(string message)
        {
            statusDiagnostic = message;
            RefreshFooter();
        }

        private void RefreshFooter()
        {
            string display = statusDiagnostic == null ? footer.ToString() :
                Diagnostic.Display(Diagnostic.Summary(statusDiagnostic)).Replace('\n', ' ');
            Get<TextBlock>("FooterStatus").Text = display;
            Get<TextBlock>("FooterStatus").ToolTip = display;
            Get<Button>("StatusError").Visibility = statusDiagnostic == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SetHero(string state)
        {
            hero = state;
            Get<TextBlock>("HeroStatus").Text = UiLanguage.Text(state);
        }

        private void SetProgressName(string name)
        {
            progressName = name;
            AutomationProperties.SetName(Get<ProgressBar>("Progress"), UiLanguage.Text(name));
        }

        private void Warn(string message) { MessageBox.Show(Window, UiLanguage.Text(message), UiLanguage.AppName, MessageBoxButton.OK, MessageBoxImage.Information); }

        private void ShowDiagnostic(string message, Window owner = null)
        {
            if (String.IsNullOrWhiteSpace(message)) return;
            string display = Diagnostic.Display(message);
            var panel = new DockPanel { Margin = new Thickness(16) };
            Window dialog = Dialog(UiLanguage.Text("Диагностика · ГОВОРИ!"), 635, 300, panel);
            if (owner != null) dialog.Owner = owner;
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(actions, Dock.Bottom);
            panel.Children.Add(actions);
            Button copy = null;
            copy = DialogButton("Копировать диагностику", () =>
            {
                try { Clipboard.SetText(display); copy.Content = UiLanguage.Text("Скопировано"); }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    MessageBox.Show(dialog, UiLanguage.Text("Буфер обмена занят. Повторите копирование."), UiLanguage.AppName);
                }
            }, Lime);
            actions.Children.Add(copy);
            Button close = DialogButton("Закрыть", dialog.Close);
            close.IsCancel = true;
            actions.Children.Add(close);
            panel.Children.Add(new TextBox { Text = display, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(9) });
            dialog.ShowDialog();
        }

        private void ShowFileFailure(string code, string action, Exception error, string advice, Window owner = null)
        { ShowDiagnostic(Diagnostic.FileOperation(code, action, error, advice).Message, owner); }

        private void RefreshList()
        {
            Get<ListBox>("JobsList").ItemsSource = VisibleJobs;
            Get<StackPanel>("QueueActions").Visibility = IsQueue ? Visibility.Visible : Visibility.Collapsed;
            Get<StackPanel>("DoneActions").Visibility = IsDone ? Visibility.Visible : Visibility.Collapsed;
            Get<StackPanel>("RecordingActions").Visibility = IsRecordings ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("EmptyTitle").Text = UiLanguage.Text(IsQueue ? "ОЧЕРЕДЬ ПУСТА" : IsRecordings ? "ЗАПИСЕЙ НЕТ" : "ИСТОРИЯ ПУСТА");
            Get<TextBlock>("EmptyDetail").Text = UiLanguage.Text(IsQueue ? "Добавьте запись, чтобы начать" :
                IsRecordings ? "Нажмите «Записать звук», чтобы начать" : "Здесь появится готовый текст");
            Refresh();
        }

        private void RefreshMode()
        {
            Get<ComboBox>("ApiModels").Visibility = IsApi ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("GpuSetup").Visibility = IsApi ? Visibility.Collapsed : Visibility.Visible;
            if (microphone == null && !IsApi) SetStatus("Временное аудио хранится только в памяти");
            else if (microphone == null && cloudDiagnostic != null) SetFailure(cloudDiagnostic);
            else if (microphone == null && cloudStatus != null) SetStatus(cloudStatus);
            Refresh();
        }

        private void Refresh()
        {
            bool running = stop != null;
            Job selected = Selected;
            Get<RadioButton>("QueueTab").Content = UiLanguage.Format("Очередь  {0}", queue.Count);
            Get<RadioButton>("DoneTab").Content = UiLanguage.Format("Готовые  {0}", history.Count);
            Get<RadioButton>("RecordingsTab").Content = UiLanguage.Format("Записи  {0}", recordings.Count);
            Get<StackPanel>("EmptyState").Visibility = VisibleJobs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<ListBox>("JobsList").Tag = !running;
            Get<Button>("ErrorButton").Visibility = selected != null && selected.Error != null ? Visibility.Visible : Visibility.Collapsed;
            bool text = IsDone && HasText(selected);
            Get<Button>("ViewButton").IsEnabled = text;
            Get<Button>("SaveButton").IsEnabled = text;
            Get<Button>("RunButton").IsEnabled = running ? !stop.IsCancellationRequested :
                microphone == null && (!IsRecordings || selected != null);
            Get<Button>("RunButton").Content = UiLanguage.Text(running ? "■  Остановить" : "▶  Распознать");
            Get<Button>("RunButton").Background = running ? Pink : Lime;
            Get<Button>("SettingsButton").IsEnabled = !running && !cloudBusy;
            Get<Button>("GpuSetup").IsEnabled = !running;
            Get<RadioButton>("ApiMode").IsEnabled = !running;
            Get<RadioButton>("GpuMode").IsEnabled = !running;
            Get<ComboBox>("Language").IsEnabled = !running;
            Get<ComboBox>("ApiModels").IsEnabled = !running && !cloudBusy && models.Length > 0;
            Get<ProgressBar>("Progress").Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("SaveRecordingButton").IsEnabled = IsRecordings && selected != null && !selected.IsLiveCapture;
            RefreshRecordingPanel();
        }

        private static OpenFileDialog FilePicker()
        {
            return new OpenFileDialog {
                Filter = UiLanguage.Text("Аудио и видео") + "|*.wav;*.mp3;*.m4a;*.mp4;*.mov;*.mkv;*.aac;*.webm;*.ogg;*.opus;*.flac;*.wma;*.avi;*.m4v;*.ts;*.aiff;*.m4b|" +
                    UiLanguage.Text("Все файлы") + "|*.*" };
        }

        private void PickFiles()
        {
            var dialog = FilePicker();
            dialog.Multiselect = true;
            try { if (dialog.ShowDialog(Window) == true) AddFiles(dialog.FileNames); }
            catch (Exception error)
            { ShowFileFailure("AUDIO-PICKER", "Не удалось выбрать исходный файл.", error, "Попробуйте добавить локальный файл через перетаскивание."); }
        }

        private void OnDrag(object sender, DragEventArgs e)
        {
            if (stop == null && microphone == null) idleMascot.PointAt(e.GetPosition(film));
            bool files = e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effects = files ? DragDropEffects.Copy : DragDropEffects.None;
            BrushDrop(files);
            e.Handled = true;
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            BrushDrop(false);
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) AddFiles(e.Data.GetData(DataFormats.FileDrop) as string[]);
            else if (stop == null) SetStatus("Перетащите аудио или видео из Проводника Windows.");
            e.Handled = true;
        }

        private void BrushDrop(bool hover) { Get<Grid>("DropBox").Background = hover ? Lime : DropPaper; }

        private void AddFiles(string[] files)
        {
            if (files == null || files.Length == 0) return;
            int count = 0;
            int unavailable = 0;
            bool saveFailed = false;
            foreach (string path in files)
            {
                if (!File.Exists(path)) { unavailable++; continue; }
                string full = Path.GetFullPath(path);
                if (queue.Any(j => String.Equals(j.Path, full, StringComparison.OrdinalIgnoreCase))) continue;
                Job job = NewJob(full);
                job.FromMicrophone = full.StartsWith(recordingsPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                if (Enqueue(job)) count++;
                else saveFailed = true;
            }
            Get<RadioButton>("QueueTab").IsChecked = true;
            if (stop == null && !saveFailed)
            {
                if (unavailable > 0)
                    SetFailure(new Diagnostic("AUDIO-ADD", "Часть файлов недоступна. Проверьте, что выбрали аудио или видео и файлы скачаны на компьютер.",
                        "Added: " + count + " · Unavailable: " + unavailable).Message);
                else if (count == 0) SetStatus("Эти файлы уже в очереди");
                else SetStatus("Добавлено файлов: {0}", count);
            }
            Refresh();
        }

        private static Job NewJob(string path)
        { return new Job { Id = Guid.NewGuid().ToString("N"), Path = path, Name = Path.GetFileName(path), Label = "В очереди" }; }

        private bool Enqueue(Job job)
        {
            try
            {
                var record = new Job { Id = job.Id, Path = job.Path, Name = job.Name, FromMicrophone = job.FromMicrophone };
                Store.Write(QueuedJobPath(job), Utf8.GetBytes(json.Serialize(record)));
                queue.Add(job);
                return true;
            }
            catch (Exception error)
            {
                SetFailure(Diagnostic.FileOperation("QUEUE-WRITE", "Не удалось сохранить пункт очереди.", error,
                    "Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\queue.").Message);
                return false;
            }
        }

        private void LoadQueue()
        {
            try
            {
                if (!Directory.Exists(queuePath)) return;
                foreach (string file in Directory.EnumerateFiles(queuePath, "*.json").OrderBy(File.GetCreationTimeUtc))
                {
                    string id = Path.GetFileNameWithoutExtension(file);
                    Guid parsed;
                    if (!Guid.TryParseExact(id, "N", out parsed) || history.Any(job => job.Id == id)) continue;
                    try
                    {
                        Job job = json.Deserialize<Job>(File.ReadAllText(file, Utf8));
                        if (job == null || job.Id != id || String.IsNullOrEmpty(job.Name) || !Path.IsPathRooted(job.Path))
                            throw new InvalidDataException("Invalid queue entry · " + Path.GetFileName(file));
                        job.Label = "В очереди";
                        queue.Add(job);
                    }
                    catch (Exception error)
                    {
                        SetFailure(Diagnostic.FileOperation("QUEUE-READ", "Часть очереди не удалось открыть.", error,
                            "Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\queue.").Message);
                    }
                }
            }
            catch (Exception error)
            {
                SetFailure(Diagnostic.FileOperation("QUEUE-READ", "Не удалось открыть очередь.", error,
                    "Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\queue.").Message);
            }
        }

        private string SourceFor(Job job)
        {
            if (File.Exists(job.Path)) return job.Path;
            var dialog = FilePicker();
            dialog.FileName = job.Name;
            dialog.Title = UiLanguage.Text("Укажите исходную запись");
            SetFailure(new Diagnostic("AUDIO-MISSING", "Исходная запись перемещена или недоступна. Укажите, где она находится сейчас.", job.Name).Message);
            try { return dialog.ShowDialog(Window) == true ? dialog.FileName : null; }
            catch (Exception error)
            {
                ShowFileFailure("AUDIO-PICKER", "Не удалось выбрать исходный файл.", error, "Добавьте запись в очередь заново.");
                return null;
            }
        }

        private async Task<GpuInfo> EnsureGpu(bool force = false)
        {
            if (gpuTask != null) return await gpuTask;
            if (gpu != null && !force) return gpu;
            gpuTask = ReadGpu();
            RefreshGpuButton();
            try { gpu = await gpuTask; }
            finally { gpuTask = null; }
            RefreshGpuButton();
            return gpu;
        }

        private void RefreshGpuButton()
        {
            var button = Get<Button>("GpuSetup");
            button.Content = UiLanguage.Text(gpuTask != null ? "Проверка GPU…" : gpu != null && gpu.Ready ? "О видеокарте" : "Настроить GPU");
            button.ToolTip = gpu == null ? null : Diagnostic.Display(gpu.Reason) ?? gpu.Name;
            var radio = Get<RadioButton>("GpuMode");
            radio.Content = gpu == null ? "NVIDIA · GPU" : gpu.ButtonLabel;
            radio.ToolTip = gpu == null ? null : gpu.Name;
        }

        private async Task<GpuInfo> ReadGpu()
        {
            try { return await new Runtime().ProbeGpu(data); }
            catch (OperationCanceledException) { return new GpuInfo(new Diagnostic("GPU-PROBE-TIMEOUT", "Проверка GPU заняла слишком много времени. Нажмите «Проверить снова».").Message); }
            catch (Exception error)
            {
                return new GpuInfo((error as Diagnostic ?? new Diagnostic("GPU-PROBE", "Не удалось проверить видеокарту. Нажмите «Проверить снова».", Diagnostic.Details(error))).Message);
            }
        }

        private void ShowGpu(GpuInfo detected)
        {
            if (closing) return;
            var stack = new StackPanel { Margin = new Thickness(18) };
            Window dialog = Dialog(UiLanguage.Text("Настройка GPU"), 660, 328, stack);
            dialog.ResizeMode = ResizeMode.NoResize;
            var name = new TextBlock { FontWeight = FontWeights.Bold, FontSize = 22, TextWrapping = TextWrapping.Wrap };
            var details = new TextBlock { TextWrapping = TextWrapping.Wrap, MinHeight = 85, Margin = new Thickness(0, 6, 0, 6) };
            stack.Children.Add(name);
            stack.Children.Add(details);
            var links = new WrapPanel { Margin = new Thickness(0, 0, 0, 9) };
            var driver = DialogButton("Драйвер NVIDIA", () => OpenLink("https://www.nvidia.com/en-us/drivers/"));
            var cuda = DialogButton("Скачать CUDA 12", () => OpenLink("https://developer.nvidia.com/cuda-12-9-1-download-archive"), Lime);
            var cudnn = DialogButton("Установить cuDNN 9", () => OpenLink("https://docs.nvidia.com/deeplearning/cudnn/installation/latest/windows.html"), Lime);
            var cards = DialogButton("Совместимые GPU", () => OpenLink("https://developer.nvidia.com/cuda/gpus"));
            foreach (var link in new[] { driver, cuda, cudnn, cards }) links.Children.Add(link);
            stack.Children.Add(links);
            string failure = null;
            var diagnostics = DialogButton("Диагностика", () => ShowDiagnostic(failure, dialog));
            Action<GpuInfo> show = status =>
            {
                name.Text = status.Name ?? "NVIDIA · GPU";
                details.Text = (status.Name == null ? "" : UiLanguage.Format("Compute Capability {0}  ·  Память {1} МБ",
                    status.Capability, status.VideoMemory) + "\n") +
                    (status.Ready ? UiLanguage.Format(status.Cached
                        ? "CUDA и cuDNN загружаются. Модель Whisper {0} уже на диске."
                        : "CUDA и cuDNN загружаются. Модель Whisper {0} скачается при первом нажатии «Распознать».", status.Model)
                        : Diagnostic.Display(status.Reason));
                cuda.Visibility = cudnn.Visibility = status.State == "missing" || status.State == "broken"
                    ? Visibility.Visible : Visibility.Collapsed;
                driver.Visibility = status.Ready ? Visibility.Collapsed : Visibility.Visible;
                failure = status.Failure;
                diagnostics.Visibility = status.Ready ? Visibility.Collapsed : Visibility.Visible;
            };
            show(detected);
            Button recheck = null;
            recheck = DialogButton("Проверить снова", async () =>
            {
                recheck.IsEnabled = false;
                details.Text = UiLanguage.Text("Проверяю драйвер и библиотеки…");
                show(await EnsureGpu(true));
                recheck.IsEnabled = true;
            });
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            tools.Children.Add(recheck);
            tools.Children.Add(diagnostics);
            stack.Children.Add(tools);
            dialog.ShowDialog();
        }

        private void OpenLink(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception error)
            { ShowDiagnostic(new Diagnostic("APP-BROWSER", "Windows не смогла открыть ссылку. Проверьте браузер по умолчанию или скопируйте адрес.", url + "\n" + Diagnostic.Details(error)).Message); }
        }

        private void RefreshRecordingPanel()
        {
            bool recording = microphone != null;
            var startButton = Get<Button>("RecordButton");
            startButton.Visibility = recording ? Visibility.Hidden : Visibility.Visible;
            startButton.IsEnabled = stop == null && !recording;
            Get<Grid>("DropBox").Visibility = recording ? Visibility.Collapsed : Visibility.Visible;
            Get<Border>("RecordingPanel").Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
            Get<Grid>("MascotStatusBar").Background = recording ? RecordingPink : Lime;
            var stopButton = Get<Button>("StopRecordingButton");
            stopButton.IsEnabled = recording && !stoppingRecording;
            if (!recording) return;

            string state = stoppingRecording ? "Сохраняю WAV…" : recordClock.IsRunning ? "ИДЁТ ЗАПИСЬ" : "Подключаю микрофон…";
            Get<TextBlock>("RecordingStatus").Text = UiLanguage.Text(state);
            Get<System.Windows.Shapes.Ellipse>("RecordingDot").Opacity = recordClock.IsRunning ? 1 : .35;
            RefreshRecordingTime();
        }

        private void RefreshRecordingTime()
        {
            TimeSpan elapsed = recordClock.Elapsed;
            Get<TextBlock>("RecordingTime").Text = elapsed.TotalHours >= 1
                ? (int)elapsed.TotalHours + elapsed.ToString(@"\:mm\:ss")
                : elapsed.ToString(@"mm\:ss");
        }

        private async Task RecordAudio()
        {
            if (stop != null) return;
            if (microphone != null)
            {
                StopRecording();
                return;
            }

            var session = new MicrophoneRecording(recordingsPath, UiLanguage.Text("Запись"));
            microphone = session;
            idleMascot.Pause();
            film.SetRecordingFrame(0);
            var live = new Job { Name = UiLanguage.Text("Новая запись"), Label = "Подключаю микрофон…", FromMicrophone = true, IsLiveCapture = true };
            recordings.Insert(0, live);
            Get<RadioButton>("RecordingsTab").IsChecked = true;
            Get<ListBox>("JobsList").SelectedItem = live;
            recordClock.Reset();
            Refresh();
            Get<Button>("StopRecordingButton").Focus();
            try
            {
                SetHero("Подключаю микрофон…");
                SetStatus("Подключаю микрофон…");
                if (await session.Started && !stoppingRecording)
                {
                    recordClock.Restart();
                    recordTimer.Start();
                    if (SystemParameters.ClientAreaAnimation) animation.Start();
                    RefreshRecordingPanel();
                    live.Label = "Идёт запись…";
                    SetHero("ЗАПИСЫВАЮ ЗВУК");
                    SetStatus("Запись с микрофона. Нажмите «Остановить запись», чтобы сохранить WAV.");
                }
                RecordingResult result = await session.Completion;
                Job saved = NewRecording(result.Path);
                recordings[recordings.IndexOf(live)] = saved;
                Get<RadioButton>("RecordingsTab").IsChecked = true;
                Get<ListBox>("JobsList").SelectedItem = saved;
                SetHero("ЗАПИСЬ ГОТОВА");
                SetStatus("Запись сохранена: {0}", Path.GetFileName(result.Path));
                if (result.Warning != null) SetFailure(result.Warning.Message);
            }
            catch (Exception error)
            {
                recordings.Remove(live);
                closeAfterRecording = false;
                SetHero("ЕСТЬ ОШИБКА");
                SetFailure((error as Diagnostic ?? Diagnostic.FileOperation("MIC-SAVE", "Не удалось сохранить запись.", error,
                    "Проверьте свободное место и доступ к папке %LOCALAPPDATA%\\Govori\\recordings.")).Message);
            }
            finally
            {
                recordTimer.Stop();
                animation.Stop();
                recordClock.Reset();
                microphone = null;
                stoppingRecording = false;
                bool restoreFocus = Get<Button>("StopRecordingButton").IsKeyboardFocusWithin;
                Refresh();
                if (restoreFocus) Get<Button>("RecordButton").Focus();
                if (closeAfterRecording) Window.Close();
                else ResumeIdle();
            }
        }

        private void StopRecording()
        {
            if (microphone == null || stoppingRecording) return;
            stoppingRecording = true;
            recordClock.Stop();
            recordTimer.Stop();
            animation.Stop();
            microphone.Stop();
            RefreshRecordingPanel();
            SetHero("Сохраняю WAV…");
            SetStatus("Сохраняю WAV…");
        }

        private static Job NewRecording(string path)
        {
            Job job = NewJob(path);
            job.FromMicrophone = true;
            job.Label = "WAV · микрофон";
            return job;
        }

        private void LoadRecordings()
        {
            if (!Directory.Exists(recordingsPath)) return;
            foreach (string pending in Directory.EnumerateFiles(recordingsPath, "*.wav.pending"))
            {
                Guid id;
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(pending)), "N", out id)) continue;
                try { MicrophoneRecording.Recover(pending, UiLanguage.Text("Восстановленная запись")); }
                catch (Exception error)
                {
                    SetFailure(Diagnostic.FileOperation("MIC-RECOVER", "Не удалось восстановить прерванную запись.", error,
                        "Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\recordings.").Message);
                }
            }
            foreach (string file in Directory.EnumerateFiles(recordingsPath, "*.wav")
                .Where(path => String.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(File.GetLastWriteTimeUtc)) recordings.Add(NewRecording(file));
        }

        private void SaveRecording()
        {
            Job job = Selected;
            if (!IsRecordings || job == null || job.IsLiveCapture) return;
            var dialog = new SaveFileDialog { FileName = job.Name, Filter = "WAV|*.wav", AddExtension = true,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
            try
            {
                if (dialog.ShowDialog(Window) != true) return;
                string target = Path.GetFullPath(dialog.FileName);
                if (target.StartsWith(recordingsPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    ShowDiagnostic(new Diagnostic("MIC-EXPORT-LOCATION", "Выберите папку для экспорта вне внутренней папки записей.").Message);
                    return;
                }
                File.Copy(job.Path, target, true);
                SetStatus("Запись сохранена: {0}", target);
            }
            catch (Exception error)
            {
                ShowFileFailure("MIC-EXPORT", "Не удалось сохранить WAV.", error, "Выберите другую папку или имя файла.");
            }
        }

        private void DeleteRecording(Job job)
        {
            if (MessageBox.Show(Window, UiLanguage.Format("Удалить запись «{0}» из приложения?", job.Name), UiLanguage.Text("Удалить запись"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                File.Delete(job.Path);
                recordings.Remove(job);
                Refresh();
                SetStatus("Запись удалена из приложения");
            }
            catch (Exception error)
            {
                ShowFileFailure("MIC-DELETE", "Не удалось удалить запись.", error, "Проверьте, не открыт ли WAV в другой программе.");
            }
        }

        private void TrashClicked(object sender, RoutedEventArgs e)
        {
            var button = e.OriginalSource as Button;
            Job job = button == null || !Equals(button.Tag, "TrashJob") ? null : button.DataContext as Job;
            if (job == null || job.IsLiveCapture || stop != null) return;
            e.Handled = true;
            if (recordings.Contains(job)) DeleteRecording(job);
            else if (history.Contains(job)) DeleteHistory(job);
            else if (queue.Contains(job))
            {
                try
                {
                    File.Delete(QueuedJobPath(job));
                    queue.Remove(job);
                    Refresh();
                    SetStatus("Пункт удалён из очереди");
                }
                catch (Exception error)
                { ShowFileFailure("QUEUE-DELETE", "Не удалось удалить пункт очереди.", error, "Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\queue."); }
            }
        }

        private async Task RunQueue()
        {
            if (microphone != null || (IsRecordings && Selected == null)) return;
            if (stop != null)
            {
                stop.Cancel();
                SetStatus("Останавливаю распознавание…");
                Refresh();
                return;
            }
            Job previous = IsQueue ? null : Selected;
            if (previous == null && queue.Count == 0) PickFiles();
            if (previous == null && queue.Count == 0) return;
            if (IsApi && cloudBusy) { SetStatus("Загружаю модели OpenAI…"); return; }
            CloudModel model = null;
            string key = null;
            Runtime runtime;
            try
            {
                if (IsApi)
                {
                    key = OpenAiKey();
                    if (!Cloud.ValidKey(key)) { if (EditKey()) await ReloadModels(true); return; }
                    model = Get<ComboBox>("ApiModels").SelectedItem as CloudModel;
                    if (model == null) { await ReloadModels(true); return; }
                }
                else
                {
                    // A live check catches freshly installed libraries and driver changes.
                    var detected = await EnsureGpu();
                    if (stop != null || closing) return;
                    if (!detected.Ready) { ShowGpu(detected); return; }
                }
                runtime = new Runtime();
            }
            catch (Exception error)
            {
                string message = (error as Diagnostic ?? new Diagnostic("JOB-PREPARE", "Не удалось подготовить распознавание. Проверьте настройки выбранного режима и повторите запуск.", Diagnostic.Details(error))).Message;
                SetFailure(message);
                ShowDiagnostic(message);
                return;
            }
            if (microphone != null) return;

            Job[] batch;
            if (previous == null) batch = queue.ToArray();
            else
            {
                string path = SourceFor(previous);
                if (String.IsNullOrEmpty(path)) return;
                Job next = NewJob(path);
                next.FromMicrophone = previous.FromMicrophone;
                if (!Enqueue(next)) return;
                batch = new[] { next };
            }
            string mode = model == null ? "gpu" : "api";
            string language = Convert.ToString(((ComboBoxItem)Get<ComboBox>("Language").SelectedItem).Tag);
            var progress = Get<ProgressBar>("Progress");
            var failures = new List<Job>();
            Job last = null;
            stop = new CancellationTokenSource();
            Get<RadioButton>("QueueTab").IsChecked = true;
            SetHero("РАСПОЗНАЮ РЕЧЬ");
            SetProgressName("Ход распознавания");
            idleMascot.Pause();
            if (SystemParameters.ClientAreaAnimation)
            {
                ShowFilmFrame(0);
                motionTime.Restart();
                animation.Start();
            }
            Refresh();
            try
            {
                foreach (Job job in batch)
                {
                    if (stop.IsCancellationRequested || closing) break;
                    if (!queue.Contains(job)) continue;
                    job.Error = null;
                    job.Label = "Распознаю…";
                    Get<ListBox>("JobsList").SelectedItem = job;
                    SetStatus("{0}  ·  Подготовка…", job.Name);
                    progress.IsIndeterminate = true;
                    progress.Value = 0;
                    decimal seconds = 0;
                    string engineModel = null;
                    Refresh();
                    try
                    {
                        string transcript = await runtime.Transcribe(job.Path, mode, language, key, model == null ? null : model.Id, data,
                            message =>
                            {
                                switch (Convert.ToString(message["kind"]))
                                {
                                    case "stage":
                                        string activity = Convert.ToString(message["activity"]);
                                        if (activity == "download")
                                        {
                                            gpu = null;
                                            job.Label = "Скачиваю Whisper…";
                                            SetStatus("{0}  ·  {1}", job.Name, new UiMessage("Скачиваю Whisper {0}…", message["model"]));
                                        }
                                        else if (activity == "load")
                                            SetStatus("{0}  ·  {1}", job.Name, new UiMessage("Открываю Whisper {0} на GPU…", message["model"]));
                                        else if (activity == "chunk")
                                            SetStatus("{0}  ·  {1}", job.Name, new UiMessage("Часть {0} · {1} – {2}", message["index"], message["start"], message["end"]));
                                        SetHero(activity == "download" ? "СКАЧИВАЮ WHISPER" : "РАСПОЗНАЮ РЕЧЬ");
                                        SetProgressName(activity == "download" ? "Загрузка Whisper" : "Ход распознавания");
                                        progress.IsIndeterminate = true;
                                        break;
                                    case "download":
                                        long received = Convert.ToInt64(message["received"]);
                                        long total = Convert.ToInt64(message["total"]);
                                        if (total > 0)
                                        {
                                            int downloaded = (int)Math.Min(100, received * 100.0 / total);
                                            progress.IsIndeterminate = false;
                                            progress.Value = downloaded;
                                            job.Label = "Whisper · " + downloaded + "%";
                                            SetStatus("Whisper  ·  {0} из {1}", ModelSize(received), ModelSize(total));
                                        }
                                        break;
                                    case "done":
                                        seconds = Convert.ToDecimal(message["billedSeconds"], CultureInfo.InvariantCulture);
                                        engineModel = Convert.ToString(message["model"]);
                                        break;
                                    case "progress":
                                        int percent = Convert.ToInt32(message["value"]);
                                        progress.IsIndeterminate = percent < 0;
                                        if (percent >= 0) { progress.Value = percent; job.SetLabel("Распознаю · {0}%", percent); }
                                        break;
                                }
                            }, stop.Token);

                        job.Model = model == null ? "Whisper " + engineModel + " · GPU" : model.Id;
                        job.Cost = model == null ? (decimal?)null : seconds * model.PerMinute / 60;
                        try { SaveResult(job, transcript); }
                        catch (Exception error)
                        {
                            throw Diagnostic.FileOperation("HISTORY-WRITE", "Речь распознана, но сохранить результат не удалось.", error,
                                "Проверьте свободное место и доступ к папке %LOCALAPPDATA%\\Govori\\history перед повторным запуском.");
                        }
                        queue.Remove(job);
                        history.Insert(0, job);
                        last = job;
                    }
                    catch (OperationCanceledException) { job.Label = "Остановлено"; break; }
                    catch (Exception error)
                    {
                        job.Error = (error as Diagnostic ?? new Diagnostic("JOB-UNEXPECTED", "Распознавание прервалось. Повторите задание. Если ошибка повторится, скопируйте диагностику для поиска.", Diagnostic.Details(error))).Message;
                        job.Label = "Ошибка";
                        failures.Add(job);
                        if (Diagnostic.HasCodePrefix(job.RawError, "ENGINE-") || Diagnostic.HasCodePrefix(job.RawError, "WHISPER-") ||
                            Diagnostic.HasCodePrefix(job.RawError, "GPU-") || Diagnostic.HasCodePrefix(job.RawError, "HISTORY-") ||
                            (model != null && !Diagnostic.HasCodePrefix(job.RawError, "AUDIO-"))) break;
                    }
                }
            }
            finally
            {
                bool cancelled = stop.IsCancellationRequested;
                stop.Dispose();
                stop = null;
                animation.Stop();
                motionTime.Reset();
                Animate();
                Clean();
                if (!closing)
                {
                    ResumeIdle();
                    if (failures.Count > 0)
                    {
                        Get<RadioButton>("QueueTab").IsChecked = true;
                        Get<ListBox>("JobsList").SelectedItem = failures[0];
                        SetHero("ЕСТЬ ОШИБКА");
                        SetFailure(failures[0].RawError);
                    }
                    else if (cancelled)
                    {
                        SetHero("ОСТАНОВЛЕНО");
                        SetStatus("Остановлено. Задание можно запустить снова.");
                    }
                    else if (last != null)
                    {
                        Get<RadioButton>("DoneTab").IsChecked = true;
                        Get<ListBox>("JobsList").SelectedItem = last;
                        SetHero("ТЕКСТ ГОТОВ");
                        if (last.Cost.HasValue) SetStatus("{0}  ·  оценка {1}", last.Model, CostLabel(last.Cost.Value));
                        else SetStatus("Обработка завершена. Текст сохранён в истории.");
                    }
                    Refresh();
                }
            }
        }

        private void OnClose(object sender, CancelEventArgs e)
        {
            if (microphone != null)
            {
                if (closeAfterRecording || MessageBox.Show(Window, UiLanguage.Text("Остановить запись, сохранить WAV и закрыть приложение?"),
                    UiLanguage.AppName, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                if (microphone != null)
                {
                    e.Cancel = true;
                    closeAfterRecording = true;
                    StopRecording();
                    return;
                }
            }
            if (stop != null && MessageBox.Show(Window, UiLanguage.Text("Остановить очередь и закрыть приложение?"), UiLanguage.AppName,
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { e.Cancel = true; return; }
            closing = true;
            idleMascot.Pause();
            if (stop != null) stop.Cancel();
        }

        private void ResumeIdle()
        {
            idleMascot.Resume(Window.IsMouseOver ? (Point?)Mouse.GetPosition(film) : null);
        }

        private void Animate()
        {
            if (recordClock.IsRunning)
                film.SetRecordingFrame((int)(recordClock.Elapsed.TotalSeconds * CassetteFilm.Fps));
            int frame = (int)(motionTime.Elapsed.TotalSeconds * CassetteFilm.Fps);
            if (motionTime.IsRunning) ShowFilmFrame(frame);
            for (int index = 0; index < bars.Count; index++)
            {
                Rectangle bar = bars[index];
                bar.Height = motionTime.IsRunning ? 4 + (WaveHeights[index] - 3) * Math.Abs(Math.Sin(frame * .61 + index * .75)) : WaveHeights[index];
                Canvas.SetTop(bar, (30 - bar.Height) / 2);
            }
        }

        internal void ShowFilmFrame(int frame)
        {
            var stage = Get<Grid>("MascotStage");
            if (film.IsDescendantOf(stage))
            {
                GeneralTransform toFilm = stage.TransformToDescendant(film);
                if (toFilm != null)
                {
                    Rect bounds = toFilm.TransformBounds(new Rect(stage.RenderSize));
                    film.SetStageEdges(bounds.Left, bounds.Right);
                }
            }
            film.SetFrame(frame);
        }

        private string OpenAiKey()
        { return Cloud.ReadKey(keyPath) ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY"); }

        private async Task ReloadModels(bool forced)
        {
            if (cloudBusy || (!forced && cloudLoaded)) return;
            var selector = Get<ComboBox>("ApiModels");
            var previous = selector.SelectedItem as CloudModel;
            cloudBusy = true;
            cloudLoaded = false;
            cloudDiagnostic = null;
            models = new CloudModel[0];
            selector.ItemsSource = models;
            Refresh();
            try
            {
                string key = OpenAiKey();
                if (!Cloud.ValidKey(key)) { cloudStatus = new UiMessage("Добавьте ключ в настройках, чтобы загрузить модели OpenAI"); return; }
                if (IsApi) SetStatus("Запрашиваю модели OpenAI…");
                models = await Cloud.Models(key);
                cloudLoaded = true;
                selector.ItemsSource = models;
                if (models.Length > 0)
                    selector.SelectedItem = models.FirstOrDefault(m => previous != null && m.Id == previous.Id) ?? models[0];
                if (models.Length == 0)
                    throw new Diagnostic("OPENAI-NO-MODELS", "Проект OpenAI не вернул ни одной поддерживаемой модели для распознавания файлов. Проверьте доступ к транскрипции в настройках проекта.");
                cloudStatus = new UiMessage("OpenAI подключён  ·  моделей: {0}  ·  аудио отправляется в API при запуске", models.Length);
            }
            catch (Exception error)
            {
                cloudDiagnostic = (error as Diagnostic ?? new Diagnostic("OPENAI-MODELS", "Не удалось загрузить список моделей OpenAI. Попробуйте обновить его в настройках.", Diagnostic.Details(error))).Message;
                cloudLoaded = false;
            }
            finally
            {
                if (IsApi || forced)
                {
                    if (cloudDiagnostic != null) SetFailure(cloudDiagnostic);
                    else SetStatus(cloudStatus);
                }
                cloudBusy = false;
                Refresh();
            }
        }

        private Window Dialog(string title, double width, double height, FrameworkElement content)
        {
            return new Window { Owner = Window, Title = title, Icon = Window.Icon, Width = width, Height = height,
                Background = MakeBrush("#FFF9EC"), FontFamily = Window.FontFamily, FontSize = 14, Foreground = Ink,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Content = content };
        }

        private Button DialogButton(string label, Action action, Brush background = null)
        {
            var button = new Button { Content = UiLanguage.Text(label), Style = (Style)Window.Resources["Button"], Margin = new Thickness(0, 0, 6, 0) };
            if (background != null) button.Background = background;
            button.Click += (s, e) => action();
            return button;
        }

        private bool EditKey()
        {
            var stack = new StackPanel { Margin = new Thickness(17) };
            Window dialog = Dialog(UiLanguage.Text("OpenAI · подключение"), 605, 244, stack);
            dialog.ResizeMode = ResizeMode.NoResize;
            bool saved = File.Exists(keyPath);
            stack.Children.Add(new TextBlock { Text = UiLanguage.Text("Ключ OpenAI"), FontWeight = FontWeights.Bold, FontSize = 22 });
            stack.Children.Add(new TextBlock { Text = UiLanguage.Text(saved ? "Ключ сохранён в защищённом хранилище Windows." : "Вставьте ключ проекта OpenAI."), Margin = new Thickness(0, 4, 0, 7) });
            var entry = new PasswordBox { Height = 33, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(7, 0, 7, 0) };
            AutomationProperties.SetName(entry, UiLanguage.Text("Секретный ключ OpenAI"));
            stack.Children.Add(entry);
            var status = new TextBlock { Height = 24, Foreground = MakeBrush("#802B53"), Margin = new Thickness(0, 4, 0, 0) };
            stack.Children.Add(status);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            stack.Children.Add(actions);
            var save = DialogButton("Сохранить и подключить", () =>
            {
                string key = entry.Password.Trim();
                if (!Cloud.ValidKey(key)) { status.Text = UiLanguage.Text("Проверьте формат ключа OpenAI."); return; }
                try { Cloud.SaveKey(keyPath, key); cloudLoaded = false; dialog.DialogResult = true; }
                catch (System.Security.Cryptography.CryptographicException error)
                {
                    ShowDiagnostic(new Diagnostic("OPENAI-KEY-STORE", "Windows не смогла защитить ключ OpenAI. Войдите в обычную учётную запись Windows и попробуйте снова.", Diagnostic.Details(error)).Message, dialog);
                }
                catch (Exception error)
                { ShowFileFailure("OPENAI-KEY-STORE", "Не удалось сохранить ключ OpenAI.", error, "Проверьте доступ к папке %LOCALAPPDATA%\\Govori.", dialog); }
            }, Lime);
            save.IsDefault = true;
            actions.Children.Add(save);
            var reload = DialogButton("Обновить модели", () => { cloudLoaded = false; dialog.DialogResult = true; });
            reload.IsEnabled = saved || Cloud.ValidKey(Environment.GetEnvironmentVariable("OPENAI_API_KEY"));
            actions.Children.Add(reload);
            var remove = DialogButton("Забыть ключ", () =>
            {
                try { File.Delete(keyPath); cloudLoaded = false; dialog.DialogResult = true; }
                catch (Exception error)
                { ShowFileFailure("OPENAI-KEY-DELETE", "Не удалось удалить сохранённый ключ OpenAI.", error, "Проверьте доступ к папке %LOCALAPPDATA%\\Govori.", dialog); }
            }, Pink);
            remove.IsEnabled = saved;
            actions.Children.Add(remove);
            dialog.Loaded += (s, e) => entry.Focus();
            bool changed = dialog.ShowDialog() == true;
            entry.Clear();
            return changed;
        }

        private void LoadHistory()
        {
            if (!Directory.Exists(historyPath)) return;
            int skipped = 0;
            string detail = null;
            foreach (string file in Directory.EnumerateFiles(historyPath, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
            {
                Guid parsed;
                string id = Path.GetFileNameWithoutExtension(file);
                if (!Guid.TryParseExact(id, "N", out parsed)) continue;
                try
                {
                    var record = json.Deserialize<Job>(File.ReadAllText(file, Utf8));
                    if (record == null || record.Id != id || String.IsNullOrEmpty(record.Name))
                        throw new InvalidDataException("Invalid history entry · " + Path.GetFileName(file));
                    SetResultLabel(record);
                    history.Add(record);
                }
                catch (Exception error)
                {
                    if (!(error is ArgumentException) && !(error is InvalidOperationException) &&
                        !(error is IOException) && !(error is UnauthorizedAccessException)) throw;
                    skipped++;
                    if (detail == null) detail = Diagnostic.Details(error);
                }
            }
            if (skipped > 0)
                SetFailure(new Diagnostic("HISTORY-PARTIAL", "Часть истории не открылась. Остальные задания доступны. Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\history.",
                    "Skipped: " + skipped + "\n" + detail).Message);
        }

        private void SaveResult(Job job, string result)
        {
            var record = new Job { Id = job.Id, Name = job.Name, Path = job.Path, Model = job.Model, Cost = job.Cost,
                FromMicrophone = job.FromMicrophone };
            string path = TextPath(job);
            Store.Write(path, Utf8.GetBytes(String.IsNullOrWhiteSpace(result) ? "Речь не распознана." + Environment.NewLine : result));
            try { Store.Write(RecordPath(job), Utf8.GetBytes(json.Serialize(record))); }
            catch
            {
                try { File.Delete(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
            SetResultLabel(job);
        }

        private void SetResultLabel(Job job)
        { job.Label = HasText(job) ? (job.Cost.HasValue ? "API · ≈ " + CostLabel(job.Cost.Value) : "GPU · готово") : "Текст удалён"; }

        private static string CostLabel(decimal value)
        { return value > 0 && value < 0.0001m ? "< $0.0001" : "$" + value.ToString("0.0000", CultureInfo.InvariantCulture); }

        private static UiMessage ModelSize(long bytes)
        { return new UiMessage("{0:0.0} МБ", bytes / (1024.0 * 1024.0)); }

        private void Clean()
        {
            try
            {
                if (Directory.Exists(historyPath))
                {
                    foreach (string file in Directory.EnumerateFiles(historyPath, "*.pending"))
                    {
                        string name = Path.GetFileNameWithoutExtension(file);
                        Guid id;
                        if ((name.EndsWith(".txt") || name.EndsWith(".json")) && Guid.TryParseExact(Path.GetFileNameWithoutExtension(name), "N", out id))
                            File.Delete(file);
                    }
                    foreach (string file in Directory.EnumerateFiles(historyPath, "*.txt"))
                    {
                        Guid id;
                        if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out id) && !File.Exists(Path.ChangeExtension(file, ".json")))
                            File.Delete(file);
                    }
                }
                if (Directory.Exists(queuePath))
                {
                    foreach (string pending in Directory.EnumerateFiles(queuePath, "*.json.pending"))
                    {
                        Guid id;
                        if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(pending)), "N", out id))
                            File.Delete(pending);
                    }
                    foreach (Job job in history)
                    {
                        string queued = QueuedJobPath(job);
                        if (File.Exists(queued)) File.Delete(queued);
                    }
                }
                if (File.Exists(keyPath + ".pending")) File.Delete(keyPath + ".pending");
            }
            catch (Exception error)
            {
                if (!(error is IOException) && !(error is UnauthorizedAccessException)) throw;
                SetFailure(Diagnostic.FileOperation("STORAGE-CLEAN", "Не удалось очистить временные файлы.", error,
                    "Проверьте доступ к папке %LOCALAPPDATA%\\Govori.").Message);
            }
        }

        private void ViewText()
        {
            Job job = Selected;
            if (!HasText(job)) return;
            try
            {
                var panel = new DockPanel { Margin = new Thickness(14) };
                Window dialog = Dialog(job.Name, 790, 570, panel);
                var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 9) };
                DockPanel.SetDock(actions, Dock.Top);
                panel.Children.Add(actions);
                string content = ReadTranscript(job);
                actions.Children.Add(DialogButton("Копировать", () =>
                { try { Clipboard.SetText(content); } catch (System.Runtime.InteropServices.ExternalException) { Warn("Буфер обмена занят. Повторите копирование."); } }, Lime));
                actions.Children.Add(DialogButton("Сохранить TXT", () => SaveText(dialog)));
                actions.Children.Add(new TextBlock { Text = job.Model + (job.Cost.HasValue ? " · ≈ " + CostLabel(job.Cost.Value) : ""), VerticalAlignment = VerticalAlignment.Center });
                panel.Children.Add(new TextBox { Text = content, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), Padding = new Thickness(10) });
                dialog.ShowDialog();
            }
            catch (Exception error)
            { ShowFileFailure("HISTORY-TEXT-READ", "Не удалось открыть текст задания.", error, "Проверьте, сохранился ли TXT в истории. При необходимости распознайте исходник снова."); }
        }

        private string ReadTranscript(Job job)
        {
            string content = File.ReadAllText(TextPath(job), Utf8);
            return content.TrimEnd('\r', '\n') == "Речь не распознана."
                ? UiLanguage.Text("Речь не распознана.") + Environment.NewLine : content;
        }

        private void SaveText(Window owner = null)
        {
            Job job = Selected;
            if (!HasText(job)) return;
            var dialog = new SaveFileDialog { FileName = Path.GetFileNameWithoutExtension(job.Name) + UiLanguage.Text("_текст.txt"),
                Filter = UiLanguage.Text("Текст UTF-8") + "|*.txt", AddExtension = true };
            try
            {
                if (dialog.ShowDialog(owner ?? Window) != true) return;
                string target = Path.GetFullPath(dialog.FileName);
                if (target.StartsWith(historyPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    ShowDiagnostic(new Diagnostic("TXT-EXPORT-LOCATION", "Выберите папку для экспорта вне внутренней истории ГОВОРИ!.").Message, owner);
                    return;
                }
                File.WriteAllText(target, ReadTranscript(job), Utf8);
                SetStatus("Текст сохранён: {0}", target);
            }
            catch (Exception error)
            { ShowFileFailure("TXT-EXPORT", "Не удалось сохранить TXT.", error, "Выберите другую папку или имя файла.", owner); }
        }

        private void DeleteHistory(Job job)
        {
            if (MessageBox.Show(Window, UiLanguage.Format("Удалить задание «{0}» и его текст из истории?", job.Name), UiLanguage.Text("Убрать из истории"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                if (Directory.Exists(queuePath)) File.Delete(QueuedJobPath(job));
                File.Delete(TextPath(job));
                SetResultLabel(job);
                File.Delete(RecordPath(job));
                history.Remove(job);
                Refresh();
                SetStatus("Задание убрано из истории");
            }
            catch (Exception error)
            { ShowFileFailure("HISTORY-DELETE", "Не удалось убрать задание из истории.", error, "Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\history."); }
        }
    }
}
