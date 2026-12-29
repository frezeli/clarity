using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Clarity.Core;
using Microsoft.Win32;

namespace Clarity
{
    public sealed class CrosshairItem
    {
        public string Name { get; set; }
        public string File { get; set; }
        public BitmapSource Thumb { get; set; }
        public bool IsDefault { get; set; }
    }

    public partial class MainWindow : Window
    {
        CrosshairSettings _xh;
        bool _loadingXh = true;
        Version _latest;

        // Key capture: when set, the next key press goes to this callback.
        Button _captureBtn;
        Action<Hotkey> _captureDone;
        object _captureOldContent;

        public MainWindow()
        {
            InitializeComponent();
            SourceInitialized += (s, e) => DarkTitleBar();
            Loaded += async (s, e) => await Startup();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            timer.Tick += (s, e) => UpdateGameState();
            timer.Start();
            VersionText.Text = "v" + typeof(MainWindow).Assembly.GetName().Version.ToString(3);
        }

        // ================= startup / refresh =================

        async Task Startup()
        {
            CrosshairManager.EnsureDefaults();
            _xh = CrosshairSettings.Load();
            LoadCrosshairUi();
            UpdateGameState();

            if (Env.FiveMApp != null && ReShadeManager.InstalledVersion() != null)
            {
                try
                {
                    ReShadeManager.EnsureConfig();
                    var adopted = PresetManager.AdoptActivePreset();
                    // Picks up effects added in game since last time, so hotkeys turn those off too.
                    if (!Env.GameRunning()) PresetManager.SyncToggles();
                    if (adopted != null)
                        SetStatus($"Found your ReShade preset and copied it into Clarity as \"{adopted}\". The original file wasn't changed.");
                }
                catch (Exception ex) { SetStatus("Couldn't read the ReShade settings: " + ex.Message, true); }
            }
            RefreshAll();

            try { _latest = await ReShadeManager.LatestVersion(); RefreshHome(); }
            catch { /* offline is fine */ }
        }

        void RefreshAll()
        {
            RefreshHome();
            RefreshPresets();
            RefreshPacks();
        }

        void RefreshHome()
        {
            FiveMPath.Text = Env.FiveMApp ?? "FiveM wasn't found. Click Change… and pick FiveM.exe.";
            var inst = ReShadeManager.InstalledVersion();
            if (Env.FiveMApp == null) ReShadeStatus.Text = "Set your FiveM folder first.";
            else if (inst == null)
                ReShadeStatus.Text = ReShadeManager.ForeignDllPresent()
                    ? "Not installed. Another dxgi.dll mod is in plugins; Clarity will back it up when you install."
                    : "Not installed.";
            else
                ReShadeStatus.Text = $"Installed: version {inst}" +
                    (_latest == null ? "" : _latest > inst ? $"  ·  version {_latest} is available" : "  ·  up to date");

            InstallBtn.Content = inst == null ? "Install ReShade" : (_latest != null && _latest > inst ? $"Update to {_latest}" : "Reinstall");
            InstallBtn.IsEnabled = Env.FiveMApp != null;
            UninstallBtn.IsEnabled = inst != null;
            OverlayKeyBtn.Content = ReShadeManager.OverlayKey().ToString();
            OverlayKeyBtn.IsEnabled = inst != null;
        }

        void UpdateGameState()
        {
            bool running = Env.GameRunning();
            GameState.Text = running ? "FiveM is running" : "FiveM is closed";
            GameDot.Fill = (Brush)FindResource(running ? "Good" : "SubText");
        }

        void SetStatus(string text, bool error = false)
        {
            Status.Text = text;
            Status.Foreground = (Brush)FindResource(error ? "Bad" : "SubText");
            Status.ToolTip = text;
        }

        /// <summary>Runs an action with the UI locked, routing progress and errors to the status bar.</summary>
        async Task<bool> Run(Func<IProgress<string>, Task> work, string done = null)
        {
            Root.IsEnabled = false;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                await work(new Progress<string>(s => SetStatus(s)));
                if (done != null) SetStatus(done);
                return true;
            }
            catch (Exception ex)
            {
                string msg = ex is UserError ? ex.Message
                    : ex is HttpRequestException || ex is TaskCanceledException ? "Network problem: couldn't download. Check your connection and try again."
                    : ex is UnauthorizedAccessException || ex is IOException ? "A file is in use or locked. Close FiveM and try again.\n\n" + ex.Message
                    : "Something went wrong: " + ex.Message;
                SetStatus(msg.Split('\n')[0], true);
                MessageBox.Show(this, msg, "Clarity", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            finally
            {
                Mouse.OverrideCursor = null;
                Root.IsEnabled = true;
                RefreshAll();
            }
        }

        Task<bool> Run(Action work, string done) => Run(p => { work(); return Task.CompletedTask; }, done);

        void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (HomePage == null || GalleryPage == null) return; // fires during InitializeComponent
            var target = (string)((RadioButton)sender).Tag;
            foreach (FrameworkElement page in new FrameworkElement[] { HomePage, CrosshairPage, PresetsPage, PacksPage, GalleryPage })
                page.Visibility = page.Name == target ? Visibility.Visible : Visibility.Collapsed;
            if (target == "PresetsPage") RefreshPresets();
            if (target == "PacksPage") RefreshPacks();
            if (target == "GalleryPage" && _gallery == null) _ = LoadGallery();
        }

        // ================= home =================

        void ChangeFiveM_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Title = "Find FiveM.exe", Filter = "FiveM|FiveM.exe|All files|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            if (!Env.SetFiveMLocation(dlg.FileName))
            {
                MessageBox.Show(this, "That doesn't look like a FiveM install (no FiveM.app folder next to it).", "Clarity");
                return;
            }
            SetStatus("FiveM folder set.");
            RefreshAll();
        }

        async void Install_Click(object sender, RoutedEventArgs e)
        {
            await Run(async p =>
            {
                await ReShadeManager.Install(p);
                PresetManager.AdoptActivePreset();
                var def = PresetManager.EnsureDefault();
                var active = ReShadeManager.ActivePreset();
                if (active == null || !File.Exists(active))
                    PresetManager.Activate(def ?? PresetManager.List().First().Path);
                CrosshairManager.Apply(_xh);
            }, "ReShade is installed. Launch FiveM and press " + ReShadeManager.OverlayKey() + " in game to open the ReShade menu.");
        }

        async void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, "Remove ReShade from FiveM?\n\nYour presets, shaders and crosshairs are kept, so reinstalling restores everything.",
                    "Clarity", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await Run(ReShadeManager.Uninstall, "ReShade removed. FiveM will start without it.");
        }

        void OverlayKey_Click(object sender, RoutedEventArgs e) =>
            CaptureKey(OverlayKeyBtn, k =>
            {
                if (k.IsEmpty) return;
                ReShadeManager.SetOverlayKey(k);
                SetStatus($"ReShade menu key set to {k}.");
            });

        // ================= hotkey capture =================

        void CaptureKey(Button btn, Action<Hotkey> done)
        {
            CancelCapture();
            _captureBtn = btn;
            _captureDone = done;
            _captureOldContent = btn.Content;
            btn.Content = "Press a key…";
            SetStatus("Press the key you want (Esc cancels, Backspace clears).");
        }

        void CancelCapture()
        {
            if (_captureBtn == null) return;
            _captureBtn.Content = _captureOldContent;
            _captureBtn = null;
            _captureDone = null;
        }

        void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_captureBtn == null || Hotkey.IsModifierOnly(e)) return;
            e.Handled = true;
            var done = _captureDone;
            CancelCapture();
            if (e.Key == Key.Escape) { SetStatus("Cancelled."); return; }
            var k = (e.Key == Key.Back || e.Key == Key.Delete) ? new Hotkey() : Hotkey.FromKeyEvent(e);
            try { done(k); }
            catch (Exception ex) { SetStatus(ex.Message, true); }
            RefreshAll();
            LoadCrosshairUi();
        }

        // ================= crosshair =================

        void LoadCrosshairUi()
        {
            if (_xh == null) return;
            _loadingXh = true;
            HideNativeChk.IsChecked = _xh.HideNative;
            HideRadiusSlider.Value = _xh.HideRadius;
            ShowChk.IsChecked = _xh.Show;
            ScaleSlider.Value = _xh.Scale;
            OpacitySlider.Value = _xh.Opacity * 100;
            OffXSlider.Value = _xh.OffsetX;
            OffYSlider.Value = _xh.OffsetY;
            ToggleKeyBtn.Content = _xh.Toggle.ToString();

            var items = CrosshairManager.All().Select(f =>
            {
                BitmapSource bmp = null;
                try { bmp = CrosshairManager.LoadBitmap(f); } catch { }
                var name = Path.GetFileName(f);
                return new CrosshairItem { File = name, Name = Path.GetFileNameWithoutExtension(f), Thumb = bmp, IsDefault = CrosshairManager.IsDefault(name) };
            }).Where(i => i.Thumb != null).ToList();
            CrosshairList.ItemsSource = items;
            CrosshairList.SelectedItem = items.FirstOrDefault(i => i.File.Equals(_xh.Image, StringComparison.OrdinalIgnoreCase)) ?? items.FirstOrDefault();
            _loadingXh = false;
            UpdateCrosshairPreview();
        }

        void Xh_Changed(object sender, RoutedEventArgs e)
        {
            if (_loadingXh || _xh == null) return;
            _xh.HideNative = HideNativeChk.IsChecked == true;
            _xh.HideRadius = HideRadiusSlider.Value;
            _xh.Show = ShowChk.IsChecked == true;
            _xh.Scale = ScaleSlider.Value;
            _xh.Opacity = OpacitySlider.Value / 100.0;
            _xh.OffsetX = OffXSlider.Value;
            _xh.OffsetY = OffYSlider.Value;
            if (CrosshairList.SelectedItem is CrosshairItem it) _xh.Image = it.File;
            _xh.Save();
            UpdateCrosshairPreview();
            ApplyHint.Text = "Changes saved in Clarity. Press Apply to send them to the game.";
            ApplyHint.Foreground = (Brush)FindResource("Warn");
        }

        // Slider.ValueChanged has a different signature; route it to the same handler.
        void Xh_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => Xh_Changed(sender, (RoutedEventArgs)e);
        void Xh_Changed(object sender, SelectionChangedEventArgs e) => Xh_Changed(sender, (RoutedEventArgs)e);

        void UpdateCrosshairPreview()
        {
            if (_xh == null) return;
            HideRadiusText.Text = $"{_xh.HideRadius:0} px";
            ScaleText.Text = $"{_xh.Scale:0.##}×";
            OpacityText.Text = $"{_xh.Opacity * 100:0}%";
            OffXText.Text = $"{_xh.OffsetX:0} px";
            OffYText.Text = $"{_xh.OffsetY:0} px";

            HideArea.Width = HideArea.Height = _xh.HideRadius * 2;
            HideArea.Visibility = _xh.HideNative ? Visibility.Visible : Visibility.Collapsed;
            FakeReticle.Visibility = _xh.HideNative ? Visibility.Collapsed : Visibility.Visible;

            var it = CrosshairList.SelectedItem as CrosshairItem;
            RemoveXhBtn.IsEnabled = it != null && !it.IsDefault;
            if (_xh.Show && it?.Thumb != null)
            {
                PreviewImg.Source = it.Thumb;
                PreviewImg.Width = it.Thumb.PixelWidth * _xh.Scale;
                PreviewImg.Height = it.Thumb.PixelHeight * _xh.Scale;
                PreviewImg.Opacity = _xh.Opacity;
                PreviewImg.RenderTransform = new TranslateTransform(_xh.OffsetX, _xh.OffsetY);
                PreviewImg.Visibility = Visibility.Visible;
            }
            else PreviewImg.Visibility = Visibility.Collapsed;

            PreviewNote.Text = _xh.HideNative
                ? "Dashed circle = the area where GTA's crosshair gets hidden. Make it just big enough to cover it."
                : "The small white dot stands in for GTA's own crosshair.";
        }

        async void ApplyCrosshair_Click(object sender, RoutedEventArgs e)
        {
            bool running = Env.GameRunning();
            await Run(() => CrosshairManager.Apply(_xh),
                running ? "Crosshair saved. FiveM is running, so restart the game to see it."
                        : "Crosshair applied to all your presets. Launch FiveM to use it.");
            ApplyHint.Text = running ? "Restart FiveM to load the new crosshair." : "Applied ✓";
            ApplyHint.Foreground = (Brush)FindResource(running ? "Warn" : "Good");
        }

        void AddCrosshair_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Title = "Add crosshair images", Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif", Multiselect = true };
            if (dlg.ShowDialog(this) == true) AddCrosshairs(dlg.FileNames);
        }

        bool AddCrosshairs(string[] files)
        {
            string last = null;
            foreach (var f in files)
            {
                try { last = CrosshairManager.AddUserImage(f); }
                catch (UserError ex) { SetStatus(ex.Message, true); }
            }
            if (last == null) return false;
            _xh.Image = Path.GetFileName(last);
            _xh.Save();
            LoadCrosshairUi();
            SetStatus($"Added {files.Length} crosshair{(files.Length == 1 ? "" : "s")}. Press Apply on the Crosshair page to use it in game.");
            return true;
        }

        void RemoveCrosshair_Click(object sender, RoutedEventArgs e)
        {
            if (!(CrosshairList.SelectedItem is CrosshairItem it) || it.IsDefault) return;
            try
            {
                CrosshairManager.RemoveUserImage(Path.Combine(CrosshairManager.Dir, it.File));
                _xh.Image = CrosshairManager.DefaultImage;
                _xh.Save();
                LoadCrosshairUi();
            }
            catch (Exception ex) { SetStatus(ex.Message, true); }
        }

        void OpenCrosshairs_Click(object sender, RoutedEventArgs e) => Env.OpenFolder(CrosshairManager.Dir);

        void ToggleKey_Click(object sender, RoutedEventArgs e) =>
            CaptureKey(ToggleKeyBtn, k =>
            {
                _xh.Toggle = k;
                _xh.Save();
                if (Env.FiveMApp != null && ReShadeManager.InstalledVersion() != null) CrosshairManager.Apply(_xh);
                SetStatus(k.IsEmpty ? "Toggle hotkey cleared." : $"Crosshair toggle hotkey set to {k}.");
            });

        void ClearToggleKey_Click(object sender, RoutedEventArgs e)
        {
            _xh.Toggle = new Hotkey();
            _xh.Save();
            ToggleKeyBtn.Content = _xh.Toggle.ToString();
            ApplyHint.Text = "Changes saved in Clarity. Press Apply to send them to the game.";
        }

        // ================= presets =================

        PresetInfo SelectedPreset => PresetList.SelectedItem as PresetInfo;

        void RefreshPresets()
        {
            var keep = SelectedPreset?.Path;
            var list = PresetManager.List();
            PresetList.ItemsSource = list;
            PresetList.SelectedItem = list.FirstOrDefault(p => p.Path == keep) ?? list.FirstOrDefault(p => p.Active);
            PresetsEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            FixShadersBtn.IsEnabled = list.Any(p => p.HasMissing);
            PresetList_SelectionChanged(null, null);
        }

        void PresetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var p = SelectedPreset;
            UsePresetBtn.IsEnabled = p != null && (!p.Active || p.TurnedOff);
            PresetKeyBtn.IsEnabled = DeletePresetBtn.IsEnabled = p != null;
            ClearPresetKeyBtn.IsEnabled = p != null && !p.Key.IsEmpty;
            if (_captureBtn != PresetKeyBtn) PresetKeyBtn.Content = p == null || p.Key.IsEmpty ? "Set hotkey" : "Hotkey: " + p.Key;
        }

        void ImportPreset_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Title = "Import ReShade presets", Filter = "ReShade presets|*.ini;*.txt;*.zip", Multiselect = true };
            if (dlg.ShowDialog(this) == true) _ = ImportPresets(dlg.FileNames);
        }

        async Task<int> ImportPresets(string[] files)
        {
            int n = 0;
            await Run(() => { foreach (var f in files) n += PresetManager.Import(f).Count; }, null);
            if (n == 0) return 0;
            var missing = PresetManager.List().Where(p => p.HasMissing).SelectMany(p => p.Missing).Distinct().ToList();
            SetStatus($"Imported {n} preset{(n == 1 ? "" : "s")}.");
            if (missing.Count > 0 && Env.FiveMApp != null &&
                MessageBox.Show(this, $"Your presets use {missing.Count} shader file(s) that aren't installed:\n\n{string.Join(", ", missing.Take(12))}{(missing.Count > 12 ? "…" : "")}\n\nDownload them from the official shader repositories now?",
                    "Clarity", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                await FixShaders();
            return n;
        }

        async void FixShaders_Click(object sender, RoutedEventArgs e) => await FixShaders();

        async Task FixShaders()
        {
            System.Collections.Generic.List<string> unknown = null;
            int installed = 0;
            await Run(async p =>
            {
                if (Env.FiveMApp == null) throw new UserError("Set your FiveM folder on the Home page first.");
                var missing = PresetManager.List().SelectMany(x => x.Missing).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (missing.Count == 0) return;
                p.Report("Looking up shaders…");
                var (pkgs, unk) = await ShaderManager.Resolve(missing);
                unknown = unk;
                foreach (var pkg in pkgs) { await ShaderManager.InstallPackage(pkg, p); installed++; }
            }, null);
            if (unknown == null) return;
            var msg = installed > 0 ? $"Installed {installed} shader package{(installed == 1 ? "" : "s")}." : "Nothing to download.";
            if (unknown.Count > 0)
            {
                msg += $" {unknown.Count} shader(s) aren't in ReShade's official list; get them from the preset's author: {string.Join(", ", unknown)}";
                MessageBox.Show(this, msg, "Clarity", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            SetStatus(msg, unknown.Count > 0);
        }

        async void UsePreset_Click(object sender, RoutedEventArgs e)
        {
            var p = SelectedPreset;
            if (p == null || (p.Active && !p.TurnedOff)) return;
            if (ReShadeManager.InstalledVersion() == null) { SetStatus("Install ReShade on the Home page first.", true); return; }
            await Run(() => { PresetManager.TurnOn(p.Path); CrosshairManager.InjectInto(p.Path, _xh); PresetManager.Activate(p.Path); },
                $"\"{p.Name}\" is now your active preset." + (Env.GameRunning() ? " Restart FiveM to load it." : ""));
        }

        void PresetKey_Click(object sender, RoutedEventArgs e)
        {
            var p = SelectedPreset;
            if (p == null) return;
            CaptureKey(PresetKeyBtn, k =>
            {
                if (ReShadeManager.InstalledVersion() == null) throw new UserError("Install ReShade first.");
                PresetManager.SetHotkey(p.Path, k);
                SetStatus((k.IsEmpty ? $"Hotkey removed from \"{p.Name}\"." : $"Press {k} in game for \"{p.Name}\", and again to turn it off or on.") +
                    (Env.GameRunning() ? " Restart FiveM first." : ""));
            });
        }

        async void ClearPresetKey_Click(object sender, RoutedEventArgs e)
        {
            var p = SelectedPreset;
            if (p == null) return;
            await Run(() => PresetManager.SetHotkey(p.Path, new Hotkey()), $"Hotkey removed from \"{p.Name}\".");
        }

        async void DeletePreset_Click(object sender, RoutedEventArgs e)
        {
            var p = SelectedPreset;
            if (p == null) return;
            if (p.Active) { SetStatus("That's your active preset. Switch to another one before deleting it.", true); return; }
            if (MessageBox.Show(this, $"Delete \"{p.Name}\"?\n\nA copy is kept in Clarity's Backup folder.", "Clarity",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await Run(() => PresetManager.Delete(p.Path), $"Deleted \"{p.Name}\".");
        }

        void OpenPresets_Click(object sender, RoutedEventArgs e) => Env.OpenFolder(PresetManager.Dir);

        // ================= packs =================

        PackInfo SelectedPack => PackList.SelectedItem as PackInfo;

        void RefreshPacks()
        {
            var keep = SelectedPack?.Id;
            var list = PackManager.List();
            PackList.ItemsSource = list;
            PackList.SelectedItem = list.FirstOrDefault(p => p.Id == keep) ?? list.FirstOrDefault();
            PacksEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            PackList_SelectionChanged(null, null);
        }

        void PackList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var p = SelectedPack;
            TogglePackBtn.IsEnabled = RemovePackBtn.IsEnabled = p != null;
            TogglePackBtn.Content = p != null && p.Enabled ? "Turn off" : "Turn on";
            ReapplyPackBtn.IsEnabled = p != null && p.Enabled && p.NeedsReapply;
        }

        void ImportPack_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Title = "Import FPS / graphics pack", Filter = "Pack archives|*.zip", Multiselect = true };
            if (dlg.ShowDialog(this) == true) _ = ImportPacks(dlg.FileNames);
        }

        void ImportPackFolder_Click(object sender, RoutedEventArgs e)
        {
            // WPF on .NET 4.8 has no folder picker; pick any file inside the pack folder instead.
            var dlg = new OpenFileDialog { Title = "Pick any file inside the pack's folder", Filter = "All files|*.*", CheckFileExists = true };
            if (dlg.ShowDialog(this) == true) _ = ImportPacks(new[] { Path.GetDirectoryName(dlg.FileName) });
        }

        Task<bool> ImportPacks(string[] sources)
        {
            return Run(() =>
            {
                foreach (var s in sources)
                {
                    var pack = PackManager.Import(s);
                    if (Env.FiveMApp != null && !Env.GameRunning()) PackManager.Enable(pack);
                }
            }, Env.GameRunning()
                ? "Pack imported. Close FiveM, then turn it on."
                : $"Pack{(sources.Length == 1 ? "" : "s")} imported and turned on. Restart FiveM to load {(sources.Length == 1 ? "it" : "them")}.");
        }

        async void TogglePack_Click(object sender, RoutedEventArgs e)
        {
            var p = SelectedPack;
            if (p == null) return;
            if (p.Enabled) await Run(() => PackManager.Disable(p), $"\"{p.Name}\" is off. Original files restored.");
            else await Run(() => PackManager.Enable(p), $"\"{p.Name}\" is on.");
        }

        async void ReapplyPack_Click(object sender, RoutedEventArgs e)
        {
            var p = SelectedPack;
            if (p == null) return;
            await Run(() => PackManager.Enable(p), $"\"{p.Name}\" re-applied.");
        }

        async void RemovePack_Click(object sender, RoutedEventArgs e)
        {
            var p = SelectedPack;
            if (p == null) return;
            if (MessageBox.Show(this, $"Remove \"{p.Name}\"?" + (p.Enabled ? "\n\nIt'll be turned off first and the original files put back." : ""),
                    "Clarity", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await Run(() => PackManager.Remove(p), $"Removed \"{p.Name}\".");
        }

        void OpenPacks_Click(object sender, RoutedEventArgs e) => Env.OpenFolder(PackManager.Root);

        // ================= gallery =================

        System.Collections.Generic.List<GalleryItem> _gallery;
        string _galleryFilter = "";

        async Task LoadGallery()
        {
            GalleryList.ItemsSource = null;
            GalleryEmpty.Text = "Loading the gallery…";
            GalleryEmpty.Visibility = Visibility.Visible;
            try
            {
                _gallery = await GalleryManager.Load();
                ShowGallery();
            }
            catch (UserError ex)
            {
                _gallery = null;
                GalleryEmpty.Text = ex.Message;
            }
        }

        void ShowGallery()
        {
            if (_gallery == null) return;
            var items = _gallery.Where(i => _galleryFilter.Length == 0 || i.Type == _galleryFilter).ToList();
            GalleryList.ItemsSource = items;
            GalleryEmpty.Text = _galleryFilter == "pack"
                ? "No FPS packs in the gallery yet. Creators can submit their own packs on GitHub."
                : "Nothing here yet.";
            GalleryEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void GalleryFilter_Checked(object sender, RoutedEventArgs e)
        {
            _galleryFilter = (string)((RadioButton)sender).Tag ?? "";
            if (GalleryList != null) ShowGallery();
        }

        async void RefreshGallery_Click(object sender, RoutedEventArgs e) => await LoadGallery();

        async void GalleryInstall_Click(object sender, RoutedEventArgs e)
        {
            if (!(((FrameworkElement)sender).Tag is GalleryItem item) || item.Installed) return;
            string path = null;
            if (!await Run(async p => path = await GalleryManager.Download(item, p), null) || path == null) return;

            bool ok;
            switch (item.Type)
            {
                case "preset": ok = await ImportPresets(new[] { path }) > 0; break;
                case "crosshair": ok = AddCrosshairs(new[] { path }); break;
                default: ok = await ImportPacks(new[] { path }); break;
            }
            try { Directory.Delete(Path.GetDirectoryName(path), true); } catch { }
            if (!ok) return;
            GalleryManager.MarkInstalled(item);
            item.Installed = true;
            ShowGallery();
            if (item.Type == "preset")
                SetStatus($"\"{item.Name}\" added to your presets. Pick it on the Presets page and press \"Use this preset\".");
        }

        // ================= drag & drop =================

        void Window_Drop(object sender, DragEventArgs e)
        {
            if (!(e.Data.GetData(DataFormats.FileDrop) is string[] paths) || paths.Length == 0) return;
            bool onPacks = PacksPage.Visibility == Visibility.Visible;
            string Ext(string p) => Path.GetExtension(p).ToLowerInvariant();

            var images = paths.Where(p => new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif" }.Contains(Ext(p))).ToArray();
            if (images.Length > 0) AddCrosshairs(images);

            var packs = paths.Where(p => Directory.Exists(p) || (onPacks && Ext(p) == ".zip")).ToArray();
            var presets = paths.Where(p => Ext(p) == ".ini" || Ext(p) == ".txt" || (!onPacks && Ext(p) == ".zip")).ToArray();
            if (packs.Length > 0) _ = ImportPacks(packs);
            else if (presets.Length > 0) _ = ImportPresets(presets);
        }

        // ================= window chrome =================

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        void DarkTitleBar()
        {
            var h = new WindowInteropHelper(this).Handle;
            int on = 1, caption = 0x00211A17; // COLORREF (BGR) of the sidebar colour #171A21
            DwmSetWindowAttribute(h, 20, ref on, 4);      // DWMWA_USE_IMMERSIVE_DARK_MODE
            DwmSetWindowAttribute(h, 35, ref caption, 4); // DWMWA_CAPTION_COLOR (Windows 11)
        }
    }
}
