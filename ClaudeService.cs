using Anthropic;
using Anthropic.Core;
using Anthropic.Exceptions;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;

namespace CorrectorTexto;

/// <summary>Excepción con un mensaje ya listo para mostrar al usuario.</summary>
internal sealed class UserFacingException(string message, Exception? inner = null) : Exception(message, inner);

internal sealed class ClaudeService : ITextProcessor
{
    public bool SupportsRewrite => true;

    // Modelos que admiten el "fallback" de servidor ante un rechazo por política.
    private static readonly HashSet<string> FallbackModels =
        ["claude-opus-5-5", "claude-opus-5", "claude-fable-5-2", "claude-fable-5-1", "claude-sonnet-5-5"];

    private readonly AnthropicClient _client;
    private readonly string _model;
    private readonly string _effort;

    public ClaudeService(string apiKey, string model, string effort)
    {
        _client = new AnthropicClient
        {
            ApiKey = apiKey,
            Timeout = TimeSpan.FromSeconds(45),
            MaxRetries = 1,
        };
        _model = string.IsNullOrWhiteSpace(model) ? "claude-opus-5-5" : model.Trim();
        _effort = effort;
    }

    public async Task<ProcessOutput> ProcessAsync(ProcessRequest req, CancellationToken ct = default)
    {
        var parameters = new MessageCreateParams
        {
            Model = _model,
            MaxTokens = 16000,
            System = req.SystemPrompt,
            OutputConfig = new BetaOutputConfig { Effort = ParseEffort(_effort) },
            Messages = [new BetaUserMessageParam { Content = TextUtil.UserContent(req) }],
        };
        if (FallbackModels.Contains(_model))
        {
            parameters = parameters with
            {
                Betas = [AnthropicBeta.ServerSideFallback2026_07_01],
                Fallbacks = new Default(),
            };
        }

        BetaMessage response;
        try
        {
            response = await _client.Beta.Messages.Create(parameters, ct);
        }
        catch (AnthropicUnauthorizedException ex)
        {
            throw new UserFacingException("La API key no es válida. Revísala en Ajustes.", ex);
        }
        catch (AnthropicForbiddenException ex)
        {
            throw new UserFacingException("Tu cuenta no tiene permiso para usar este modelo.", ex);
        }
        catch (AnthropicNotFoundException ex)
        {
            throw new UserFacingException($"El modelo «{_model}» no existe. Cámbialo en Ajustes.", ex);
        }
        catch (AnthropicRateLimitException ex)
        {
            throw new UserFacingException("Demasiadas peticiones o sin saldo. Espera un momento o revisa tu cuenta de Anthropic.", ex);
        }
        catch (AnthropicBadRequestException ex)
        {
            throw new UserFacingException("Petición rechazada por la API: " + ex.Message, ex);
        }
        catch (Anthropic5xxException ex)
        {
            throw new UserFacingException("El servicio de Claude tiene problemas temporales. Inténtalo de nuevo.", ex);
        }
        catch (AnthropicIOException ex)
        {
            throw new UserFacingException("Sin conexión con Claude. Comprueba tu internet.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new UserFacingException("Claude tardó demasiado en responder.", ex);
        }

        if (response.StopReason == "refusal")
            throw new UserFacingException("Claude no ha procesado este texto (rechazo por política de uso).");

        var result = string.Concat(response.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
        result = TextUtil.Clean(result);
        if (string.IsNullOrWhiteSpace(result))
            throw new UserFacingException("Claude devolvió una respuesta vacía.");

        if (response.StopReason == "max_tokens")
            throw new UserFacingException("El texto es demasiado largo; selecciona un fragmento más corto.");

        var usage = new UsageInfo((int?)response.Usage?.InputTokens, (int?)response.Usage?.OutputTokens);
        return new ProcessOutput(TextUtil.Finish(req, result), usage);
    }

    private static ApiEnum<string, Effort> ParseEffort(string effort) => effort?.ToLowerInvariant() switch
    {
        "medium" => Effort.Medium,
        "high" => Effort.High,
        _ => Effort.Low,
    };
}
