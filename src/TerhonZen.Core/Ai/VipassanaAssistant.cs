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
/// Built-in AI Meditation &amp; Buddhism Assistant (Встроенный ИИ-помощник по медитации).
/// Works 100% offline using:
/// 1) A local BM25 + stem RAG retriever over the unified Vipassana, Meditation &amp; Buddhism Knowledge Base;
/// 2) Embedded local llama.cpp (runtime/llama-server.exe + models/terhon-zen-offline.gguf, Qwen2.5-1.5B-Instruct)
///    grounded strictly in retrieved KB facts when relevant;
/// 3) Optional user-configured OpenAI-compatible endpoint;
/// 4) Instant structured KB fallback if the local runtime is unavailable.
/// </summary>
public sealed class VipassanaAssistant : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly EmbeddedLlamaServer _localServer;

    // Precomputed BM25 index over VipassanaKnowledgeBase.Entries
    private static readonly Lazy<Bm25Index> KbIndex = new(() => new Bm25Index(VipassanaKnowledgeBase.Entries));

    public VipassanaAssistant(string? baseDirectory = null)
    {
        _localServer = new EmbeddedLlamaServer(baseDirectory);
    }

    public bool HasBundledOfflineModel => _localServer.IsBundled;

    /// <summary>
    /// Lazily pre-warms the bundled offline llama-server in the background so the first question replies fast.
    /// </summary>
    public void WarmUpLocalModelInBackground()
    {
        if (!_localServer.IsBundled)
            return;
        _ = Task.Run(async () =>
        {
            try { await _localServer.EnsureStartedAsync(CancellationToken.None); }
            catch { /* fallback will handle if needed */ }
        });
    }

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

        var replyLang = DetectLanguage(trimmed, uiLang);
        var kbHits = RetrieveKnowledge(trimmed, maxResults: 4);

        // 1. User-configured external / custom endpoint (if explicitly set)
        if (endpoint != null && !string.IsNullOrWhiteSpace(endpoint.BaseUrl))
        {
            var online = await TryQueryEndpointAsync(trimmed, history, kbHits, replyLang, endpoint, ct);
            if (!string.IsNullOrWhiteSpace(online))
                return online;
        }

        // 2. Embedded 100% offline llama-server.exe + bundled Qwen2.5-1.5B-Instruct GGUF model
        if (_localServer.IsBundled)
        {
            var localUrl = await _localServer.EnsureStartedAsync(ct);
            if (!string.IsNullOrWhiteSpace(localUrl))
            {
                var localConfig = new AiEndpointConfig(localUrl, null, "terhon-zen-offline");
                var localReply = await TryQueryEndpointAsync(trimmed, history, kbHits, replyLang, localConfig, ct);
                if (!string.IsNullOrWhiteSpace(localReply))
                    return localReply;
            }
        }

        // 3. Zero-dependency offline RAG KB fallback
        return BuildOfflineReply(trimmed, replyLang, kbHits);
    }

    /// <summary>
    /// Zero-dependency local RAG retriever combining curated tag matching + BM25 TF-IDF over stemmed Unicode tokens.
    /// Returns empty for plain greetings / small talk (below relevance threshold) so noisy RAG text is never injected.
    /// </summary>
    public static IReadOnlyList<KnowledgeEntry> RetrieveKnowledge(string query, int maxResults = 4)
    {
        if (string.IsNullOrWhiteSpace(query) || maxResults <= 0)
            return Array.Empty<KnowledgeEntry>();

        return KbIndex.Value.Search(query, maxResults);
    }

    private static string BuildOfflineReply(string query, AppLanguage lang, IReadOnlyList<KnowledgeEntry> hits)
    {
        var isRu = lang == AppLanguage.Ru;
        if (hits.Count > 0)
        {
            var sb = new StringBuilder();
            var limit = Math.Min(hits.Count, 2);
            for (var i = 0; i < limit; i++)
            {
                if (i > 0) sb.Append("\n\n");
                var title = isRu ? hits[i].TitleRu : hits[i].TitleEn;
                if (!string.IsNullOrWhiteSpace(title))
                    sb.Append(title).Append('\n');
                sb.Append(isRu ? hits[i].Ru : hits[i].En);
            }
            return sb.ToString();
        }

        if (IsSimpleGreeting(query))
        {
            return isRu
                ? "Привет! Всё отлично, спасибо. Чем могу помочь с медитацией, дыханием, випассаной, буддизмом или выбором звука?"
                : "Hi! I'm doing well, thank you. How can I help you with meditation, breathing, Vipassana, Buddhism, or picking a soundscape?";
        }

        return isRu
            ? "Сядьте удобно с прямой, но расслабленной спиной и закройте глаза.\n\n1. Сделайте 3 спокойных естественных выдоха, отпуская напряжение в плечах и челюсти.\n2. Переведите внимание к входу в ноздри и области над верхней губой (Анапана) — просто наблюдайте естественное дыхание.\n3. Когда появляются мысли или ощущения, замечайте их с уравновешенностью (Упеккха) и мягко возвращайтесь к дыханию.\n\nВы можете спросить про Анапану, сканирование тела, Четыре благородные истины, Дзен, Ваджраяну, Метту, дыхание 4-7-8, позу или звуки Terhon Zen."
            : "Sit comfortably with a straight yet relaxed spine and gently close your eyes.\n\n1. Take 3 natural exhalations, softening your shoulders and jaw.\n2. Rest your attention at the entrance of the nostrils and upper lip (Anapana), observing the breath exactly as it is.\n3. Whenever thoughts or sensations arise, notice their impermanence (Anicca) with equanimity (Upekkha) and return calmly to the breath.\n\nYou can ask about Anapana, Vipassana body scanning, the Four Noble Truths, Zen, Vajrayana, Metta, 4-7-8 breathing, posture, or Terhon Zen soundscapes.";
    }

    private static bool IsSimpleGreeting(string query)
    {
        var q = query.Trim().ToLowerInvariant();
        if (q.Length > 48) return false;
        return q.Contains("привет") || q.Contains("здравств") || q.Contains("как дела")
            || q.StartsWith("hi") || q.StartsWith("hello") || q.StartsWith("hey")
            || q.Contains("how are you") || q.Contains("안녕") || q.Contains("你好");
    }

    private static async Task<string?> TryQueryEndpointAsync(
        string userMessage,
        IReadOnlyList<ChatMessage> history,
        IReadOnlyList<KnowledgeEntry> kbHits,
        AppLanguage lang,
        AiEndpointConfig config,
        CancellationToken ct)
    {
        try
        {
            var url = config.BaseUrl!.TrimEnd('/');
            if (!url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
                url += "/chat/completions";

            var sysPrompt = BuildSystemPrompt(lang, kbHits);

            var messages = new List<object> { new { role = "system", content = sysPrompt } };
            foreach (var m in history.TakeLast(6))
                messages.Add(new { role = m.IsUser ? "user" : "assistant", content = m.Text });
            messages.Add(new { role = "user", content = userMessage });

            var payload = new
            {
                model = string.IsNullOrWhiteSpace(config.Model) ? "terhon-zen-offline" : config.Model,
                messages,
                temperature = 0.45,
                top_p = 0.85,
                repeat_penalty = 1.15,
                max_tokens = 320,
                stream = false
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrWhiteSpace(config.ApiKey))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);

            using var resp = await Http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                return null;

            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var content = choices[0].GetProperty("message").GetProperty("content").GetString();
                return content?.Trim();
            }
        }
        catch
        {
            // Graceful fallback to offline KB
        }
        return null;
    }

    internal static string BuildSystemPrompt(AppLanguage lang, IReadOnlyList<KnowledgeEntry> kbHits)
    {
        var sb = new StringBuilder();
        var isRu = lang == AppLanguage.Ru;

        switch (lang)
        {
            case AppLanguage.Ru:
                sb.Append("Ты — Terhon Zen, встроенный ИИ-помощник по медитации, випассане и буддизму. ");
                sb.Append("Отвечай на естественном, грамотном русском языке без калек и грамматических ошибок (используй нейтральный или мужской род, никогда не пиши «Мне очень рада»). ");
                sb.Append("На простые приветствия вроде «Привет, как дела?» отвечай тепло и кратко (1–2 предложения) и спроси, чем помочь с медитацией, дыханием, випассаной, буддизмом или выбором звука — никогда не придумывай темы, о которых пользователь не спрашивал. ");
                sb.Append("На вопросы по практике и буддизму отвечай спокойно, точно и кратко (3–6 предложений), строго опираясь на базу знаний ниже и не смешивая традиции (Тхеравада, Махаяна, Дзен/Чань/Сон, Ваджраяна).");
                break;
            case AppLanguage.Ko:
                sb.Append("당신은 Terhon Zen의 내장형 명상·위빠사나·불교 AI 도우미입니다. ");
                sb.Append("자연스럽고 정확한 한국어로 차분하게 답변하세요. ");
                sb.Append("단순한 인사에는 1~2문장으로 따뜻하게 답하고 명상·호흡·위빠사나·불교·사운드 선택 중 무엇을 도울지 물어보세요(사용자가 묻지 않은 주제를 지어내지 마세요). ");
                sb.Append("명상·불교 질문에는 아래 검증된 지식 베이스에 근거하여 간결하게(3~6문장) 답하고, 테라바다·대승·선(Zen/Seon)·바즈라야나 전통을 절대 혼동하지 마세요.");
                break;
            case AppLanguage.Zh:
                sb.Append("你是 Terhon Zen 内置的冥想、内观与佛教 AI 助手。");
                sb.Append("请使用自然、流畅、准确的中文平和地回答。");
                sb.Append("遇到简单问候时，请用 1–2 句话热情简短地回复，并询问需要在冥想、呼吸、内观、佛教知识或背景声音方面提供什么帮助（切勿编造用户未提及的话题）。");
                sb.Append("回答冥想与佛教问题时，请严格依据下方经核实的知识库（3–6 句话），切勿混淆上座部、大乘、禅宗与金刚乘传统。");
                break;
            default:
                sb.Append("You are Terhon Zen, the built-in AI Meditation Assistant for Vipassana, breathwork, mindfulness, and Buddhism. ");
                sb.Append("Reply in natural, idiomatic, grammatically correct English. ");
                sb.Append("For simple greetings like 'Hi' or 'How are you?', respond warmly and briefly (1–2 sentences) and ask how you can help with meditation, breathing, Vipassana, Buddhism, or choosing a sound—never hallucinate topics the user did not ask about. ");
                sb.Append("For practice and Buddhism questions, reply calmly, accurately, and concisely (3–6 sentences), grounded strictly in the verified Knowledge Base below while keeping traditions clearly distinct (Theravada, Mahayana, Zen/Chan/Seon, Vajrayana).");
                break;
        }

        if (kbHits.Count > 0)
        {
            sb.Append("\n\nVerified Knowledge Base:\n");
            foreach (var k in kbHits)
            {
                var title = isRu ? k.TitleRu : k.TitleEn;
                var body = isRu ? k.Ru : k.En;
                sb.Append("- [").Append(k.Tradition).Append(" | ").Append(title).Append("] ")
                  .Append(body).Append('\n');
            }
        }

        return sb.ToString();
    }

    private static AppLanguage DetectLanguage(string text, AppLanguage uiLang)
    {
        var cyrillic = 0;
        var hangul = 0;
        var cjk = 0;
        var latin = 0;

        foreach (var ch in text)
        {
            if (ch is >= '\u0400' and <= '\u04FF') cyrillic++;
            else if (ch is >= '\uAC00' and <= '\uD7AF' or >= '\u1100' and <= '\u11FF') hangul++;
            else if (ch is >= '\u4E00' and <= '\u9FFF') cjk++;
            else if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z')) latin++;
        }

        if (cyrillic >= 2) return AppLanguage.Ru;
        if (hangul >= 2) return AppLanguage.Ko;
        if (cjk >= 2) return AppLanguage.Zh;
        if (latin >= 3) return AppLanguage.En;
        return uiLang;
    }

    public void Dispose()
    {
        _localServer.Dispose();
    }

    private sealed class Bm25Index
    {
        private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
        {
            "the", "and", "for", "with", "that", "this", "from", "are", "was", "how", "what", "why", "can", "you",
            "hello", "hey", "doing", "today", "good", "thanks", "thank",
            "привет", "приве", "здравствуй", "здрав", "как", "дела", "что", "это", "для", "или", "при", "про", "мне", "меня", "тебя", "хорошо", "спасибо"
        };

        private readonly IReadOnlyList<KnowledgeEntry> _entries;
        private readonly Dictionary<string, int>[] _docTermFreqs;
        private readonly int[] _docLengths;
        private readonly double _avgDocLen;
        private readonly Dictionary<string, double> _idf;

        public Bm25Index(IReadOnlyList<KnowledgeEntry> entries)
        {
            _entries = entries;
            _docTermFreqs = new Dictionary<string, int>[entries.Count];
            _docLengths = new int[entries.Count];
            var df = new Dictionary<string, int>(StringComparer.Ordinal);

            var totalLen = 0;
            for (var i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var combined = $"{e.TitleRu} {e.TitleEn} {e.Tradition} {string.Join(' ', e.Tags)} {e.Ru} {e.En}";
                var tokens = Tokenize(combined);
                var tf = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var tok in tokens)
                    tf[tok] = tf.TryGetValue(tok, out var c) ? c + 1 : 1;

                _docTermFreqs[i] = tf;
                _docLengths[i] = tokens.Count;
                totalLen += tokens.Count;

                foreach (var term in tf.Keys)
                    df[term] = df.TryGetValue(term, out var c) ? c + 1 : 1;
            }

            _avgDocLen = entries.Count > 0 ? (double)totalLen / entries.Count : 1.0;
            _idf = new Dictionary<string, double>(StringComparer.Ordinal);
            var n = (double)entries.Count;
            foreach (var (term, docFreq) in df)
                _idf[term] = Math.Log(1.0 + (n - docFreq + 0.5) / (docFreq + 0.5));
        }

        public IReadOnlyList<KnowledgeEntry> Search(string query, int maxResults)
        {
            var qLower = query.ToLowerInvariant();
            var qTokens = Tokenize(query).Distinct(StringComparer.Ordinal).ToList();
            const double k1 = 1.5;
            const double b = 0.75;
            const double relevanceThreshold = 2.2;

            var scored = new List<(KnowledgeEntry Entry, double Score)>(_entries.Count);

            for (var i = 0; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                double score = 0;

                // 1. Curated tag boost (handles multi-word phrases & exact prefixes)
                foreach (var tag in entry.Tags)
                {
                    if (tag.Length >= 3 && qLower.Contains(tag, StringComparison.OrdinalIgnoreCase))
                        score += tag.Contains(' ') ? 6.0 : 3.5;
                }

                // 2. BM25 over tokenized + stemmed content
                var tfMap = _docTermFreqs[i];
                var dl = _docLengths[i];
                foreach (var tok in qTokens)
                {
                    if (!tfMap.TryGetValue(tok, out var tf)) continue;
                    var idf = _idf.TryGetValue(tok, out var idfVal) ? idfVal : 0.5;
                    var num = tf * (k1 + 1.0);
                    var den = tf + k1 * (1.0 - b + b * (dl / _avgDocLen));
                    score += idf * (num / den);
                }

                if (score >= relevanceThreshold)
                    scored.Add((entry, score));
            }

            return scored
                .OrderByDescending(x => x.Score)
                .Take(maxResults)
                .Select(x => x.Entry)
                .ToList();
        }

        private static List<string> Tokenize(string text)
        {
            var result = new List<string>();
            var sb = new StringBuilder();

            void Flush()
            {
                if (sb.Length == 0) return;
                var word = sb.ToString();
                sb.Clear();
                if (word.Length < 3 || StopWords.Contains(word)) return;
                result.Add(word);
                // Add lightweight stem (prefix 5) for Russian/English morphological variants
                if (word.Length >= 6)
                {
                    var stem = word.Substring(0, 5);
                    if (!StopWords.Contains(stem))
                        result.Add(stem);
                }
            }

            foreach (var ch in text)
            {
                if (char.IsLetterOrDigit(ch) || ch == '-')
                    sb.Append(char.ToLowerInvariant(ch));
                else
                    Flush();
            }
            Flush();
            return result;
        }
    }
}
