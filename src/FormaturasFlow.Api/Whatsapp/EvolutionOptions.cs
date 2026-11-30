namespace FormaturasFlow.Api.Whatsapp;

/*  Configuração do envio de WhatsApp pela Evolution API (número NÃO-oficial da
    JM, conectado por QR Code). Tudo vazio/false por padrão: o robô de lembrete
    fica DESLIGADO até preencher no .env — assim o deploy não dispara nada antes
    de a instância existir e o número estar aquecido.  */
public class EvolutionOptions
{
    public const string SectionName = "Evolution";

    /*  Liga o robô de lembrete. Só vale com BaseUrl/ApiKey/Instance preenchidos.  */
    public bool Enabled { get; set; } = false;

    public string BaseUrl { get; set; } = string.Empty;   // ex.: https://evo.jmformaturas.com
    public string ApiKey { get; set; } = string.Empty;    // apikey da Evolution
    public string Instance { get; set; } = string.Empty;  // nome da instância conectada

    /*  Hora (horário de Brasília, UTC-3) em que a varredura diária dispara.  */
    public int HoraDisparo { get; set; } = 9;

    /*  Teto de envios por dia — trava de AQUECIMENTO do número: começa baixo e
        sobe com o tempo, pra não parecer robô e reduzir risco de ban.  */
    public int MaxPorDia { get; set; } = 30;
}
