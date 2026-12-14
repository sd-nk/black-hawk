using System;
using System.Linq;
using System.Speech.Recognition;
using System.Threading.Tasks;

namespace LiveRomaji.Core;

public sealed class MicrophoneSource : IDisposable
{
    public event Action<Seg>? SegmentReady;
    public event Action<bool>? AvailabilityChanged;

    private SpeechRecognitionEngine? _sapi;
    private global::Windows.Media.SpeechRecognition.SpeechRecognizer? _winrt;
    private bool _running;
    public bool IsRunning => _running;
    public string LastError { get; private set; } = "";
    public string UsedEngine { get; private set; } = "";

    public async Task<bool> StartAsync(string languageTag)
    {
        LastError = "";
        Dispose();

        // 1) Desktop SAPI dictation (no WinRT privacy gate) — preferred.
        if (TryStartSapi()) return true;

        // 2) WinRT on-device recognizer as fallback.
        string[] attempts = { languageTag, "ja-JP", "" };
        foreach (var tag in attempts)
        {
            try
            {
                EnsureSpeechPrivacyAccepted();
                _winrt = tag.Length == 0
                    ? new global::Windows.Media.SpeechRecognition.SpeechRecognizer()
                    : new global::Windows.Media.SpeechRecognition.SpeechRecognizer(new global::Windows.Globalization.Language(tag));
                _winrt.Timeouts.InitialSilenceTimeout = TimeSpan.FromSeconds(8);
                _winrt.Timeouts.EndSilenceTimeout = TimeSpan.FromSeconds(1.2);

                _winrt.HypothesisGenerated += (_, e) => Push(e.Hypothesis?.Text, false);
                _winrt.ContinuousRecognitionSession.ResultGenerated += (_, e) => Push(e.Result?.Text, true);
                _winrt.ContinuousRecognitionSession.Completed += (_, _) => { _running = false; AvailabilityChanged?.Invoke(false); };

                await _winrt.ContinuousRecognitionSession.StartAsync();
                _running = true;
                UsedEngine = "WinRT " + (tag.Length == 0 ? "default" : tag);
                AvailabilityChanged?.Invoke(true);
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"0x{ex.HResult:X8} {ex.Message}";
                DisposeWinrt();
            }
        }
        return false;
    }

    private bool TryStartSapi()
    {
        try
        {
            var ja = SpeechRecognitionEngine.InstalledRecognizers()
                .FirstOrDefault(r => r.Culture.Name.StartsWith("ja", StringComparison.OrdinalIgnoreCase));
            if (ja == null) { LastError = "No Japanese SAPI recognizer installed."; return false; }

            _sapi = new SpeechRecognitionEngine(ja.Id);
            _sapi.SetInputToDefaultAudioDevice();
            _sapi.LoadGrammar(new DictationGrammar());
            _sapi.SpeechHypothesized += (_, e) => Push(e.Result?.Text, false);
            _sapi.SpeechRecognized += (_, e) => Push(e.Result?.Text, true);
            _sapi.RecognizeAsync(RecognizeMode.Multiple);

            _running = true;
            UsedEngine = "SAPI " + ja.Culture.Name;
            AvailabilityChanged?.Invoke(true);
            return true;
        }
        catch (Exception ex)
        {
            LastError = $"SAPI: {ex.Message}";
            DisposeSapi();
            return false;
        }
    }

    private void Push(string? text, bool final)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        SegmentReady?.Invoke(new Seg(text.Trim(), final));
    }

    private static void EnsureSpeechPrivacyAccepted()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy");
            if (key.GetValue("HasAccepted") is not int v || v != 1)
                key.SetValue("HasAccepted", 1, Microsoft.Win32.RegistryValueKind.DWord);
        }
        catch { }
    }

    public async Task StopAsync()
    {
        try { if (_winrt != null && _running) await _winrt.ContinuousRecognitionSession.StopAsync(); } catch { }
        try { _sapi?.RecognizeAsyncStop(); } catch { }
        Dispose();
    }

    private void DisposeSapi() { try { _sapi?.Dispose(); } catch { } _sapi = null; }
    private void DisposeWinrt() { try { _winrt?.Dispose(); } catch { } _winrt = null; }

    public void Dispose()
    {
        DisposeSapi();
        DisposeWinrt();
        _running = false;
    }
}