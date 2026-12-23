#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TerhonZen.Core.Localization;

namespace TerhonZen.Core.Ai;

public sealed record ChatMessage(bool IsUser, string Text, DateTime Timestamp);

public sealed record AiEndpointConfig(string? BaseUrl, string? ApiKey, string? Model);

/// <summary>
/// Built-in AI Meditation Assistant (Встроенный ИИ-помощник по медитации).
/// Works 100% offline using the curated Vipassana & neuroscience knowledge base from Terhon Zen v1.0.17,
/// and optionally enhances responses via a user-configured OpenAI-compatible or local Ollama endpoint.
/// </summary>
public sealed class VipassanaAssistant
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    public async Task<string> AskAsync(
        string userMessage,
        IReadOnlyList<ChatMessage> history,
        AppLanguage uiLang,
        AiEndpointConfig? endpoint = null,
        CancellationToken ct = default)
    {
        var trimmed = (userMessage ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            return string.Empty;

        var isRu = DetectRussian(trimmed, uiLang);
        var kbHits = RetrieveKnowledge(trimmed, maxResults: 2);

        if (endpoint != null && !string.IsNullOrWhiteSpace(endpoint.BaseUrl))
        {
            var online = await TryQueryEndpointAsync(trimmed, history, kbHits, isRu, endpoint, ct);
            if (!string.IsNullOrWhiteSpace(online))
                return online;
        }

        return BuildOfflineReply(trimmed, isRu, kbHits);
    }

    public static IReadOnlyList<KnowledgeEntry> RetrieveKnowledge(string query, int maxResults = 2)
    {
        var q = query.ToLowerInvariant();
        var scored = VipassanaKnowledgeBase.Entries
            .Select(entry => (entry, score: entry.Tags.Count(t => q.Contains(t, StringComparison.OrdinalIgnoreCase))))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score)
            .Take(maxResults)
            .Select(x => x.entry)
            .ToList();

        return scored;
    }

    private static string BuildOfflineReply(string query, bool isRu, IReadOnlyList<KnowledgeEntry> hits)
    {
        if (hits.Count > 0)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < hits.Count; i++)
            {
                if (i > 0) sb.Append("\n\n");
                sb.Append(isRu ? hits[i].Ru : hits[i].En);
            }
            return sb.ToString();
        }

        return isRu
            ? "Сядьте удобно с прямой, но расслабленной спиной и закройте глаза.\n\n1. Сделайте 3 спокойных естественных выдоха, отпуская напряжение в плечах и челюсти.\n2. Переведите внимание к входу в ноздри и области над верхней губой (Анапана) — просто наблюдайте естественное дыхание.\n3. Когда появляются мысли или ощущения, замечайте их с уравновешенностью (Упеккха) и мягко возвращайтесь к дыханию.\n\nВы можете спросить про Анапану, сканирование тела, бинауральные ритмы, дыхание 4-7-8, тревогу или сон."
            : "Sit comfortably with a straight yet relaxed spine and gently close your eyes.\n\n1. Take 3 natural exhalations, softening your shoulders and jaw.\n2. Rest your attention at the entrance of the nostrils and upper lip (Anapana), observing the breath exactly as it is.\n3. Whenever thoughts or sensations arise, notice their impermanence (Anicca) with equanimity (Upekkha) and return calmly to the breath.\n\nYou can ask about Anapana, Vipassana body scanning, binaural beats, 4-7-8 breathing, anxiety, posture, or sleep.";
    }

    private static async Task<string?> TryQueryEndpointAsync(
        string userMessage,
        IReadOnlyList<ChatMessage> history,
        IReadOnlyList<KnowledgeEntry> kbHits,
        bool isRu,
        AiEndpointConfig config,
        CancellationToken ct)
    {
        try
        {
            var url = config.BaseUrl!.TrimEnd('/');
            if (!url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
                url += "/chat/completions";

            var sysSb = new StringBuilder();
            if (isRu)
            {
                sysSb.Append("Ты — Terhon Zen, встроенный ИИ-помощник по медитации и випассане. ");
                sysSb.Append("Отвечай спокойно, точно и кратко (3–5 предложений или шагов). ");
                sysSb.Append("Помни: Анапана — наблюдение естественного дыхания у ноздрей и верхней губы; сканирование тела — последовательное наблюдение ощущений от макушки до кончиков пальцев ног с Упеккхой и осознанием Аниччи.");
            }
            else
            {
                sysSb.Append("You are Terhon Zen, the built-in AI Meditation Assistant for Vipassana and science-backed mindfulness. ");
                sysSb.Append("Reply calmly, accurately, and concisely (3–5 sentences or steps).");
            }
            if (kbHits.Count > 0)
            {
                sysSb.Append("\n\nReference:\n");
                foreach (var k in kbHits)
                    sysSb.Append("- ").Append(isRu ? k.Ru : k.En).Append('\n');
            }

            var messages = new List<object> { new { role = "system", content = sysSb.ToString() } };
            foreach (var m in history.TakeLast(6))
                messages.Add(new { role = m.IsUser ? "user" : "assistant", content = m.Text });
            messages.Add(new { role = "user", content = userMessage });

            var payload = JsonSerializer.Serialize(new
            {
                model = string.IsNullOrWhiteSpace(config.Model) ? "gpt-4o-mini" : config.Model,
                messages,
                temperature = 0.5,
                max_tokens = 400,
            });

            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrWhiteSpace(config.ApiKey))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey.Trim());

            using var resp = await Http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;

            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var text = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        catch
        {
            return null;
        }
    }

    private static bool DetectRussian(string text, AppLanguage uiLang)
    {
        foreach (var ch in text)
        {
            if (ch >= '\u0400' && ch <= '\u04FF')
                return true;
        }
        if (uiLang == AppLanguage.Ru)
        {
            bool hasLatin = text.Any(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'));
            if (!hasLatin) return true;
        }
        return false;
    }
}
