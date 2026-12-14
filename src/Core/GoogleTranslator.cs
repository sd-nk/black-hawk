using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LiveRomaji.Models;

namespace LiveRomaji.Core;

public static class GoogleTranslator
{
    private static readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(8) };

    public const string ApiKey = "AIzaSyA6EEtrDCfBkHV8uU2lgGY-N383ZgAOo7Y";

    /// Your Google2 method, kept as-is (target language comes from settings, default "en").
    public static async Task<string> Google2(string text, CancellationToken token = default)
    {
        string language = AppSettings.Current.TargetLanguage;
        string strategy = "2";

        string encodedText = Uri.EscapeDataString(text);
        string url = $"https://dictionaryextension-pa.googleapis.com/v1/dictionaryExtensionData?" +
                     $"language={language}&" +
                     $"key={ApiKey}&" +
                     $"term={encodedText}&" +
                     $"strategy={strategy}";

        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("x-referer", "chrome-extension://mgijmajocgfcbeboacabfgobmjgjcoja");

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            if (ex.Message.StartsWith("The request"))
                return "[ERROR] Translation Failed: The request was canceled due to timeout (> 8 seconds), " +
                       "please use a faster API or check network connection.";
            throw;
        }
        catch (Exception ex)
        {
            return $"[ERROR] Translation Failed: {ex.Message}";
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                string responseBody = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                try
                {
                    using var jsonDoc = JsonDocument.Parse(responseBody);
                    var root = jsonDoc.RootElement;

                    if (root.TryGetProperty("translateResponse", out JsonElement translateResponse) &&
                        translateResponse.TryGetProperty("translateText", out JsonElement translateText))
                    {
                        return translateText.GetString() ?? "[ERROR] Translation Failed: Empty translateText";
                    }
                    return "[ERROR] Translation Failed: Unexpected API response format";
                }
                catch (Exception ex)
                {
                    return $"[ERROR] Translation Failed: {ex.Message}";
                }
            }
            return $"[ERROR] Translation Failed: HTTP Error - {response.StatusCode}";
        }
    }
}