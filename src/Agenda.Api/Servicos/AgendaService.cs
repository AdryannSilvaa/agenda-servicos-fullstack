using System.Security.Cryptography;
using Agenda.Api.Dados;
using Agenda.Api.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Agenda.Api.Servicos;

public class AgendaService(AgendaDb db, IOptions<OpcoesAgenda> opcoes, TimeProvider relogio)
{
    private readonly OpcoesAgenda _opcoes = opcoes.Value;

    /// <summary>Agora no fuso da empresa (o servidor costuma rodar em UTC).</summary>
    public DateTime Agora()
    {
        var fuso = TimeZoneInfo.FindSystemTimeZoneById(_opcoes.FusoHorario);
        return TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), fuso).DateTime;
    }

    public async Task<List<ServicoResponse>> ListarServicos() =>
        await db.Servicos.AsNoTracking().Where(s => s.Ativo).OrderBy(s => s.Nome)
            .Select(s => new ServicoResponse(s.Id, s.Nome, s.DuracaoMinutos, s.Preco)).ToListAsync();

    public async Task<List<ProfissionalResponse>> ListarProfissionais() =>
        await db.Profissionais.AsNoTracking().Where(p => p.Ativo).OrderBy(p => p.Nome)
            .Select(p => new ProfissionalResponse(p.Id, p.Nome, p.Especialidade)).ToListAsync();

    public async Task<Resultado<HorariosResponse>> HorariosDisponiveis(int profissionalId, int servicoId, DateOnly data)
    {
        var (profissional, servico, erro) = await CarregarProfissionalEServico(profissionalId, servicoId);
        if (erro is not null)
            return Resultado<HorariosResponse>.Falha(erro.Tipo, erro.Mensagem);

        var ocupados = await Ocupados(profissional!.Id, data);
        var livres = RegrasAgenda.HorariosLivres(data, servico!.DuracaoMinutos, ocupados, Agora(), _opcoes);

        return Resultado<HorariosResponse>.Ok(new HorariosResponse(
            data, profissional.Id, servico.Id, livres.Select(h => h.ToString("HH:mm")).ToList()));
    }

    public async Task<Resultado<AgendamentoResponse>> Agendar(NovoAgendamentoRequest req)
    {
        var nome = req.ClienteNome?.Trim() ?? "";
        if (nome.Length is < 3 or > 100)
            return Falha<AgendamentoResponse>(TipoErro.Validacao, "Informe o nome do cliente (3 a 100 caracteres).");

        var telefone = RegrasAgenda.NormalizarTelefone(req.ClienteTelefone);
        if (telefone is null)
            return Falha<AgendamentoResponse>(TipoErro.Validacao, "Informe um telefone com DDD (10 ou 11 dígitos).");

        var (profissional, servico, erro) = await CarregarProfissionalEServico(req.ProfissionalId, req.ServicoId);
        if (erro is not null)
            return Falha<AgendamentoResponse>(erro.Tipo, erro.Mensagem);

        var inicio = DateTime.SpecifyKind(req.Inicio, DateTimeKind.Unspecified);
        var mensagem = RegrasAgenda.ValidarHorario(inicio, servico!.DuracaoMinutos, Agora(), _opcoes);
        if (mensagem is not null)
            return Falha<AgendamentoResponse>(TipoErro.Validacao, mensagem);

        var fim = inicio.AddMinutes(servico.DuracaoMinutos);

        // A verificação e a gravação ficam na mesma transação para dois clientes não pegarem o mesmo horário.
        await using var transacao = await db.Database.BeginTransactionAsync();

        var conflito = await db.Agendamentos.AnyAsync(a =>
            a.ProfissionalId == profissional!.Id &&
            a.Status != StatusAgendamento.Cancelado &&
            a.Inicio < fim && a.Fim > inicio);
        if (conflito)
            return Falha<AgendamentoResponse>(TipoErro.Conflito, "Este horário acabou de ser ocupado. Escolha outro.");

        var agendamento = new Agendamento
        {
            Codigo = await GerarCodigoUnico(),
            ProfissionalId = profissional!.Id,
            ServicoId = servico.Id,
            ClienteNome = nome,
            ClienteTelefone = telefone,
            Inicio = inicio,
            Fim = fim,
            CriadoEm = Agora()
        };
        db.Agendamentos.Add(agendamento);
        await db.SaveChangesAsync();
        await transacao.CommitAsync();

        agendamento.Profissional = profissional;
        agendamento.Servico = servico;
        return Resultado<AgendamentoResponse>.Ok(AgendamentoResponse.De(agendamento));
    }

    public async Task<Resultado<AgendamentoResponse>> ConsultarPorCodigo(string codigo, string telefone)
    {
        var agendamento = await BuscarPorCodigoETelefone(codigo, telefone);
        return agendamento is null
            ? Falha<AgendamentoResponse>(TipoErro.NaoEncontrado, "Agendamento não encontrado para este código e telefone.")
            : Resultado<AgendamentoResponse>.Ok(AgendamentoResponse.De(agendamento));
    }

    /// <summary>Cancelamento pelo próprio cliente: exige código e telefone e respeita a antecedência mínima.</summary>
    public async Task<Resultado<AgendamentoResponse>> CancelarPeloCliente(string codigo, string telefone)
    {
        var agendamento = await BuscarPorCodigoETelefone(codigo, telefone);
        if (agendamento is null)
            return Falha<AgendamentoResponse>(TipoErro.NaoEncontrado, "Agendamento não encontrado para este código e telefone.");

        if (agendamento.Inicio < Agora().AddMinutes(_opcoes.AntecedenciaMinimaMinutos))
            return Falha<AgendamentoResponse>(TipoErro.Validacao,
                $"Cancelamentos online só até {_opcoes.AntecedenciaMinimaMinutos} minutos antes. Fale com o estabelecimento.");

        return await Cancelar(agendamento, "Cancelado pelo cliente");
    }

    public async Task<Resultado<AgendamentoResponse>> CancelarPeloAdmin(int id, string? motivo)
    {
        var agendamento = await Carregar(id);
        return agendamento is null
            ? Falha<AgendamentoResponse>(TipoErro.NaoEncontrado, "Agendamento não encontrado.")
            : await Cancelar(agendamento, string.IsNullOrWhiteSpace(motivo) ? "Cancelado pelo estabelecimento" : motivo.Trim());
    }

    public async Task<Resultado<AgendamentoResponse>> Concluir(int id)
    {
        var agendamento = await Carregar(id);
        if (agendamento is null)
            return Falha<AgendamentoResponse>(TipoErro.NaoEncontrado, "Agendamento não encontrado.");
        if (agendamento.Status != StatusAgendamento.Agendado)
            return Falha<AgendamentoResponse>(TipoErro.Conflito, $"Não é possível concluir um agendamento {agendamento.Status.ToString().ToLowerInvariant()}.");
        if (agendamento.Inicio > Agora())
            return Falha<AgendamentoResponse>(TipoErro.Validacao, "O atendimento ainda não começou.");

        agendamento.Status = StatusAgendamento.Concluido;
        await db.SaveChangesAsync();
        return Resultado<AgendamentoResponse>.Ok(AgendamentoResponse.De(agendamento));
    }

    public async Task<List<AgendamentoResponse>> ListarDoDia(DateOnly data, int? profissionalId)
    {
        var (de, ate) = LimitesDoDia(data);
        var consulta = db.Agendamentos.AsNoTracking()
            .Include(a => a.Profissional).Include(a => a.Servico)
            .Where(a => a.Inicio >= de && a.Inicio < ate);
        if (profissionalId is not null)
            consulta = consulta.Where(a => a.ProfissionalId == profissionalId);

        var lista = await consulta.OrderBy(a => a.Inicio).ThenBy(a => a.ProfissionalId).ToListAsync();
        return lista.Select(AgendamentoResponse.De).ToList();
    }

    public async Task<ResumoDoDia> Resumo(DateOnly data)
    {
        var (de, ate) = LimitesDoDia(data);
        var doDia = await db.Agendamentos.AsNoTracking().Include(a => a.Servico)
            .Where(a => a.Inicio >= de && a.Inicio < ate).ToListAsync();
        var profissionais = await db.Profissionais.CountAsync(p => p.Ativo);

        var ativos = doDia.Where(a => a.Status != StatusAgendamento.Cancelado).ToList();
        var minutosOcupados = ativos.Sum(a => (a.Fim - a.Inicio).TotalMinutes);
        var minutosDisponiveis = (_opcoes.HoraFechamento - _opcoes.HoraAbertura) * 60.0 * profissionais;

        return new ResumoDoDia(
            data,
            doDia.Count(a => a.Status == StatusAgendamento.Agendado),
            doDia.Count(a => a.Status == StatusAgendamento.Concluido),
            doDia.Count(a => a.Status == StatusAgendamento.Cancelado),
            ativos.Sum(a => a.Servico!.Preco),
            doDia.Where(a => a.Status == StatusAgendamento.Concluido).Sum(a => a.Servico!.Preco),
            minutosDisponiveis == 0 ? 0 : Math.Round(minutosOcupados / minutosDisponiveis * 100, 1));
    }

    // ---------- auxiliares ----------

    private async Task<Resultado<AgendamentoResponse>> Cancelar(Agendamento agendamento, string motivo)
    {
        if (agendamento.Status != StatusAgendamento.Agendado)
            return Falha<AgendamentoResponse>(TipoErro.Conflito, $"Este agendamento já está {agendamento.Status.ToString().ToLowerInvariant()}.");

        agendamento.Status = StatusAgendamento.Cancelado;
        agendamento.MotivoCancelamento = motivo.Length > 200 ? motivo[..200] : motivo;
        await db.SaveChangesAsync();
        return Resultado<AgendamentoResponse>.Ok(AgendamentoResponse.De(agendamento));
    }

    private Task<Agendamento?> Carregar(int id) =>
        db.Agendamentos.Include(a => a.Profissional).Include(a => a.Servico).FirstOrDefaultAsync(a => a.Id == id);

    private async Task<Agendamento?> BuscarPorCodigoETelefone(string codigo, string telefone)
    {
        var tel = RegrasAgenda.NormalizarTelefone(telefone);
        var cod = codigo?.Trim().ToUpperInvariant();
        if (tel is null || string.IsNullOrEmpty(cod))
            return null;

        return await db.Agendamentos.Include(a => a.Profissional).Include(a => a.Servico)
            .FirstOrDefaultAsync(a => a.Codigo == cod && a.ClienteTelefone == tel);
    }

    private async Task<(Profissional?, Servico?, Erro?)> CarregarProfissionalEServico(int profissionalId, int servicoId)
    {
        var profissional = await db.Profissionais.FirstOrDefaultAsync(p => p.Id == profissionalId && p.Ativo);
        if (profissional is null)
            return (null, null, new Erro(TipoErro.NaoEncontrado, "Profissional não encontrado."));

        var servico = await db.Servicos.FirstOrDefaultAsync(s => s.Id == servicoId && s.Ativo);
        if (servico is null)
            return (null, null, new Erro(TipoErro.NaoEncontrado, "Serviço não encontrado."));

        return (profissional, servico, null);
    }

    private async Task<List<(DateTime Inicio, DateTime Fim)>> Ocupados(int profissionalId, DateOnly data)
    {
        var (de, ate) = LimitesDoDia(data);
        var lista = await db.Agendamentos.AsNoTracking()
            .Where(a => a.ProfissionalId == profissionalId && a.Status != StatusAgendamento.Cancelado
                        && a.Inicio < ate && a.Fim > de)
            .Select(a => new { a.Inicio, a.Fim })
            .ToListAsync();
        return lista.Select(a => (a.Inicio, a.Fim)).ToList();
    }

    private static (DateTime De, DateTime Ate) LimitesDoDia(DateOnly data)
    {
        var de = data.ToDateTime(TimeOnly.MinValue);
        return (de, de.AddDays(1));
    }

    // Sem 0/O e 1/I para o cliente não confundir ao digitar.
    private const string AlfabetoCodigo = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private async Task<string> GerarCodigoUnico()
    {
        while (true)
        {
            var codigo = RandomNumberGenerator.GetString(AlfabetoCodigo, 6);
            if (!await db.Agendamentos.AnyAsync(a => a.Codigo == codigo))
                return codigo;
        }
    }

    private static Resultado<T> Falha<T>(TipoErro tipo, string mensagem) => Resultado<T>.Falha(tipo, mensagem);
}
