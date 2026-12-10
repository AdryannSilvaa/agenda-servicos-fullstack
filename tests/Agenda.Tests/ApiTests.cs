using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Agenda.Api.Dominio;
using Agenda.Api.Seguranca;
using Agenda.Api.Servicos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Agenda.Tests;

/// <summary>Relógio parado em segunda-feira, 14/12/2026 às 07:00, para os testes não dependerem da data real.</summary>
public sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => agora;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

/// <summary>Sobe a API com SQLite em memória (a conexão aberta mantém o banco vivo durante os testes).</summary>
public sealed class AgendaFactory : WebApplicationFactory<Program>
{
    private readonly string _conexaoTexto = $"Data Source=agenda-testes-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly SqliteConnection _conexao;

    public AgendaFactory()
    {
        _conexao = new SqliteConnection(_conexaoTexto);
        _conexao.Open();

        // Lidas pelo WebApplication.CreateBuilder antes do Program configurar os serviços.
        Environment.SetEnvironmentVariable("ConnectionStrings__Agenda", _conexaoTexto);
        Environment.SetEnvironmentVariable("Agenda__FusoHorario", "UTC");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Agenda", _conexaoTexto);
        builder.UseSetting("Agenda:FusoHorario", "UTC");
        builder.ConfigureTestServices(s =>
            s.AddSingleton<TimeProvider>(new RelogioFixo(new DateTimeOffset(2026, 12, 14, 7, 0, 0, TimeSpan.Zero))));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _conexao.Dispose();
    }
}

public class ApiTests(AgendaFactory factory) : IClassFixture<AgendaFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _http = factory.CreateClient();

    private async Task<int> IdDoServico(string nome)
    {
        var servicos = await _http.GetFromJsonAsync<List<ServicoResponse>>("/api/servicos", Json);
        return servicos!.Single(s => s.Nome == nome).Id;
    }

    private async Task<int> IdDoProfissional(string nome)
    {
        var profissionais = await _http.GetFromJsonAsync<List<ProfissionalResponse>>("/api/profissionais", Json);
        return profissionais!.Single(p => p.Nome == nome).Id;
    }

    private Task<HttpResponseMessage> Agendar(int profissionalId, int servicoId, string inicio, string telefone = "(14) 99876-5432") =>
        _http.PostAsJsonAsync("/api/agendamentos",
            new NovoAgendamentoRequest(profissionalId, servicoId, DateTime.Parse(inicio), "Cliente de Teste", telefone), Json);

    private async Task<List<string>> Horarios(int profissionalId, int servicoId, string data)
    {
        var r = await _http.GetFromJsonAsync<HorariosResponse>(
            $"/api/horarios?profissionalId={profissionalId}&servicoId={servicoId}&data={data}", Json);
        return r!.Horarios.ToList();
    }

    private async Task<string> TokenAdmin()
    {
        var resp = await _http.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "admin123"));
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<TokenEmitido>(Json))!.Token;
    }

    [Fact]
    public async Task Health_e_paginas_estaticas_respondem()
    {
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync("/health")).StatusCode);

        var index = await _http.GetStringAsync("/");
        Assert.Contains("<html", index);

        var admin = await _http.GetAsync("/admin.html");
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
    }

    [Fact]
    public async Task Catalogo_inicial_e_horarios_do_dia()
    {
        var servicos = await _http.GetFromJsonAsync<List<ServicoResponse>>("/api/servicos", Json);
        var profissionais = await _http.GetFromJsonAsync<List<ProfissionalResponse>>("/api/profissionais", Json);
        Assert.Equal(4, servicos!.Count);
        Assert.Equal(3, profissionais!.Count);

        var horarios = await Horarios(await IdDoProfissional("Rafael Lima"), await IdDoServico("Corte de cabelo"), "2026-12-15");
        Assert.Equal(20, horarios.Count);
        Assert.Equal("08:00", horarios[0]);
    }

    [Fact]
    public async Task Fluxo_do_cliente_agendar_conflitar_consultar_e_cancelar()
    {
        var juliana = await IdDoProfissional("Juliana Torres");
        var corte = await IdDoServico("Corte de cabelo");
        var corteEBarba = await IdDoServico("Corte + barba");

        var criado = await Agendar(juliana, corte, "2026-12-16T10:00:00");
        Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
        var ag = (await criado.Content.ReadFromJsonAsync<AgendamentoResponse>(Json))!;
        Assert.Equal(6, ag.Codigo.Length);
        Assert.Equal("14998765432", ag.ClienteTelefone);
        Assert.Equal(new DateTime(2026, 12, 16, 10, 30, 0), ag.Fim);

        // Mesmo horário e horário que invade o primeiro: conflito.
        Assert.Equal(HttpStatusCode.Conflict, (await Agendar(juliana, corte, "2026-12-16T10:00:00")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Agendar(juliana, corteEBarba, "2026-12-16T09:30:00")).StatusCode);
        Assert.DoesNotContain("10:00", await Horarios(juliana, corte, "2026-12-16"));

        // Consulta e cancelamento exigem o telefone certo (em qualquer formatação).
        var consulta = await _http.GetAsync($"/api/agendamentos/{ag.Codigo.ToLowerInvariant()}?telefone=14998765432");
        Assert.Equal(HttpStatusCode.OK, consulta.StatusCode);

        var errado = await _http.DeleteAsync($"/api/agendamentos/{ag.Codigo}?telefone=14911112222");
        Assert.Equal(HttpStatusCode.NotFound, errado.StatusCode);

        var cancelado = await _http.DeleteAsync($"/api/agendamentos/{ag.Codigo}?telefone=(14)%2099876-5432");
        Assert.Equal(HttpStatusCode.OK, cancelado.StatusCode);
        Assert.Equal(StatusAgendamento.Cancelado, (await cancelado.Content.ReadFromJsonAsync<AgendamentoResponse>(Json))!.Status);

        Assert.Contains("10:00", await Horarios(juliana, corte, "2026-12-16"));
        Assert.Equal(HttpStatusCode.Conflict, (await _http.DeleteAsync($"/api/agendamentos/{ag.Codigo}?telefone=14998765432")).StatusCode);
    }

    [Fact]
    public async Task Valida_dados_do_agendamento()
    {
        var rafael = await IdDoProfissional("Rafael Lima");
        var corte = await IdDoServico("Corte de cabelo");

        Assert.Equal(HttpStatusCode.BadRequest, (await Agendar(rafael, corte, "2026-12-20T10:00:00")).StatusCode); // domingo
        Assert.Equal(HttpStatusCode.BadRequest, (await Agendar(rafael, corte, "2026-12-18T10:00:00", "123")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Agendar(rafael, corte, "2026-12-18T10:10:00")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Agendar(9999, corte, "2026-12-18T10:00:00")).StatusCode);

        var problema = await (await Agendar(rafael, corte, "2026-12-20T10:00:00")).Content.ReadAsStringAsync();
        Assert.Contains("abrimos neste dia", problema); // o JSON pode escapar acentos
    }

    [Fact]
    public async Task Painel_exige_login()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.GetAsync("/api/admin/resumo?data=2026-12-17")).StatusCode);

        var senhaErrada = await _http.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "errada"));
        Assert.Equal(HttpStatusCode.Unauthorized, senhaErrada.StatusCode);

        var usuarioInexistente = await _http.PostAsJsonAsync("/api/auth/login", new LoginRequest("ninguem", "admin123"));
        Assert.Equal(HttpStatusCode.Unauthorized, usuarioInexistente.StatusCode);
    }

    [Fact]
    public async Task Painel_lista_resume_conclui_e_cancela()
    {
        var marcos = await IdDoProfissional("Marcos Vieira");
        var barba = await IdDoServico("Barba");
        var criado = await (await Agendar(marcos, barba, "2026-12-17T11:00:00", "14 3222-1100"))
            .Content.ReadFromJsonAsync<AgendamentoResponse>(Json);

        var requisicao = new HttpRequestMessage(HttpMethod.Get, "/api/admin/agendamentos?data=2026-12-17");
        var token = await TokenAdmin();
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var lista = await (await _http.SendAsync(requisicao)).Content.ReadFromJsonAsync<List<AgendamentoResponse>>(Json);
        Assert.Contains(lista!, a => a.Codigo == criado!.Codigo && a.Profissional == "Marcos Vieira" && a.Preco == 35m);

        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var resumo = await admin.GetFromJsonAsync<ResumoDoDia>("/api/admin/resumo?data=2026-12-17", Json);
        Assert.Equal(1, resumo!.Agendados);
        Assert.Equal(35m, resumo.FaturamentoPrevisto);
        Assert.True(resumo.OcupacaoPercentual > 0);

        // O relógio dos testes está em 14/12, então o atendimento de 17/12 ainda não pode ser concluído.
        var concluir = await admin.PostAsync($"/api/admin/agendamentos/{criado!.Id}/concluir", null);
        Assert.Equal(HttpStatusCode.BadRequest, concluir.StatusCode);

        var cancelar = await admin.PostAsJsonAsync($"/api/admin/agendamentos/{criado.Id}/cancelar", new CancelamentoRequest("Profissional em curso"));
        Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);
        var cancelado = await cancelar.Content.ReadFromJsonAsync<AgendamentoResponse>(Json);
        Assert.Equal(StatusAgendamento.Cancelado, cancelado!.Status);
        Assert.Equal("Profissional em curso", cancelado.MotivoCancelamento);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/admin/agendamentos/99999/concluir", null)).StatusCode);
    }
}
