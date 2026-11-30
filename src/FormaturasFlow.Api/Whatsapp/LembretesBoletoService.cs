using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using FormaturasFlow.Api.Data;
using FormaturasFlow.Api.Domain;

namespace FormaturasFlow.Api.Whatsapp;

/*  Robô diário de lembrete de boleto por WhatsApp (Evolution).

    Régua: 5 dias ANTES do vencimento, NO dia, e 5 dias DEPOIS. Só boleto em
    aberto. Idempotente por (parcela, régua): cada lembrete sai no máximo 1x.
    Teto diário (aquecimento do número) e ritmo de 3s entre envios pra reduzir
    risco de ban. DESLIGADO até o Evolution estar configurado no .env.  */
public sealed class LembretesBoletoService(
    IServiceScopeFactory scopeFactory,
    IOptions<EvolutionOptions> opt,
    ILogger<LembretesBoletoService> log) : BackgroundService
{
    private readonly EvolutionOptions _opt = opt.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        /*  Acorda a cada 30 min e só age na hora configurada — simples e
            resiliente a restart (sem depender de agendador externo).  */
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await VarrerSeHoraAsync(stoppingToken); }
            catch (Exception ex) { log.LogError(ex, "Varredura de lembretes falhou"); }

            try { await Task.Delay(TimeSpan.FromMinutes(30), stoppingToken); }
            catch (TaskCanceledException) { break; }
        }
    }

    private async Task VarrerSeHoraAsync(CancellationToken ct)
    {
        if (!_opt.Enabled) return;

        /*  Horário de Brasília (UTC-3).  Dispara só na janela da hora escolhida
            — como o laço é de 30 min, cai 1 ou 2 vezes na hora, e a idempotência
            por (parcela, régua) garante que não duplica.  */
        var agoraBr = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3));
        if (agoraBr.Hour != _opt.HoraDisparo) return;

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var zap = scope.ServiceProvider.GetRequiredService<EvolutionWhatsappClient>();
        if (!zap.Configurado) return;

        var hoje = DateOnly.FromDateTime(agoraBr.Date);
        var janelas = new (string regra, DateOnly venc)[]
        {
            ("5_antes",  hoje.AddDays(5)),
            ("no_dia",   hoje),
            ("5_depois", hoje.AddDays(-5)),
        };

        var enviados = 0;
        foreach (var (regra, venc) in janelas)
        {
            if (enviados >= _opt.MaxPorDia) break;

            var alvos = await db.Parcelas
                .Where(p => p.Vencimento == venc
                            && p.Status != StatusParcela.Pago
                            && p.FormaPagamento != null && p.FormaPagamento.ToLower() == "boleto"
                            && !db.LembretesBoleto.Any(l => l.ParcelaId == p.Id && l.Regra == regra))
                .Select(p => new
                {
                    Parcela = p,
                    Nome = p.Contrato!.Aluno!.NomeCompleto,
                    Whatsapp = p.Contrato!.Aluno!.Whatsapp,
                })
                .Take(_opt.MaxPorDia - enviados)
                .ToListAsync(ct);

            foreach (var a in alvos)
            {
                if (string.IsNullOrWhiteSpace(a.Whatsapp)) continue;

                var ok = await zap.EnviarTextoAsync(a.Whatsapp, Mensagem(regra, a.Nome, a.Parcela), ct);
                if (ok)
                {
                    db.LembretesBoleto.Add(new LembreteBoleto { ParcelaId = a.Parcela.Id, Regra = regra });
                    await db.SaveChangesAsync(ct);
                    enviados++;
                }

                /*  Ritmo humano entre envios — anti-ban.  */
                try { await Task.Delay(TimeSpan.FromSeconds(3), ct); }
                catch (TaskCanceledException) { return; }

                if (enviados >= _opt.MaxPorDia) break;
            }
        }

        if (enviados > 0) log.LogInformation("Lembretes de boleto enviados: {N}", enviados);
    }

    private static string Mensagem(string regra, string? nome, Parcela p)
    {
        var primeiro = (nome ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        var ola = primeiro.Length > 0 ? $"Olá, {primeiro}!" : "Olá!";
        var valor = p.Valor.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));
        var venc = p.Vencimento.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        var quando = regra switch
        {
            "5_antes" => $"vence em *5 dias* ({venc})",
            "no_dia"  => $"*vence hoje* ({venc})",
            _         => $"*venceu em {venc}*. Regularize para evitar juros e multa",
        };

        var linha = string.IsNullOrWhiteSpace(p.BoletoLinhaDigitavel)
            ? ""
            : $"\n\nLinha digitável:\n{p.BoletoLinhaDigitavel}";
        var link = string.IsNullOrWhiteSpace(p.BoletoUrl)
            ? ""
            : $"\n2ª via do boleto: {p.BoletoUrl}";

        return $"{ola} 😊\nAqui é da *JM Formaturas e Eventos*.\n"
             + $"Sua parcela {p.Numero} no valor de {valor} {quando}.{linha}{link}\n\n"
             + "Qualquer dúvida, é só chamar por aqui!";
    }
}
