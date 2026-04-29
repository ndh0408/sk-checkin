using System.Net.Http.Json;
using System.Text;
using Serilog.Core;
using Serilog.Events;

namespace SKCheckin.Infrastructure.Logging;

/// <summary>
/// Minimal Serilog sink that posts Error+ events to a Telegram chat via Bot API.
/// No external nuget dependency — just HttpClient + the public bot API.
///
/// Configure via environment variables:
///   Telegram__BotToken  → the bot's API token from @BotFather
///   Telegram__ChatId    → the numeric chat/channel ID to send alerts to
///
/// If either is missing the sink is a no-op (safe for local dev).
///
/// Throttling: a 30-second cool-down per identical message prevents a log storm
/// from flooding the chat with 10,000 identical "DB connection failed" messages.
/// </summary>
public sealed class TelegramSink : ILogEventSink
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private readonly string? _botToken;
    private readonly string? _chatId;
    private readonly IFormatProvider? _formatProvider;

    // Simple per-message dedup: key = level + truncated message, value = last sent UTC.
    private readonly Dictionary<string, DateTime> _recentMessages = new();
    private static readonly TimeSpan CoolDown = TimeSpan.FromSeconds(30);
    private readonly object _lock = new();

    public TelegramSink(string? botToken, string? chatId, IFormatProvider? formatProvider = null)
    {
        _botToken = botToken;
        _chatId = chatId;
        _formatProvider = formatProvider;
    }

    public void Emit(LogEvent logEvent)
    {
        if (string.IsNullOrEmpty(_botToken) || string.IsNullOrEmpty(_chatId)) return;
        // Only alert on serious stuff. Info/Warning floods the chat.
        if (logEvent.Level < LogEventLevel.Error) return;

        var message = logEvent.RenderMessage(_formatProvider);
        var exceptionText = logEvent.Exception?.Message ?? string.Empty;

        // Dedup key — ignores the request-id portion so a repeating "DB connection broken"
        // across different requests still collapses into one alert.
        var dedupKey = $"{logEvent.Level}:{Truncate(message, 100)}:{Truncate(exceptionText, 80)}";
        lock (_lock)
        {
            if (_recentMessages.TryGetValue(dedupKey, out var last) && DateTime.UtcNow - last < CoolDown)
                return;
            _recentMessages[dedupKey] = DateTime.UtcNow;
            // Prune entries older than 10 minutes to keep the dict bounded.
            if (_recentMessages.Count > 200)
            {
                var cutoff = DateTime.UtcNow - TimeSpan.FromMinutes(10);
                var stale = _recentMessages.Where(kv => kv.Value < cutoff).Select(kv => kv.Key).ToList();
                foreach (var key in stale) _recentMessages.Remove(key);
            }
        }

        // Fire-and-forget. We never block logging on a slow Telegram API.
        _ = Task.Run(() => SendAsync(logEvent, message, exceptionText));
    }

    private async Task SendAsync(LogEvent logEvent, string message, string exceptionText)
    {
        try
        {
            // Vietnamese label + Vietnam local time (UTC+7) for ops convenience.
            var (icon, levelText) = logEvent.Level switch
            {
                LogEventLevel.Fatal => ("🔥", "NGUY HIỂM"),
                LogEventLevel.Error => ("⚠️", "LỖI"),
                _                   => ("ℹ️", logEvent.Level.ToString())
            };
            var vnTime = logEvent.Timestamp.UtcDateTime.AddHours(7);

            var body = new StringBuilder()
                .Append(icon).Append(" <b>").Append(levelText).Append("</b> — sk-checkin\n")
                .Append("<i>").Append(Html(vnTime.ToString("HH:mm:ss dd/MM/yyyy"))).Append("</i>\n")
                .Append("\n<b>Thông báo:</b>\n")
                .Append("<pre>").Append(Html(Truncate(message, 800))).Append("</pre>");
            if (!string.IsNullOrEmpty(exceptionText))
                body.Append("\n<b>Chi tiết lỗi:</b>\n<pre>").Append(Html(Truncate(exceptionText, 400))).Append("</pre>");

            var payload = new
            {
                chat_id = _chatId,
                text = body.ToString(),
                parse_mode = "HTML",
                disable_web_page_preview = true
            };

            var url = $"https://api.telegram.org/bot{_botToken}/sendMessage";
            await Http.PostAsJsonAsync(url, payload);
        }
        catch
        {
            // Never throw from a log sink — would recurse into logging.
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
    private static string Html(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
