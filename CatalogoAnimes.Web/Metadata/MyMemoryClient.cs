using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace CatalogoAnimes.Web.Metadata;

public sealed record TranslationSegment(string Text, int NextOffset);

public sealed class MyMemoryClient(HttpClient http, IOptions<MetadataOptions>? options = null)
{
    private const int MaxBytes = 500;

    public async Task<TranslationSegment> TranslateNextAsync(string original, int offset, CancellationToken ct)
    {
        var start = offset;
        while (start < original.Length && char.IsWhiteSpace(original[start]))
            start++;
        if (start == original.Length)
            return new(original[offset..], start);

        var end = SegmentEnd(original, start);
        var text = original[start..end];
        var query = $"get?langpair=en%7Cpt-BR&q={Uri.EscapeDataString(text)}";
        var contact = options?.Value.MyMemoryContactEmail?.Trim();
        if (!string.IsNullOrEmpty(contact))
            query += $"&de={Uri.EscapeDataString(contact)}";

        using var response = await http.GetAsync(query, ct);
        var retry = response.Headers.RetryAfter;
        var retryAfter = retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new TranslationRequestException(rateLimited: true, retryAfter);

        TranslationResponse? translation = null;
        try
        {
            translation = await response.Content.ReadFromJsonAsync<TranslationResponse>(ct);
        }
        catch (System.Text.Json.JsonException) when (!response.IsSuccessStatusCode)
        {
            // Proxies may return plain text or HTML instead of the API's JSON envelope.
        }
        var output = translation?.ResponseData?.TranslatedText;
        var quotaFinished = translation?.QuotaFinished == true ||
            (output?.Contains("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase) ?? false);
        var rateLimited = quotaFinished || translation?.ResponseStatus == 429;
        if (rateLimited || !response.IsSuccessStatusCode || translation?.ResponseStatus != 200 ||
            string.IsNullOrWhiteSpace(output))
        {
            throw new TranslationRequestException(rateLimited, retryAfter ?? (quotaFinished ? TimeSpan.FromDays(1) : null));
        }

        return new(original[offset..start] + WebUtility.HtmlDecode(output).Trim(), end);
    }

    private static int SegmentEnd(string text, int start)
    {
        var bytes = 0;
        var end = start;
        var wordEnd = start;
        var sentenceEnd = start;
        foreach (var rune in text.AsSpan(start).EnumerateRunes())
        {
            if (rune.Value is '\r' or '\n')
                return end;

            if (Rune.IsWhiteSpace(rune))
            {
                wordEnd = end;
                if (bytes >= MaxBytes / 2 && text[end - 1] is '.' or '!' or '?')
                    sentenceEnd = end;
            }

            if (bytes + rune.Utf8SequenceLength > MaxBytes)
                return sentenceEnd > start ? sentenceEnd : wordEnd > start ? wordEnd : end;

            bytes += rune.Utf8SequenceLength;
            end += rune.Utf16SequenceLength;
        }
        return end;
    }

    private sealed record TranslationResponse(
        [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] int ResponseStatus,
        bool? QuotaFinished, ResponseData? ResponseData);

    private sealed record ResponseData(string? TranslatedText);
}

public sealed class TranslationRequestException(bool rateLimited, TimeSpan? retryAfter)
    : HttpRequestException("O MyMemory não retornou uma tradução válida.")
{
    public bool RateLimited { get; } = rateLimited;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}
