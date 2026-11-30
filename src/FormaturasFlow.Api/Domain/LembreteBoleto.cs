namespace FormaturasFlow.Api.Domain;

/*  Registro de que um lembrete de boleto já saiu por WhatsApp. Garante que
    cada régua (5 antes / no dia / 5 depois) dispare no MÁXIMO 1x por parcela —
    índice único (ParcelaId, Regra).  */
public class LembreteBoleto
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ParcelaId { get; set; }
    public string Regra { get; set; } = string.Empty; // "5_antes" | "no_dia" | "5_depois"
    public DateTimeOffset EnviadoEm { get; set; } = DateTimeOffset.UtcNow;
}
