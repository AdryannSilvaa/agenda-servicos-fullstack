namespace Agenda.Api.Dominio;

/// <summary>Configuração do expediente, lida da seção "Agenda" do appsettings.</summary>
public class OpcoesAgenda
{
    public int HoraAbertura { get; set; } = 8;
    public int HoraFechamento { get; set; } = 18;
    public int IntervaloMinutos { get; set; } = 30;
    public DayOfWeek[] DiasFechados { get; set; } = [DayOfWeek.Sunday];
    public int AntecedenciaMinimaMinutos { get; set; } = 60;
    public int AntecedenciaMaximaDias { get; set; } = 60;
    public string FusoHorario { get; set; } = "America/Sao_Paulo";
}

/// <summary>
/// Regras de horário puras (sem banco nem relógio do sistema), por isso fáceis de testar.
/// </summary>
public static class RegrasAgenda
{
    public static bool Sobrepoe(DateTime inicioA, DateTime fimA, DateTime inicioB, DateTime fimB) =>
        inicioA < fimB && inicioB < fimA;

    /// <summary>Retorna a mensagem de erro, ou null se o horário pode ser agendado.</summary>
    public static string? ValidarHorario(DateTime inicio, int duracaoMinutos, DateTime agora, OpcoesAgenda opcoes)
    {
        if (duracaoMinutos <= 0)
            return "Duração do serviço inválida.";

        if (opcoes.DiasFechados.Contains(inicio.DayOfWeek))
            return "Não abrimos neste dia da semana.";

        var abertura = inicio.Date.AddHours(opcoes.HoraAbertura);
        var fechamento = inicio.Date.AddHours(opcoes.HoraFechamento);
        var fim = inicio.AddMinutes(duracaoMinutos);

        if (inicio < abertura || fim > fechamento)
            return $"O atendimento precisa caber entre {opcoes.HoraAbertura:00}:00 e {opcoes.HoraFechamento:00}:00.";

        if (inicio.Second != 0 || inicio.Millisecond != 0 || (inicio - abertura).TotalMinutes % opcoes.IntervaloMinutos != 0)
            return $"Os horários começam a cada {opcoes.IntervaloMinutos} minutos.";

        if (inicio < agora.AddMinutes(opcoes.AntecedenciaMinimaMinutos))
            return $"Agende com pelo menos {opcoes.AntecedenciaMinimaMinutos} minutos de antecedência.";

        if (inicio.Date > agora.Date.AddDays(opcoes.AntecedenciaMaximaDias))
            return $"A agenda está aberta para os próximos {opcoes.AntecedenciaMaximaDias} dias.";

        return null;
    }

    /// <summary>Lista os inícios livres do dia para um serviço com a duração informada.</summary>
    public static IReadOnlyList<DateTime> HorariosLivres(
        DateOnly dia,
        int duracaoMinutos,
        IEnumerable<(DateTime Inicio, DateTime Fim)> ocupados,
        DateTime agora,
        OpcoesAgenda opcoes)
    {
        var listaOcupados = ocupados.ToList();
        var livres = new List<DateTime>();
        var inicio = dia.ToDateTime(new TimeOnly(opcoes.HoraAbertura, 0));
        var fechamento = dia.ToDateTime(TimeOnly.MinValue).AddHours(opcoes.HoraFechamento);

        for (; inicio.AddMinutes(duracaoMinutos) <= fechamento; inicio = inicio.AddMinutes(opcoes.IntervaloMinutos))
        {
            if (ValidarHorario(inicio, duracaoMinutos, agora, opcoes) is not null)
                continue;

            var fim = inicio.AddMinutes(duracaoMinutos);
            if (listaOcupados.Any(o => Sobrepoe(inicio, fim, o.Inicio, o.Fim)))
                continue;

            livres.Add(inicio);
        }

        return livres;
    }

    /// <summary>Mantém só os dígitos e aceita celular ou fixo com DDD (10 ou 11 dígitos).</summary>
    public static string? NormalizarTelefone(string? telefone)
    {
        if (string.IsNullOrWhiteSpace(telefone))
            return null;
        var digitos = new string(telefone.Where(char.IsAsciiDigit).ToArray());
        if (digitos.StartsWith("55") && digitos.Length is 12 or 13)
            digitos = digitos[2..];
        return digitos.Length is 10 or 11 ? digitos : null;
    }
}
