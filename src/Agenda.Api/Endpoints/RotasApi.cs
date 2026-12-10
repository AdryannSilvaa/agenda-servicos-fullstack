using Agenda.Api.Dados;
using Agenda.Api.Seguranca;
using Agenda.Api.Servicos;
using Microsoft.EntityFrameworkCore;

namespace Agenda.Api.Endpoints;

public static class RotasApi
{
    public const string PoliticaAdmin = "admin";

    /// <summary>Rotas públicas usadas pela página de agendamento.</summary>
    public static IEndpointRouteBuilder MapPublico(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").WithTags("Público");

        api.MapGet("/servicos", (AgendaService s) => s.ListarServicos())
            .WithSummary("Serviços ativos com duração e preço");

        api.MapGet("/profissionais", (AgendaService s) => s.ListarProfissionais())
            .WithSummary("Profissionais ativos");

        api.MapGet("/horarios", async (int profissionalId, int servicoId, DateOnly data, AgendaService s) =>
                Http(await s.HorariosDisponiveis(profissionalId, servicoId, data)))
            .WithSummary("Horários livres do profissional para o serviço na data (HH:mm)");

        api.MapPost("/agendamentos", async (NovoAgendamentoRequest req, AgendaService s) =>
            {
                var r = await s.Agendar(req);
                return r.Sucesso
                    ? Results.Created($"/api/agendamentos/{r.Valor!.Codigo}", r.Valor)
                    : Problema(r.Erro!);
            })
            .WithSummary("Cria um agendamento e devolve o código para o cliente");

        api.MapGet("/agendamentos/{codigo}", async (string codigo, string telefone, AgendaService s) =>
                Http(await s.ConsultarPorCodigo(codigo, telefone)))
            .WithSummary("Consulta um agendamento pelo código e telefone do cliente");

        api.MapDelete("/agendamentos/{codigo}", async (string codigo, string telefone, AgendaService s) =>
                Http(await s.CancelarPeloCliente(codigo, telefone)))
            .WithSummary("Cancelamento pelo cliente (código + telefone)");

        return app;
    }

    public static IEndpointRouteBuilder MapAutenticacao(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/login", async (LoginRequest req, AgendaDb db, ServicoDeTokens tokens) =>
            {
                var usuario = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Login == req.Login);
                // Mesma resposta para usuário inexistente e senha errada: não revela quais logins existem.
                if (usuario is null || !Senhas.Verificar(req.Senha, usuario.SenhaHash))
                    return Results.Problem("Usuário ou senha inválidos.", statusCode: StatusCodes.Status401Unauthorized);

                return Results.Ok(tokens.Emitir(usuario.Login, PoliticaAdmin));
            })
            .WithTags("Autenticação")
            .WithSummary("Login do administrador; devolve um JWT")
            .RequireRateLimiting("login");

        return app;
    }

    /// <summary>Rotas do painel, protegidas por JWT com papel "admin".</summary>
    public static IEndpointRouteBuilder MapAdmin(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").WithTags("Administração").RequireAuthorization(PoliticaAdmin);

        admin.MapGet("/agendamentos", (DateOnly data, int? profissionalId, AgendaService s) => s.ListarDoDia(data, profissionalId))
            .WithSummary("Agenda do dia, com todos os status");

        admin.MapGet("/resumo", (DateOnly data, AgendaService s) => s.Resumo(data))
            .WithSummary("Totais do dia: status, faturamento e ocupação");

        admin.MapPost("/agendamentos/{id:int}/cancelar", async (int id, CancelamentoRequest? req, AgendaService s) =>
                Http(await s.CancelarPeloAdmin(id, req?.Motivo)))
            .WithSummary("Cancela um agendamento informando o motivo");

        admin.MapPost("/agendamentos/{id:int}/concluir", async (int id, AgendaService s) =>
                Http(await s.Concluir(id)))
            .WithSummary("Marca o atendimento como concluído");

        return app;
    }

    private static IResult Http<T>(Resultado<T> r) => r.Sucesso ? Results.Ok(r.Valor) : Problema(r.Erro!);

    private static IResult Problema(Erro erro) => Results.Problem(
        detail: erro.Mensagem,
        statusCode: erro.Tipo switch
        {
            TipoErro.NaoEncontrado => StatusCodes.Status404NotFound,
            TipoErro.Conflito => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        });
}
