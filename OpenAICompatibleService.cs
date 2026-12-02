using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CorrectorTexto;

/// <summary>
/// Motor para cualquier API con formato OpenAI /chat/completions:
/// Google Gemini, Groq, OpenRouter, Ollama local u otros.
/// </summary>
internal sealed class OpenAICompatibleService : ITextProcessor
{
    // Un único HttpClient para toda la app (reutiliza conexiones, poca memoria).
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    private readonly Uri _endpoint;
    private readonly string? _apiKey;
    private readonly string _model;

    public bool SupportsRewrite => true;

    public OpenAICompatibleService(string baseUrl, string? apiKey, string model)
    {
        if (!Uri.TryCreate(baseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var b) || b.Scheme is not ("http" or "https"))
            throw new UserFacingException("La URL del proveedor no es válida. Revísala en Ajustes.");
        _endpoint = new Uri(b, "chat/completions");
        _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
        _model = model;
    }

    public async Task<ProcessOutput> ProcessAsync(ProcessRequest req, CancellationToken ct = default)
    {
        var body = new JsonObject
        {
            ["model"] = _model,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = req.SystemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = TextUtil.UserContent(req) },
            },
        };

        using var httpReq = new HttpRequestMessage(HttpMethod.Post, _endpoint) { Content = JsonContent.Create(body) };
        if (_apiKey != null) httpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        // Cabeceras opcionales que OpenRouter usa para identificar la app (genéricas, sin datos personales).
        httpReq.Headers.TryAddWithoutValidation("X-Title", "CorrectorTexto");

        HttpResponseMessage resp;
        try
        {
            resp = await Http.SendAsync(httpReq, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new UserFacingException(_endpoint.IsLoopback
                ? "No se puede conectar con el servidor local (¿está Ollama abierto?)."
                : "Sin conexión con el proveedor. Comprueba tu internet.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new UserFacingException("El proveedor tardó demasiado en responder.", ex);
        }

        using (resp)
        {
            var raw = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                throw new UserFacingException(DescribeError(resp.StatusCode, raw));

            string? content;
            string? finish;
            int? tokensIn = null, tokensOut = null;
            try
            {
                var json = JsonNode.Parse(raw);
                var choice = json?["choices"]?[0];
                content = choice?["message"]?["content"]?.GetValue<string>();
                finish = choice?["finish_reason"]?.GetValue<string>();
                tokensIn = TryInt(json?["usage"]?["prompt_tokens"]);
                tokensOut = TryInt(json?["usage"]?["completion_tokens"]);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                throw new UserFacingException("Respuesta del proveedor no reconocida.", ex);
            }

            if (finish == "length")
                throw new UserFacingException("El texto es demasiado largo para este modelo; selecciona un fragmento más corto.");

            var result = TextUtil.Clean(content ?? "");
            if (string.IsNullOrWhiteSpace(result))
                throw new UserFacingException("El proveedor devolvió una respuesta vacía.");
            var (remaining, limit) = ReadRateLimit(resp.Headers);
            return new ProcessOutput(TextUtil.Finish(req, result), new UsageInfo(tokensIn, tokensOut, remaining, limit));
        }
    }

    private static int? TryInt(JsonNode? n)
    {
        try { return n?.GetValue<int>(); } catch { return null; }
    }

    /// <summary>Límite de peticiones que informan algunos proveedores (p. ej. Groq) en las cabeceras.</summary>
    internal static (int? Remaining, int? Limit) ReadRateLimit(HttpResponseHeaders headers)
    {
        static int? Get(HttpResponseHeaders h, string name) =>
            h.TryGetValues(name, out var v) && int.TryParse(v.FirstOrDefault(), out var n) ? n : null;
        return (Get(headers, "x-ratelimit-remaining-requests"), Get(headers, "x-ratelimit-limit-requests"));
    }

    private string DescribeError(HttpStatusCode code, string raw)
    {
        string detail = "";
        try
        {
            var n = JsonNode.Parse(raw);
            // Formato OpenAI: {"error":{"message":...}}; Gemini a veces devuelve una lista.
            detail = n?["error"]?["message"]?.GetValue<string>()
                     ?? n?[0]?["error"]?["message"]?.GetValue<string>() ?? "";
        }
        catch { /* cuerpo no JSON */ }
        if (detail.Length > 160) detail = detail[..160] + "…";
        var said = detail == "" ? "" : $" (el servicio dice: «{detail}»)";

        return (int)code switch
        {
            401 => "API key no válida o caducada: crea una nueva en la web del proveedor y pégala en Ajustes." + said,
            403 => $"Tu cuenta no tiene permiso para usar el modelo «{_model}»: prueba otro modelo o revisa tu cuenta del proveedor." + said,
            404 => $"Modelo «{_model}» o URL no encontrados. Revisa el modelo en Ajustes. {detail}",
            429 => "Has alcanzado el límite gratuito de peticiones. Espera un poco o cambia de proveedor.",
            >= 500 => "El proveedor tiene problemas temporales. Inténtalo de nuevo.",
            _ => $"Error {(int)code} del proveedor. {detail}"
        };
    }
}
