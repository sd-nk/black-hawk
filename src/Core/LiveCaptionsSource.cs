using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace LiveRomaji.Core;

public sealed class LiveCaptionsSource
{
    public event Action<Seg>? SegmentReady;
    public event Action<bool>? AvailabilityChanged;
    public event Action? FirstText;

    private readonly CancellationTokenSource _cts = new();
    private readonly CaptionSegmenter _segmenter = new();
    private readonly TimeSpan _poll;

    private AutomationElement? _text;
    private IntPtr _hwnd;
    private bool _connected, _firstSeen;
    private DateTime _lastChange = DateTime.UtcNow;
    private DateTime _lastReattach = DateTime.UtcNow;

    public bool IsConnected => _connected;
    public int LastRawLength { get; private set; }
    public DateTime LastChangeUtc => _lastChange;

    public LiveCaptionsSource(TimeSpan poll, int finalizeMs)
    {
        var ms = Math.Clamp(poll.TotalMilliseconds, 30, 2000);
        _poll = TimeSpan.FromMilliseconds(Math.Min(ms, 60));
    }

    public void Start() => _ = Task.Run(() => LoopAsync(_cts.Token));
    public void Stop() => _cts.Cancel();

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var hwnd = LiveCaptionsController.Find();
                if (hwnd == IntPtr.Zero)
                {
                    _text = null; SetConnected(false);
                    await Task.Delay(700, ct); continue;
                }

                var now = DateTime.UtcNow;
                bool stale = (now - _lastChange).TotalSeconds > 3 && (now - _lastReattach).TotalSeconds > 1.5;
                bool periodic = (now - _lastReattach).TotalSeconds > 10;
                bool wasNull = _text is null;
                if (wasNull || hwnd != _hwnd || stale || periodic)
                {
                    _text = Attach(hwnd);
                    _hwnd = hwnd;
                    _lastReattach = now;
                    if (_text is null) { SetConnected(false); await Task.Delay(500, ct); continue; }
                    if (wasNull) _segmenter.Seed(Read(_text));
                }
                SetConnected(true);

                string raw = Read(_text);
                LastRawLength = raw.Length;
                if (!_firstSeen && raw.Length > 0) { _firstSeen = true; FirstText?.Invoke(); }
                if (raw.Length > 0) _lastChange = now;

                foreach (var s in _segmenter.Update(raw, now)) SegmentReady?.Invoke(s);

                await Task.Delay(_poll, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception)
            {
                _text = null; SetConnected(false);
                try { await Task.Delay(500, ct); } catch { break; }
            }
        }
        SetConnected(false);
    }

    private static AutomationElement? Attach(IntPtr hwnd)
    {
        try
        {
            var window = AutomationElement.FromHandle(hwnd);
            var tb = window.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, "CaptionsTextBlock"));
            if (tb != null) return tb;
            var all = window.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
            if (all.Count > 0) return all[all.Count - 1];
            return window;
        }
        catch { return null; }
    }

    private static string Read(AutomationElement el)
    {
        try
        {
            string name = el.Current.Name ?? "";
            if (name.Length > 0) return TextUtil.NormalizeCaptions(name);
        }
        catch { }
        try
        {
            if (el.TryGetCurrentPattern(TextPattern.Pattern, out var p) && p is TextPattern tp)
                return TextUtil.NormalizeCaptions(tp.DocumentRange.GetText(-1));
        }
        catch { }
        return "";
    }

    private void SetConnected(bool v)
    {
        if (_connected == v) return;
        _connected = v;
        AvailabilityChanged?.Invoke(v);
    }
}