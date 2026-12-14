using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using LiveRomaji.Models;

namespace LiveRomaji.Core;

public sealed class Pipeline
{
    private readonly record struct Job(Seg Seg, SourceKind Source);
    private readonly Channel<Job> _queue = Channel.CreateUnbounded<Job>();
    private readonly RomajiEngine _romaji;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _apiGate = new(1, 1);
    private readonly Dictionary<string, string> _cache = new();
    private readonly Dictionary<SourceKind, CaptionEntry> _live = new();
    private Task? _worker;
    private int _generation, _lastGen, _pending;

    public event Action<CaptionEntry>? EntryCreated;
    public event Action<CaptionEntry>? EntryUpdated;

    public int Queued => Math.Max(0, Volatile.Read(ref _pending));

    public Pipeline(RomajiEngine romaji) => _romaji = romaji;

    public void Start() => _worker = Task.Run(() => RunAsync(_cts.Token));

    public void EnqueueSeg(Seg seg, SourceKind source)
    {
        if (_queue.Writer.TryWrite(new Job(seg, source))) Interlocked.Increment(ref _pending);
    }

    public void ClearPending()
    {
        Interlocked.Increment(ref _generation);
        while (_queue.Reader.TryRead(out _)) Interlocked.Decrement(ref _pending);
        _live.Clear();
    }

    public async Task StopAsync()
    {
        _cts.Cancel();
        _queue.Writer.TryComplete();
        if (_worker != null) { try { await _worker; } catch { } }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var job in _queue.Reader.ReadAllAsync(ct))
            {
                Interlocked.Decrement(ref _pending);
                int gen = Volatile.Read(ref _generation);
                if (gen != _lastGen) { _cache.Clear(); _lastGen = gen; }

                string romaji;
                try { romaji = await _romaji.ConvertAsync(job.Seg.Text); }
                catch (Exception ex) { romaji = "[romaji unavailable: " + ex.Message + "]"; }
                if (gen != Volatile.Read(ref _generation)) continue;

                CaptionEntry e;
                if (_live.TryGetValue(job.Source, out var cur) && !cur.IsFinal)
                {
                    e = cur;
                    e.Japanese = job.Seg.Text;
                    e.Romaji = romaji;
                }
                else
                {
                    e = new CaptionEntry { Source = job.Source, Japanese = job.Seg.Text, Romaji = romaji };
                    _live[job.Source] = e;
                    EntryCreated?.Invoke(e);
                }

                if (job.Seg.Final) { e.IsFinal = true; _live.Remove(job.Source); }
                Translate(e, job.Seg.Text, job.Seg.Final, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    private void Translate(CaptionEntry e, string text, bool final, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (!final && (now - e.LastTranslateUtc).TotalMilliseconds < 600) return;
        e.LastTranslateUtc = now;
        int seq = ++e.Seq;

        _ = Task.Run(async () =>
        {
            await _apiGate.WaitAsync(ct);
            try
            {
                if (e.Seq != seq) return;
                string en;
                if (!TextUtil.HasJapanese(text)) en = text;
                else if (final && _cache.TryGetValue(text, out var c)) en = c;
                else
                {
                    en = await GoogleTranslator.Google2(text, ct);
                    if (en.StartsWith("[ERROR]", StringComparison.Ordinal))
                    {
                        await Task.Delay(700, ct);
                        en = await GoogleTranslator.Google2(text, ct);
                    }
                    if (final && !en.StartsWith("[ERROR]", StringComparison.Ordinal))
                    {
                        if (_cache.Count > 512) _cache.Clear();
                        _cache[text] = en;
                    }
                }
                if (e.Seq != seq) return;
                e.English = en;
                if (final) EntryUpdated?.Invoke(e);
            }
            catch (OperationCanceledException) { }
            finally { _apiGate.Release(); }
        }, ct);
    }
}