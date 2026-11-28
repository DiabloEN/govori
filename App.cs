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
[assembly: AssemblyFileVersion("1.3.3.0")]

namespace Govori
{
    public sealed class Job : INotifyPropertyChanged
    {
        private string label;
        private string error;
        public string Id { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }
        public string Model { get; set; }
        public decimal? Cost { get; set; }
        public string Label { get { return label; } set { label = value; Changed("Label"); } }
        public string Error { get { return error; } set { error = value; Changed("Error"); } }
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
                    MessageBox.Show("ГОВОРИ! уже запущено. Перетащите файлы в открытое окно.", "ГОВОРИ!");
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
                    MessageBox.Show(failure.Message, "ГОВОРИ!", MessageBoxButton.OK, MessageBoxImage.Error);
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
        private static readonly int[] WaveHeights = { 5, 10, 16, 27, 16, 10, 21, 15, 6 };
        private readonly ObservableCollection<Job> queue = new ObservableCollection<Job>();
        private readonly ObservableCollection<Job> history = new ObservableCollection<Job>();
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly string data;
        private readonly List<Rectangle> bars = new List<Rectangle>();
        private readonly Stopwatch motionTime = new Stopwatch();
        private readonly DispatcherTimer animation;
        private readonly IdleMascot idleMascot;
        private readonly CassetteFilm film = new CassetteFilm();
        private readonly Viewbox filmView;
        private CancellationTokenSource stop;
        private CloudModel[] models = new CloudModel[0];
        private Job active;
        private bool closing;
        private bool cloudBusy;
        private bool cloudLoaded;
        private string cloudStatus;
        private string statusDiagnostic;
        private string cloudDiagnostic;
        private GpuInfo gpu;
        private Task<GpuInfo> gpuTask;
        private string historyPath { get { return Path.Combine(data, "history"); } }
        private string keyPath { get { return Path.Combine(data, "openai.dpapi"); } }
        internal Window Window { get; private set; }

        internal Desktop(string[] files, string dataDirectory = null)
        {
            data = dataDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Govori");
            Window = (Window)Load("Main.xaml");
            Window.Icon = LogoImage(64);
            Get<ContentControl>("HeaderLogo").Content = Load("Logo.xaml");
            idleMascot = new IdleMascot((Viewbox)Load("Mascot.xaml"));
            filmView = new Viewbox { Child = film, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Get<ContentControl>("MascotHost").Content = idleMascot.View;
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
            Window.PreviewMouseMove += (s, e) => { if (stop == null) idleMascot.PointAt(e.GetPosition(idleMascot.Art)); };
            Window.MouseLeave += (s, e) => idleMascot.PointAt(null);
            Window.DragLeave += (s, e) => BrushDrop(false);
            Window.PreviewDrop += OnDrop;
            Window.Closing += OnClose;
            Get<RadioButton>("QueueTab").Checked += (s, e) => RefreshList();
            Get<RadioButton>("DoneTab").Checked += (s, e) => RefreshList();
            Get<RadioButton>("GpuMode").Checked += (s, e) => RefreshMode();
            Get<RadioButton>("ApiMode").Checked += async (s, e) => { RefreshMode(); if (!cloudLoaded) await ReloadModels(false); };
            Get<Button>("GpuSetup").Click += async (s, e) => ShowGpu(await EnsureGpu());
            Window.Loaded += async (s, e) => { ResumeIdle(); await EnsureGpu(); };
            Get<ComboBox>("ApiModels").SelectionChanged += (s, e) => Refresh();
            Get<ListBox>("JobsList").SelectionChanged += (s, e) => Refresh();
            Get<ListBox>("JobsList").MouseDoubleClick += (s, e) => { if (!IsQueue && HasText(Selected)) ViewText(); };
            Get<Button>("SettingsButton").Click += async (s, e) => { if (EditKey()) await ReloadModels(true); };
            Get<Button>("RunButton").Click += async (s, e) => await RunQueue();
            Get<Button>("RemoveButton").Click += (s, e) => { if (Selected != null && Selected != active) { queue.Remove(Selected); Refresh(); } };
            Get<Button>("ErrorButton").Click += (s, e) => ShowDiagnostic(Selected.Error);
            Get<Button>("StatusError").Click += (s, e) => ShowDiagnostic(statusDiagnostic);
            Get<Button>("CleanButton").Click += (s, e) => Clean();
            Get<Button>("ViewButton").Click += (s, e) => ViewText();
            Get<Button>("SaveButton").Click += (s, e) => SaveText();
            Get<Button>("DeleteTextButton").Click += (s, e) => DeleteText();
            Get<Button>("ForgetButton").Click += (s, e) => Forget();
            try { LoadHistory(); Clean(false); }
            catch (Exception error)
            {
                SetFailure(Diagnostic.FileOperation("HISTORY-READ", "Не удалось прочитать историю.", error,
                    "Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\history.").Message);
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
        private bool IsApi { get { return Get<RadioButton>("ApiMode").IsChecked == true; } }
        private bool HasText(Job job) { return job != null && File.Exists(TextPath(job)); }
        private string TextPath(Job job) { return Path.Combine(historyPath, job.Id + ".txt"); }
        private string RecordPath(Job job) { return Path.Combine(historyPath, job.Id + ".json"); }
        private static Brush MakeBrush(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
        private void SetStatus(string message)
        {
            statusDiagnostic = null;
            Get<Button>("StatusError").Visibility = Visibility.Collapsed;
            Get<TextBlock>("FooterStatus").Text = message;
            Get<TextBlock>("FooterStatus").ToolTip = message;
        }

        private void SetFailure(string message)
        {
            SetStatus(Diagnostic.Summary(message));
            statusDiagnostic = message;
            Get<Button>("StatusError").Visibility = Visibility.Visible;
        }

        private void Warn(string message) { MessageBox.Show(Window, message, "ГОВОРИ!", MessageBoxButton.OK, MessageBoxImage.Information); }

        private void ShowDiagnostic(string message, Window owner = null)
        {
            if (String.IsNullOrWhiteSpace(message)) return;
            var panel = new DockPanel { Margin = new Thickness(16) };
            Window dialog = Dialog("Диагностика · ГОВОРИ!", 635, 300, panel);
            if (owner != null) dialog.Owner = owner;
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(actions, Dock.Bottom);
            panel.Children.Add(actions);
            Button copy = null;
            copy = DialogButton("Копировать диагностику", () =>
            {
                try { Clipboard.SetText(message); copy.Content = "Скопировано"; }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    MessageBox.Show(dialog, "Буфер обмена занят. Повторите копирование.", "ГОВОРИ!");
                }
            }, Lime);
            actions.Children.Add(copy);
            Button close = DialogButton("Закрыть", dialog.Close);
            close.IsCancel = true;
            actions.Children.Add(close);
            panel.Children.Add(new TextBox { Text = message, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(9) });
            dialog.ShowDialog();
        }

        private void ShowFileFailure(string code, string action, Exception error, string advice, Window owner = null)
        { ShowDiagnostic(Diagnostic.FileOperation(code, action, error, advice).Message, owner); }

        private void RefreshList()
        {
            Get<ListBox>("JobsList").ItemsSource = IsQueue ? queue : history;
            Get<StackPanel>("QueueActions").Visibility = IsQueue ? Visibility.Visible : Visibility.Collapsed;
            Get<StackPanel>("DoneActions").Visibility = IsQueue ? Visibility.Collapsed : Visibility.Visible;
            Get<TextBlock>("EmptyTitle").Text = IsQueue ? "ОЧЕРЕДЬ ПУСТА" : "ИСТОРИЯ ПУСТА";
            Get<TextBlock>("EmptyDetail").Text = IsQueue ? "Добавьте запись, чтобы начать" : "Здесь появится готовый текст";
            Refresh();
        }

        private void RefreshMode()
        {
            Get<ComboBox>("ApiModels").Visibility = IsApi ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("GpuSetup").Visibility = IsApi ? Visibility.Collapsed : Visibility.Visible;
            if (!IsApi) SetStatus("Временное аудио хранится только в памяти");
            else if (cloudDiagnostic != null) SetFailure(cloudDiagnostic);
            else if (cloudStatus != null) SetStatus(cloudStatus);
            Refresh();
        }

        private void Refresh()
        {
            bool running = stop != null;
            Job selected = Selected;
            Get<RadioButton>("QueueTab").Content = "Очередь  " + queue.Count;
            Get<RadioButton>("DoneTab").Content = "Готовые  " + history.Count;
            Get<StackPanel>("EmptyState").Visibility = (IsQueue ? queue.Count : history.Count) == 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("RemoveButton").IsEnabled = selected != null && selected != active;
            Get<Button>("ErrorButton").Visibility = selected != null && selected.Error != null ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("CleanButton").IsEnabled = !running;
            bool text = !IsQueue && HasText(selected);
            Get<Button>("ViewButton").IsEnabled = text;
            Get<Button>("SaveButton").IsEnabled = text;
            Get<Button>("DeleteTextButton").IsEnabled = text;
            Get<Button>("ForgetButton").IsEnabled = selected != null && !text;
            Get<Button>("ForgetButton").ToolTip = text ? "Сначала удалите текст отдельной кнопкой" : null;
            Get<Button>("RunButton").IsEnabled = !running || !stop.IsCancellationRequested;
            Get<Button>("RunButton").Content = running ? "■  Остановить" : "▶  Распознать";
            Get<Button>("RunButton").Background = running ? Pink : Lime;
            Get<Button>("SettingsButton").IsEnabled = !running && !cloudBusy;
            Get<Button>("GpuSetup").IsEnabled = !running;
            Get<RadioButton>("ApiMode").IsEnabled = !running;
            Get<RadioButton>("GpuMode").IsEnabled = !running;
            Get<ComboBox>("Language").IsEnabled = !running;
            Get<ComboBox>("ApiModels").IsEnabled = !running && !cloudBusy && models.Length > 0;
            Get<ProgressBar>("Progress").Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        }

        private static OpenFileDialog FilePicker()
        {
            return new OpenFileDialog {
                Filter = "Аудио и видео|*.wav;*.mp3;*.m4a;*.mp4;*.mov;*.mkv;*.aac;*.webm;*.ogg;*.opus;*.flac;*.wma;*.avi;*.m4v;*.ts;*.aiff;*.m4b|Все файлы|*.*" };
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
            if (stop == null) idleMascot.PointAt(e.GetPosition(idleMascot.Art));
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
            foreach (string path in files)
            {
                if (!File.Exists(path)) { unavailable++; continue; }
                string full = Path.GetFullPath(path);
                if (queue.Any(j => String.Equals(j.Path, full, StringComparison.OrdinalIgnoreCase))) continue;
                queue.Add(NewJob(full));
                count++;
            }
            Get<RadioButton>("QueueTab").IsChecked = true;
            if (stop == null)
            {
                if (unavailable > 0)
                    SetFailure(new Diagnostic("AUDIO-ADD", "Часть файлов недоступна. Проверьте, что выбрали аудио или видео и файлы скачаны на компьютер.",
                        "Добавлено файлов · " + count + "\nПропущено недоступных файлов или папок · " + unavailable).Message);
                else SetStatus(count == 0 ? "Эти файлы уже в очереди" : "Добавлено файлов: " + count);
            }
            Refresh();
        }

        private static Job NewJob(string path)
        { return new Job { Id = Guid.NewGuid().ToString("N"), Path = path, Name = Path.GetFileName(path), Label = "В очереди" }; }

        private string SourceFor(Job job)
        {
            if (File.Exists(job.Path)) return job.Path;
            var dialog = FilePicker();
            dialog.FileName = job.Name;
            dialog.Title = "Укажите исходную запись";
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
            var button = Get<Button>("GpuSetup");
            button.Content = "Проверка GPU…";
            gpuTask = ReadGpu();
            try { gpu = await gpuTask; }
            finally { gpuTask = null; }
            button.Content = gpu.Ready ? "О видеокарте" : "Настроить GPU";
            button.ToolTip = gpu.Reason ?? gpu.Name;
            var radio = Get<RadioButton>("GpuMode");
            radio.Content = gpu.ButtonLabel;
            radio.ToolTip = gpu.Name;
            return gpu;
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
            Window dialog = Dialog("Настройка GPU", 660, 328, stack);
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
                details.Text = (status.Name == null ? "" : "Compute Capability " + status.Capability +
                    "  ·  Память " + status.VideoMemory + " МБ\n") +
                    (status.Ready ? "CUDA и cuDNN загружаются. Модель Whisper " + status.Model +
                        (status.Cached ? " уже на диске." : " скачается при первом нажатии «Распознать».") : status.Reason);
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
                details.Text = "Проверяю драйвер и библиотеки…";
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

        private async Task RunQueue()
        {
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

            Job[] batch;
            if (previous == null) batch = queue.ToArray();
            else
            {
                string path = SourceFor(previous);
                if (String.IsNullOrEmpty(path)) return;
                Job next = NewJob(path);
                queue.Add(next);
                batch = new[] { next };
            }
            string mode = model == null ? "gpu" : "api";
            string language = Convert.ToString(((ComboBoxItem)Get<ComboBox>("Language").SelectedItem).Tag);
            var progress = Get<ProgressBar>("Progress");
            var heroStatus = Get<TextBlock>("HeroStatus");
            var failures = new List<Job>();
            Job last = null;
            stop = new CancellationTokenSource();
            Get<RadioButton>("QueueTab").IsChecked = true;
            heroStatus.Text = "РАСПОЗНАЮ РЕЧЬ";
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
                    active = job;
                    job.Error = null;
                    job.Label = "Распознаю…";
                    Get<ListBox>("JobsList").SelectedItem = job;
                    SetStatus(job.Name + "  ·  Подготовка…");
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
                                        object activity;
                                        bool download = message.TryGetValue("activity", out activity) && Convert.ToString(activity) == "download";
                                        heroStatus.Text = download ? "СКАЧИВАЮ WHISPER" : "РАСПОЗНАЮ РЕЧЬ";
                                        AutomationProperties.SetName(progress, download ? "Загрузка Whisper" : "Ход распознавания");
                                        SetStatus(job.Name + "  ·  " + message["status"]);
                                        if (download)
                                        {
                                            gpu = null;
                                            job.Label = "Скачиваю Whisper…";
                                        }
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
                                            SetStatus("Whisper  ·  " + ModelSize(received) + " из " + ModelSize(total));
                                        }
                                        break;
                                    case "done":
                                        seconds = Convert.ToDecimal(message["billedSeconds"], CultureInfo.InvariantCulture);
                                        engineModel = Convert.ToString(message["model"]);
                                        break;
                                    case "progress":
                                        int percent = Convert.ToInt32(message["value"]);
                                        progress.IsIndeterminate = percent < 0;
                                        if (percent >= 0) { progress.Value = percent; job.Label = "Распознаю · " + percent + "%"; }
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
                        if (Diagnostic.HasCodePrefix(job.Error, "ENGINE-") || Diagnostic.HasCodePrefix(job.Error, "WHISPER-") ||
                            Diagnostic.HasCodePrefix(job.Error, "GPU-") || Diagnostic.HasCodePrefix(job.Error, "HISTORY-") ||
                            (model != null && !Diagnostic.HasCodePrefix(job.Error, "AUDIO-"))) break;
                    }
                }
            }
            finally
            {
                bool cancelled = stop.IsCancellationRequested;
                active = null;
                stop.Dispose();
                stop = null;
                animation.Stop();
                motionTime.Reset();
                Get<ContentControl>("MascotHost").Content = idleMascot.View;
                Animate();
                if (!closing)
                {
                    ResumeIdle();
                    if (failures.Count > 0)
                    {
                        Get<RadioButton>("QueueTab").IsChecked = true;
                        Get<ListBox>("JobsList").SelectedItem = failures[0];
                        Get<TextBlock>("HeroStatus").Text = "ЕСТЬ ОШИБКА";
                        SetStatus(Diagnostic.Summary(failures[0].Error));
                    }
                    else if (cancelled)
                    {
                        Get<TextBlock>("HeroStatus").Text = "ОСТАНОВЛЕНО";
                        SetStatus("Остановлено. Задание можно запустить снова.");
                    }
                    else if (last != null)
                    {
                        Get<RadioButton>("DoneTab").IsChecked = true;
                        Get<ListBox>("JobsList").SelectedItem = last;
                        Get<TextBlock>("HeroStatus").Text = "ТЕКСТ ГОТОВ";
                        SetStatus(last.Cost.HasValue ? last.Model + "  ·  оценка " + CostLabel(last.Cost.Value) : "Обработка завершена. Текст сохранён в истории.");
                    }
                    Refresh();
                }
            }
        }

        private void OnClose(object sender, CancelEventArgs e)
        {
            if (stop != null && MessageBox.Show(Window, "Остановить очередь и закрыть приложение?", "ГОВОРИ!",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { e.Cancel = true; return; }
            closing = true;
            idleMascot.Pause();
            if (stop != null) stop.Cancel();
        }

        private void ResumeIdle()
        {
            idleMascot.View.UpdateLayout();
            idleMascot.Resume(Window.IsMouseOver ? (Point?)Mouse.GetPosition(idleMascot.Art) : null);
        }

        private void Animate()
        {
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
            var host = Get<ContentControl>("MascotHost");
            if (host.Content != filmView) host.Content = filmView;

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
                if (!Cloud.ValidKey(key)) { cloudStatus = "Добавьте ключ в настройках, чтобы загрузить модели OpenAI"; return; }
                if (IsApi) SetStatus("Запрашиваю модели OpenAI…");
                models = await Cloud.Models(key);
                cloudLoaded = true;
                selector.ItemsSource = models;
                if (models.Length > 0)
                    selector.SelectedItem = models.FirstOrDefault(m => previous != null && m.Id == previous.Id) ?? models[0];
                if (models.Length == 0)
                    throw new Diagnostic("OPENAI-NO-MODELS", "Проект OpenAI не вернул ни одной поддерживаемой модели для распознавания файлов. Проверьте доступ к транскрипции в настройках проекта.");
                cloudStatus = "OpenAI подключён  ·  моделей: " + models.Length + "  ·  аудио отправляется в API при запуске";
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
            var button = new Button { Content = label, Style = (Style)Window.Resources["Button"], Margin = new Thickness(0, 0, 6, 0) };
            if (background != null) button.Background = background;
            button.Click += (s, e) => action();
            return button;
        }

        private bool EditKey()
        {
            var stack = new StackPanel { Margin = new Thickness(17) };
            Window dialog = Dialog("OpenAI · подключение", 605, 244, stack);
            dialog.ResizeMode = ResizeMode.NoResize;
            bool saved = File.Exists(keyPath);
            stack.Children.Add(new TextBlock { Text = "Ключ OpenAI", FontWeight = FontWeights.Bold, FontSize = 22 });
            stack.Children.Add(new TextBlock { Text = saved ? "Ключ сохранён в защищённом хранилище Windows." : "Вставьте ключ проекта OpenAI.", Margin = new Thickness(0, 4, 0, 7) });
            var entry = new PasswordBox { Height = 33, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(7, 0, 7, 0) };
            AutomationProperties.SetName(entry, "Секретный ключ OpenAI");
            stack.Children.Add(entry);
            var status = new TextBlock { Height = 24, Foreground = MakeBrush("#802B53"), Margin = new Thickness(0, 4, 0, 0) };
            stack.Children.Add(status);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            stack.Children.Add(actions);
            var save = DialogButton("Сохранить и подключить", () =>
            {
                string key = entry.Password.Trim();
                if (!Cloud.ValidKey(key)) { status.Text = "Проверьте формат ключа OpenAI."; return; }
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
                        throw new InvalidDataException("Неверная запись истории · " + Path.GetFileName(file));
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
                    "Записей пропущено · " + skipped + "\n" + detail).Message);
        }

        private void SaveResult(Job job, string result)
        {
            var record = new Job { Id = job.Id, Name = job.Name, Path = job.Path, Model = job.Model, Cost = job.Cost };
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

        private static string ModelSize(long bytes)
        { return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.CurrentCulture) + " МБ"; }

        private void Clean(bool interactive = true)
        {
            try
            {
                int count = 0;
                if (Directory.Exists(historyPath))
                {
                    foreach (string file in Directory.EnumerateFiles(historyPath, "*.pending"))
                    {
                        string name = Path.GetFileNameWithoutExtension(file);
                        Guid id;
                        if ((name.EndsWith(".txt") || name.EndsWith(".json")) && Guid.TryParseExact(Path.GetFileNameWithoutExtension(name), "N", out id))
                        { File.Delete(file); count++; }
                    }
                    foreach (string file in Directory.EnumerateFiles(historyPath, "*.txt"))
                    {
                        Guid id;
                        if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out id) && !File.Exists(Path.ChangeExtension(file, ".json")))
                        { File.Delete(file); count++; }
                    }
                }
                if (File.Exists(keyPath + ".pending")) { File.Delete(keyPath + ".pending"); count++; }
                if (interactive) SetStatus(count == 0 ? "Временных файлов приложения нет" : "Удалено временных файлов: " + count);
            }
            catch (Exception error)
            {
                if (!(error is IOException) && !(error is UnauthorizedAccessException)) throw;
                var failure = Diagnostic.FileOperation("STORAGE-CLEAN", "Не удалось очистить временные файлы.", error,
                    "Проверьте доступ к папке %LOCALAPPDATA%\\Govori.");
                if (interactive) ShowDiagnostic(failure.Message);
                else SetFailure(failure.Message);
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
                string content = File.ReadAllText(TextPath(job), Utf8);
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

        private void SaveText(Window owner = null)
        {
            Job job = Selected;
            if (!HasText(job)) return;
            var dialog = new SaveFileDialog { FileName = Path.GetFileNameWithoutExtension(job.Name) + "_текст.txt", Filter = "Текст UTF-8|*.txt", AddExtension = true };
            try
            {
                if (dialog.ShowDialog(owner ?? Window) != true) return;
                string target = Path.GetFullPath(dialog.FileName);
                if (target.StartsWith(historyPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    ShowDiagnostic(new Diagnostic("TXT-EXPORT-LOCATION", "Выберите папку для экспорта вне внутренней истории ГОВОРИ!.").Message, owner);
                    return;
                }
                File.Copy(TextPath(job), target, true);
                SetStatus("Текст сохранён: " + target);
            }
            catch (Exception error)
            { ShowFileFailure("TXT-EXPORT", "Не удалось сохранить TXT.", error, "Выберите другую папку или имя файла.", owner); }
        }

        private void DeleteText()
        {
            Job job = Selected;
            if (!HasText(job)) return;
            if (MessageBox.Show(Window, "Удалить текст задания «" + job.Name + "» из приложения?", "Удаление текста",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { File.Delete(TextPath(job)); SetResultLabel(job); Refresh(); SetStatus("Текст удалён из приложения"); }
            catch (Exception error)
            { ShowFileFailure("HISTORY-TEXT-DELETE", "Не удалось удалить текст из истории.", error, "Проверьте, не открыт ли TXT в другой программе."); }
        }

        private void Forget()
        {
            Job job = Selected;
            if (job == null || HasText(job)) return;
            try { File.Delete(RecordPath(job)); history.Remove(job); Refresh(); SetStatus("Задание убрано из истории"); }
            catch (Exception error)
            { ShowFileFailure("HISTORY-DELETE", "Не удалось убрать задание из истории.", error, "Проверьте доступ к папке %LOCALAPPDATA%\\Govori\\history."); }
        }
    }
}
