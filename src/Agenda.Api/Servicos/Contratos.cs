using Agenda.Api.Dominio;

namespace Agenda.Api.Servicos;

public sealed record ServicoResponse(int Id, string Nome, int DuracaoMinutos, decimal Preco);

public sealed record ProfissionalResponse(int Id, string Nome, string Especialidade);

public sealed record HorariosResponse(DateOnly Data, int ProfissionalId, int ServicoId, IReadOnlyList<string> Horarios);

/// <summary>Pedido de agendamento. <c>Inicio</c> é data e hora local, ex.: 2026-12-15T10:00:00.</summary>
public sealed record NovoAgendamentoRequest(
    int ProfissionalId,
    int ServicoId,
    DateTime Inicio,
    string ClienteNome,
    string ClienteTelefone);

public sealed record AgendamentoResponse(
    int Id,
    string Codigo,
    DateTime Inicio,
    DateTime Fim,
    string Profissional,
    string Servico,
    decimal Preco,
    string ClienteNome,
    string ClienteTelefone,
    StatusAgendamento Status,
    string? MotivoCancelamento)
{
    public static AgendamentoResponse De(Agendamento a) => new(
        a.Id, a.Codigo, a.Inicio, a.Fim,
        a.Profissional?.Nome ?? "", a.Servico?.Nome ?? "", a.Servico?.Preco ?? 0,
        a.ClienteNome, a.ClienteTelefone, a.Status, a.MotivoCancelamento);
}

public sealed record CancelamentoRequest(string? Motivo);

public sealed record LoginRequest(string Login, string Senha);

public sealed record ResumoDoDia(
    DateOnly Data,
    int Agendados,
    int Concluidos,
    int Cancelados,
    decimal FaturamentoPrevisto,
    decimal FaturamentoRealizado,
    double OcupacaoPercentual);

public enum TipoErro { Validacao, NaoEncontrado, Conflito }

public sealed record Erro(TipoErro Tipo, string Mensagem);

public sealed class Resultado<T>
{
    private Resultado(T? valor, Erro? erro) { Valor = valor; Erro = erro; }

    public T? Valor { get; }
    public Erro? Erro { get; }
    public bool Sucesso => Erro is null;

    public static Resultado<T> Ok(T valor) => new(valor, null);
    public static Resultado<T> Falha(TipoErro tipo, string mensagem) => new(default, new Erro(tipo, mensagem));
}
