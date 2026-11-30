using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace FormaturasFlow.Api.Whatsapp;

/*  Cliente HTTP da Evolution API. A Evolution é um serviço Node à parte; daqui
    só falamos REST. Endpoint de texto (Evolution v2): POST /message/sendText/
    {instance} com header `apikey` e corpo { number, text }.  */
public sealed class EvolutionWhatsappClient(
    HttpClient http,
    IOptions<EvolutionOptions> opt,
    ILogger<EvolutionWhatsappClient> log)
{
    private readonly EvolutionOptions _opt = opt.Value;

    public bool Configurado =>
        _opt.Enabled
        && !string.IsNullOrWhiteSpace(_opt.BaseUrl)
        && !string.IsNullOrWhiteSpace(_opt.ApiKey)
        && !string.IsNullOrWhiteSpace(_opt.Instance);

    public async Task<bool> EnviarTextoAsync(string? telefone, string texto, CancellationToken ct = default)
    {
        if (!Configurado) return false;

        var numero = NumeroBrasil(telefone);
        if (numero is null)
        {
            log.LogWarning("Lembrete não enviado: telefone inválido ({Tel}).", telefone);
            return false;
        }

        var url = $"{_opt.BaseUrl.TrimEnd('/')}/message/sendText/{_opt.Instance}";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Add("apikey", _opt.ApiKey);
        req.Content = JsonContent.Create(new { number = numero, text = texto });

        try
        {
            using var resp = await http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(ct);
                log.LogError("Evolution sendText falhou: {Status} {Body}", resp.StatusCode, body);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Evolution sendText exceção");
            return false;
        }
    }

    /*  Brasil: só dígitos, com DDI 55. A Evolution resolve o número a partir
        de 55 + DDD + número.  */
    private static string? NumeroBrasil(string? telefone)
    {
        var d = new string((telefone ?? "").Where(char.IsDigit).ToArray());
        if (d.Length < 10) return null;
        return d.StartsWith("55") ? d : "55" + d;
    }
}
