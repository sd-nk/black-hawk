using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LiveRomaji.Core;
using LiveRomaji.Models;
using LiveRomaji.Services;

namespace LiveRomaji;

public partial class MainWindow : Window
{
    private readonly List<CaptionEntry> _entries = new();
    private List<CaptionEntry> _filtered = new();
    private readonly ObservableCollection<DisplayRow> _view = new();
    private readonly LogStore _log = new();
    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _saveTimer;
    private readonly CancellationTokenSource _cts = new();

    private Pipeline? _pipeline;
    private LiveCaptionsSource? _source;
    private RomajiEngine? _romaji;
    private OverlayWindow? _overlay;
    private ScrollViewer? _scroll;

    private volatile bool _micMode;
    private bool _micHintShown;
    private bool _initialized, _paused, _connected, _dirty;
    private bool _scrolledAway, _captionsHidden, _captionsBusy, _applyingSplit;
    private int _page = 1, _pageSize, _buffer;
    private string _search = "";

    private bool Following => !_paused && _page == 1 && !_scrolledAway;

    public MainWindow()
    {
        InitializeComponent();
        Grid.ItemsSource = _view;
        BuildMenu();
        ApplySplit();
        DependencyPropertyDescriptor.FromProperty(DataGridColumn.WidthProperty, typeof(DataGridColumn))
            .AddValueChanged(LeftCol, OnSplitChanged);

        var s = AppSettings.Current;
        _pageSize = s.PageSize;
        PageSizeBtn.Content = $"{_pageSize}/page";
        Width = s.Width; Height = s.Height;
        if (s.Left.HasValue && s.Top.HasValue) { Left = s.Left.Value; Top = s.Top.Value; EnsureOnScreen(); }
        else { var wa = SystemParameters.WorkArea; Left = wa.Left + (wa.Width - Width) / 2; Top = wa.Top + (wa.Height - Height) / 2; }

        OverlaySwitch.IsChecked = s.ShowOverlay;
        RomajiSwitch.IsChecked = s.RomajiOn;
        MicSwitch.IsChecked = s.MicEnabled;
        _micMode = s.MicEnabled;
        DarkSlider.Value = s.BackgroundOpacity;
        SizeSlider.Value = s.OverlayFontSize;
        DarkLabel.Text = $"DARK {s.BackgroundOpacity}";
        SizeLabel.Text = $"SIZE {(int)s.OverlayFontSize}";
        LeftCol.Header = s.RomajiOn ? "ROMAJI" : "日本語";
        CaptionsBtn.Content = s.HideLiveCaptions ? "Show" : "Hide";
        _captionsHidden = s.HideLiveCaptions;

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _saveTimer.Tick += (_, _) => { if (_dirty) { _dirty = false; AppSettings.Save(); } };

        _initialized = true;
        RebuildFiltered();
        RebuildPage();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var loaded = _log.Load();
        loaded.Reverse();
        _entries.AddRange(loaded);
        RebuildFiltered();
        RebuildPage();

        var s = AppSettings.Current;
        var mode = s.RomajiEngine == "ime" ? RomajiMode.WindowsIme : RomajiMode.MeCab;
        _romaji = new RomajiEngine(mode, Dispatcher);
        _pipeline = new Pipeline(_romaji);
        _pipeline.EntryCreated += en => Dispatcher.InvokeAsync(() => OnCreated(en));
        _pipeline.EntryUpdated += en => Dispatcher.InvokeAsync(() => OnUpdated(en));

        _source = new LiveCaptionsSource(TimeSpan.FromMilliseconds(s.PollMs), s.FinalizeMs);
        _source.SegmentReady += seg => _pipeline!.EnqueueSeg(seg, _micMode ? SourceKind.Mic : SourceKind.System);
        _source.AvailabilityChanged += ok => Dispatcher.InvokeAsync(() => { _connected = ok; _overlay?.SetLive(ok); });
        _source.FirstText += () => Dispatcher.InvokeAsync(() => { AppSettings.Current.CaptionsReady = true; MarkDirty(); });

        _overlay = new OverlayWindow();
        _overlay.Provider = () => _entries;
        _overlay.SettingsChanged += MarkDirty;
        _overlay.HiddenByUser += () => { AppSettings.Current.ShowOverlay = false; OverlaySwitch.IsChecked = false; MarkDirty(); };
        _overlay.BackAtTop += () => _overlay.Rebuild(_entries, AppSettings.Current.RomajiOn);
        _overlay.SplitChanged += split => { AppSettings.Current.ColumnSplit = split; ApplySplit(); MarkDirty(); };
        _overlay.RomajiToggled += on => ToggleRomaji(on);
        _overlay.PauseRequested += () => TogglePause();
        _overlay.ClearRequested += () => ClearAll();
        _overlay.Rebuild(_entries, s.RomajiOn);
        if (s.ShowOverlay) _overlay.Show();

        try { await _romaji.InitAsync(); } catch { }
        EngineText.Text = _romaji.EngineName;
        _pipeline.Start();
        _source.Start();
        _statusTimer.Start();
        _saveTimer.Start();

        _ = BootstrapCaptionsAsync();
        UpdateStatus();
    }

    private async Task BootstrapCaptionsAsync()
    {
        try
        {
            var h = await LiveCaptionsController.EnsureAsync(_cts.Token);
            await Dispatcher.InvokeAsync(() =>
            {
                if (h == IntPtr.Zero) { StatusText.Text = "captions unavailable"; return; }
                LiveCaptionsController.Fix(h);
                var s = AppSettings.Current;
                if (s.HideLiveCaptions && s.CaptionsReady) { LiveCaptionsController.Hide(h); _captionsHidden = true; }
                else _captionsHidden = false;
                CaptionsBtn.Content = _captionsHidden ? "Show" : "Hide";
            });
        }
        catch (OperationCanceledException) { }
    }

    // ---- mic mode (LiveCaptions does the recognition; we just label + shade) ----
    private void OnMicToggle(object sender, RoutedEventArgs e)
    {
        _micMode = MicSwitch.IsChecked == true;
        AppSettings.Current.MicEnabled = _micMode;
        MarkDirty();

        if (_micMode && !_micHintShown)
        {
            _micHintShown = true;
            MessageBox.Show(this,
                "MIC mode ON — new rows will be shaded as microphone.\n\n" +
                "One-time setup for best recognition:\n" +
                "Open LiveCaptions → ⚙ settings → turn ON “Include microphone audio”.\n" +
                "Your voice is then transcribed by the same high-quality on-device engine as system audio.",
                "LiveRomaji — MIC", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        UpdateStatus();
    }

    // ---- pipeline ----
    private void OnCreated(CaptionEntry en)
    {
        _entries.Insert(0, en);
        if (_search.Length > 0) RebuildFiltered();

        if (Following)
        {
            if (Matches(en))
            {
                _view.Insert(0, new DisplayRow(en, AppSettings.Current.RomajiOn));
                while (_view.Count > _pageSize) { _view[^1].Detach(); _view.RemoveAt(_view.Count - 1); }
            }
        }
        else _buffer++;

        _overlay?.OnNewEntry(en, AppSettings.Current.RomajiOn);
        Empty.Visibility = _view.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateLabels();
    }

    private void OnUpdated(CaptionEntry en) => _ = _log.AppendAsync(en);

    // ---- table ----
    private bool Matches(CaptionEntry e) =>
        _search.Length == 0 ||
        e.Romaji.Contains(_search, StringComparison.OrdinalIgnoreCase) ||
        e.Japanese.Contains(_search, StringComparison.OrdinalIgnoreCase) ||
        e.English.Contains(_search, StringComparison.OrdinalIgnoreCase);

    private void RebuildFiltered()
    {
        _filtered = _search.Length == 0 ? _entries : _entries.Where(Matches).ToList();
    }

    private int TotalPages => Math.Max(1, (_filtered.Count + _pageSize - 1) / _pageSize);

    private void RebuildPage()
    {
        foreach (var r in _view) r.Detach();
        _view.Clear();
        _page = Math.Clamp(_page, 1, TotalPages);
        int start = (_page - 1) * _pageSize;
        foreach (var en in _filtered.Skip(start).Take(_pageSize))
            _view.Add(new DisplayRow(en, AppSettings.Current.RomajiOn) { Frozen = _paused });
        _scrolledAway = false;
        _scroll?.ScrollToTop();
        if (Following) _buffer = 0;
        Empty.Visibility = _view.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateLabels();
    }

    private void OnScroll(object sender, ScrollChangedEventArgs e)
    {
        _scroll ??= sender as ScrollViewer;
        bool atTop = e.VerticalOffset <= 2;
        if (!atTop && !_scrolledAway) _scrolledAway = true;
        else if (atTop && _scrolledAway)
        {
            _scrolledAway = false;
            if (!_paused && _page == 1) RebuildPage();
        }
        UpdateLabels();
    }

    private void UpdateLabels()
    {
        PageLabel.Text = $"{_page}/{TotalPages}";
        RowsLabel.Text = _filtered.Count.ToString();
        if (_buffer > 0 && !Following) { BufferBadge.Text = $"+{_buffer}"; BufferBadge.Visibility = Visibility.Visible; }
        else BufferBadge.Visibility = Visibility.Collapsed;
    }

    private void UpdateStatus()
    {
        int q = _pipeline?.Queued ?? 0;
        int len = _source?.LastRawLength ?? 0;
        string txt = _connected ? $"listening · {len} ch · {q} q"
            : (_captionsBusy ? "starting captions…" : "captions not found · Win+Ctrl+L");
        if (_micMode) txt += " · mic-mode";
        StatusText.Text = txt;
        UpdateLabels();
    }

    // ---- shared controls ----
    public void TogglePause()
    {
        _paused = !_paused;
        PauseBtn.Content = _paused ? "\uE768" : "\uE769";
        PauseBtn.Background = _paused ? (Brush)FindResource("Warn") : Brushes.Transparent;
        PauseBtn.Foreground = _paused ? new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A)) : (Brush)FindResource("Dim");
        foreach (var r in _view) r.Frozen = _paused;
        _overlay?.SetFrozen(_paused);
        if (!_paused) { _page = 1; RebuildPage(); _overlay?.Rebuild(_entries, AppSettings.Current.RomajiOn); }
        UpdateLabels();
    }

    public void ToggleRomaji(bool on)
    {
        AppSettings.Current.RomajiOn = on;
        RomajiSwitch.IsChecked = on;
        LeftCol.Header = on ? "ROMAJI" : "日本語";
        foreach (var r in _view) r.SetRomaji(on);
        _overlay?.SetRomaji(on);
        MarkDirty();
    }

    public void ClearAll()
    {
        if (_entries.Count == 0) return;
        if (MessageBox.Show(this, $"Clear {_entries.Count} rows?", "LiveRomaji", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _pipeline?.ClearPending();
        foreach (var r in _view) r.Detach();
        _entries.Clear();
        _buffer = 0;
        _ = _log.ClearAsync();
        RebuildFiltered();
        RebuildPage();
        _overlay?.Rebuild(_entries, AppSettings.Current.RomajiOn);
    }

    private void OnCaptionsToggle(object sender, RoutedEventArgs e) => _ = ToggleCaptionsAsync();

    private async Task ToggleCaptionsAsync()
    {
        if (_captionsBusy) return;
        _captionsBusy = true;
        try
        {
            var h = LiveCaptionsController.Find();
            if (h == IntPtr.Zero) h = await LiveCaptionsController.EnsureAsync(_cts.Token);
            if (h == IntPtr.Zero) return;
            if (_captionsHidden) LiveCaptionsController.Show(h); else LiveCaptionsController.Hide(h);
            _captionsHidden = !_captionsHidden;
            AppSettings.Current.HideLiveCaptions = _captionsHidden;
            CaptionsBtn.Content = _captionsHidden ? "Show" : "Hide";
            MarkDirty();
        }
        catch (OperationCanceledException) { }
        finally { _captionsBusy = false; }
    }

    private void OnOverlayToggle(object sender, RoutedEventArgs e)
    {
        bool on = OverlaySwitch.IsChecked == true;
        AppSettings.Current.ShowOverlay = on;
        if (on) { _overlay?.Show(); _overlay?.Rebuild(_entries, AppSettings.Current.RomajiOn); }
        else _overlay?.Hide();
        MarkDirty();
    }

    private void OnRomajiToggle(object sender, RoutedEventArgs e) => ToggleRomaji(RomajiSwitch.IsChecked == true);
    private void OnPause(object sender, RoutedEventArgs e) => TogglePause();
    private void OnClear(object sender, RoutedEventArgs e) => ClearAll();

    private void OnDark(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_initialized) return;
        AppSettings.Current.BackgroundOpacity = (int)DarkSlider.Value;
        DarkLabel.Text = $"DARK {(int)DarkSlider.Value}";
        _overlay?.ApplyAppearance();
        MarkDirty();
    }

    private void OnSize(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_initialized) return;
        AppSettings.Current.OverlayFontSize = (int)SizeSlider.Value;
        SizeLabel.Text = $"SIZE {(int)SizeSlider.Value}";
        _overlay?.ApplyAppearance();
        MarkDirty();
    }

    private void OnPrev(object sender, RoutedEventArgs e) { _page = Math.Max(1, _page - 1); RebuildPage(); }
    private void OnNext(object sender, RoutedEventArgs e) { _page = Math.Min(TotalPages, _page + 1); RebuildPage(); }
    private void OnPageSize(object sender, RoutedEventArgs e)
    {
        _pageSize = _pageSize switch { 10 => 25, 25 => 50, 50 => 100, _ => 10 };
        AppSettings.Current.PageSize = _pageSize;
        PageSizeBtn.Content = $"{_pageSize}/page";
        MarkDirty(); RebuildPage();
    }
    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        _search = SearchBox.Text.Trim();
        SearchHint.Visibility = _search.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _page = 1;
        RebuildFiltered(); RebuildPage();
    }

    // ---- column divider ----
    private void ApplySplit()
    {
        _applyingSplit = true;
        var split = AppSettings.Current.ColumnSplit;
        LeftCol.Width = new DataGridLength(split, DataGridLengthUnitType.Star);
        EnCol.Width = new DataGridLength(1 - split, DataGridLengthUnitType.Star);
        _applyingSplit = false;
    }

    private void OnSplitChanged(object? sender, EventArgs e)
    {
        if (_applyingSplit) return;
        double total = LeftCol.ActualWidth + EnCol.ActualWidth;
        if (total <= 0) return;
        var split = Math.Clamp(LeftCol.ActualWidth / total, 0.15, 0.85);
        AppSettings.Current.ColumnSplit = split;
        _overlay?.SetSplit(split);
        MarkDirty();
    }

    // ---- window ----
    private void OnTitleDrag(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
    private void OnMin(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();
    private void OnBounds(object sender, EventArgs e)
    {
        if (!_initialized || WindowState != WindowState.Normal) return;
        var s = AppSettings.Current;
        s.Left = Left; s.Top = Top; s.Width = Width; s.Height = Height;
        MarkDirty();
    }
    private void EnsureOnScreen()
    {
        var wa = SystemParameters.WorkArea;
        if (Left < wa.Left - Width + 80 || Left > wa.Right - 80 || Top < wa.Top - 40 || Top > wa.Bottom - 80)
        { Left = wa.Left + (wa.Width - Width) / 2; Top = wa.Top + (wa.Height - Height) / 2; }
    }
    private void MarkDirty() => _dirty = true;

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBoxBase) return;
        if (e.Key == Key.Space) { TogglePause(); e.Handled = true; }
        else if (e.Key == Key.Left && Keyboard.Modifiers == ModifierKeys.Control) { OnPrev(sender, e); e.Handled = true; }
        else if (e.Key == Key.Right && Keyboard.Modifiers == ModifierKeys.Control) { OnNext(sender, e); e.Handled = true; }
        else if (e.Key == Key.Home) { _scroll?.ScrollToTop(); e.Handled = true; }
    }

    private void BuildMenu()
    {
        var menu = new ContextMenu();
        var l = new MenuItem { Header = "Copy left" };
        l.Click += (_, _) => Copy((Grid.SelectedItem as DisplayRow)?.Left);
        var en = new MenuItem { Header = "Copy English" };
        en.Click += (_, _) => Copy((Grid.SelectedItem as DisplayRow)?.English);
        var jp = new MenuItem { Header = "Copy Japanese" };
        jp.Click += (_, _) => Copy((Grid.SelectedItem as DisplayRow)?.Japanese);
        menu.Items.Add(l); menu.Items.Add(en); menu.Items.Add(jp);
        Grid.ContextMenu = menu;
        Grid.PreviewMouseRightButtonDown += (_, e) =>
        {
            DependencyObject? d = e.OriginalSource as DependencyObject;
            while (d != null && d is not DataGridRow)
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            if (d is DataGridRow r) { Grid.SelectedItem = r.Item; r.IsSelected = true; }
        };
    }
    private static void Copy(string? t) { if (!string.IsNullOrEmpty(t)) try { Clipboard.SetText(t); } catch { } }

    private async void OnClosed(object? sender, EventArgs e)
    {
        try
        {
            _statusTimer.Stop(); _saveTimer.Stop();
            _cts.Cancel();
            _source?.Stop();
            if (_pipeline != null) await _pipeline.StopAsync();
            _romaji?.Dispose();
            foreach (var r in _view) r.Detach();
            _overlay?.ForceClose();
            AppSettings.Save();
        }
        catch { }
    }
}