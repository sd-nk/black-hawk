using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LiveRomaji.Models;

namespace LiveRomaji;

public partial class OverlayWindow : Window
{
    private const int PageSize = 8;
    private readonly ObservableCollection<DisplayRow> _rows = new();
    private bool _allowClose, _frozen, _scrolledAway, _applyingSplit;
    private int _page = 1, _buffer;

    public Func<IReadOnlyList<CaptionEntry>>? Provider;

    public event Action? SettingsChanged;
    public event Action? HiddenByUser;
    public event Action? BackAtTop;
    public event Action<double>? SplitChanged;
    public event Action<bool>? RomajiToggled;
    public event Action? PauseRequested;
    public event Action? ClearRequested;

    private bool Following => !_frozen && _page == 1 && !_scrolledAway;
    private int TotalPages
    {
        get
        {
            int n = Provider?.Invoke().Count ?? _rows.Count;
            return Math.Max(1, (n + PageSize - 1) / PageSize);
        }
    }

    public OverlayWindow()
    {
        InitializeComponent();
        Grid.ItemsSource = _rows;
        BuildMenu();
        ApplySplit();
        DependencyPropertyDescriptor.FromProperty(DataGridColumn.WidthProperty, typeof(DataGridColumn))
            .AddValueChanged(LeftCol, OnSplitChanged);

        var s = AppSettings.Current;
        Width = s.OverlayWidth; Height = s.OverlayHeight;
        if (s.OverlayLeft.HasValue && s.OverlayTop.HasValue) { Left = s.OverlayLeft.Value; Top = s.OverlayTop.Value; }
        else { var wa = SystemParameters.WorkArea; Left = wa.Left + (wa.Width - Width) / 2; Top = wa.Bottom - Height - 80; }
        RomajiBtn.IsChecked = s.RomajiOn;
        ApplyAppearance();
        UpdateBar();
    }

    public void ApplyAppearance()
    {
        var s = AppSettings.Current;
        byte a = (byte)Math.Round(255 * s.BackgroundOpacity / 100.0);
        Root.Background = new SolidColorBrush(Color.FromArgb(a, 0, 0, 0));
        Grid.FontSize = s.OverlayFontSize;
        LeftCol.Header = s.RomajiOn ? "ROMAJI" : "日本語";
    }

    public void OnNewEntry(CaptionEntry e, bool romaji)
    {
        if (Following)
        {
            _rows.Insert(0, new DisplayRow(e, romaji));
            while (_rows.Count > PageSize) { _rows[^1].Detach(); _rows.RemoveAt(_rows.Count - 1); }
        }
        else _buffer++;
        Empty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateBar();
    }

    public void Rebuild(IReadOnlyList<CaptionEntry> entries, bool romaji)
    {
        foreach (var r in _rows) r.Detach();
        _rows.Clear();
        _page = Math.Clamp(_page, 1, TotalPages);
        foreach (var e in entries.Skip((_page - 1) * PageSize).Take(PageSize))
            _rows.Add(new DisplayRow(e, romaji) { Frozen = _frozen });
        _scrolledAway = false;
        if (Following) _buffer = 0;
        Empty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_rows.Count > 0) Grid.ScrollIntoView(_rows[0]);
        UpdateBar();
    }

    public void SetFrozen(bool frozen)
    {
        _frozen = frozen;
        foreach (var r in _rows) r.Frozen = frozen;
        PauseBtn.Content = frozen ? "\uE768" : "\uE769";
        PauseBtn.Background = frozen ? (Brush)FindResource("Warn") : Brushes.Transparent;
        PauseBtn.Foreground = frozen ? new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A)) : new SolidColorBrush(Color.FromArgb(0xBB, 0xFF, 0xFF, 0xFF));
        if (!frozen) _page = 1;
        UpdateBar();
    }

    public void SetRomaji(bool on)
    {
        RomajiBtn.IsChecked = on;
        foreach (var r in _rows) r.SetRomaji(on);
        LeftCol.Header = on ? "ROMAJI" : "日本語";
    }

    public void SetLive(bool live) => LiveDot.Fill = live
        ? new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D))
        : new SolidColorBrush(Color.FromRgb(0xE5, 0xA5, 0x4D));

    public void SetSplit(double split)
    {
        _applyingSplit = true;
        LeftCol.Width = new DataGridLength(split, DataGridLengthUnitType.Star);
        EnCol.Width = new DataGridLength(1 - split, DataGridLengthUnitType.Star);
        _applyingSplit = false;
    }
    private void ApplySplit() => SetSplit(AppSettings.Current.ColumnSplit);

    private void OnSplitChanged(object? sender, EventArgs e)
    {
        if (_applyingSplit) return;
        double total = LeftCol.ActualWidth + EnCol.ActualWidth;
        if (total <= 0) return;
        SplitChanged?.Invoke(Math.Clamp(LeftCol.ActualWidth / total, 0.15, 0.85));
    }

    private void OnPrevPage(object sender, RoutedEventArgs e) { _page = Math.Max(1, _page - 1); RebuildFromProvider(); }
    private void OnNextPage(object sender, RoutedEventArgs e) { _page = Math.Min(TotalPages, _page + 1); RebuildFromProvider(); }
    private void RebuildFromProvider() { var p = Provider?.Invoke(); if (p != null) Rebuild(p, AppSettings.Current.RomajiOn); }

    private void OnRomajiClick(object sender, RoutedEventArgs e) => RomajiToggled?.Invoke(RomajiBtn.IsChecked == true);
    private void OnPauseClick(object sender, RoutedEventArgs e) => PauseRequested?.Invoke();
    private void OnClearClick(object sender, RoutedEventArgs e) => ClearRequested?.Invoke();

    private void UpdateBar()
    {
        PageLabel.Text = $"{_page}/{TotalPages}";
        if (_buffer > 0 && !Following) { BufferBadge.Text = $"+{_buffer}"; BufferBadge.Visibility = Visibility.Visible; }
        else BufferBadge.Visibility = Visibility.Collapsed;
    }

    private void OnScroll(object sender, ScrollChangedEventArgs e)
    {
        bool atTop = e.VerticalOffset <= 2;
        if (!atTop) _scrolledAway = true;
        else if (_scrolledAway) { _scrolledAway = false; BackAtTop?.Invoke(); }
    }

    public void ForceClose() { _allowClose = true; Close(); }

    private void OnGripDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void OnBounds(object sender, EventArgs e)
    {
        if (WindowState != WindowState.Normal) return;
        var s = AppSettings.Current;
        s.OverlayLeft = Left; s.OverlayTop = Top; s.OverlayWidth = Width; s.OverlayHeight = Height;
        SettingsChanged?.Invoke();
    }

    private void OnClosing(object sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        Hide();
        HiddenByUser?.Invoke();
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
}