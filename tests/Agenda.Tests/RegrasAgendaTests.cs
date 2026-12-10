using Agenda.Api.Dominio;
using Agenda.Api.Seguranca;

namespace Agenda.Tests;

public class RegrasAgendaTests
{
    private static readonly OpcoesAgenda Opcoes = new(); // 08h-18h, 30 min, fecha domingo, 60 min de antecedência
    private static readonly DateTime Agora = new(2026, 12, 14, 7, 0, 0); // segunda-feira, 07:00
    private static readonly DateOnly Terca = new(2026, 12, 15);

    [Fact]
    public void Dia_livre_tem_todos_os_horarios_do_expediente()
    {
        var livres = RegrasAgenda.HorariosLivres(Terca, 30, [], Agora, Opcoes);

        Assert.Equal(20, livres.Count);
        Assert.Equal(new DateTime(2026, 12, 15, 8, 0, 0), livres[0]);
        Assert.Equal(new DateTime(2026, 12, 15, 17, 30, 0), livres[^1]);
    }

    [Fact]
    public void Servico_longo_nao_passa_do_fechamento()
    {
        var livres = RegrasAgenda.HorariosLivres(Terca, 90, [], Agora, Opcoes);
        Assert.Equal(new DateTime(2026, 12, 15, 16, 30, 0), livres[^1]);
    }

    [Fact]
    public void Remove_horarios_que_colidem_com_agendamentos()
    {
        var ocupado = (new DateTime(2026, 12, 15, 10, 0, 0), new DateTime(2026, 12, 15, 11, 0, 0));

        var livres = RegrasAgenda.HorariosLivres(Terca, 60, [ocupado], Agora, Opcoes)
            .Select(h => h.ToString("HH:mm")).ToList();

        Assert.Contains("09:00", livres);
        Assert.DoesNotContain("09:30", livres); // 09:30-10:30 colide
        Assert.DoesNotContain("10:00", livres);
        Assert.DoesNotContain("10:30", livres);
        Assert.Contains("11:00", livres);
    }

    [Fact]
    public void Hoje_respeita_antecedencia_minima()
    {
        var agora = new DateTime(2026, 12, 15, 9, 10, 0);
        var livres = RegrasAgenda.HorariosLivres(Terca, 30, [], agora, Opcoes);
        Assert.Equal(new DateTime(2026, 12, 15, 10, 30, 0), livres[0]);
    }

    [Fact]
    public void Domingo_nao_tem_horarios()
    {
        Assert.Empty(RegrasAgenda.HorariosLivres(new DateOnly(2026, 12, 20), 30, [], Agora, Opcoes));
    }

    [Theory]
    [InlineData("2026-12-20T10:00:00", "Não abrimos")]          // domingo
    [InlineData("2026-12-15T07:30:00", "precisa caber")]        // antes de abrir
    [InlineData("2026-12-15T17:45:00", "precisa caber")]        // termina depois de fechar
    [InlineData("2026-12-15T10:15:00", "a cada 30 minutos")]    // fora da grade
    [InlineData("2026-12-14T07:30:00", "precisa caber")]        // antes de abrir, hoje
    [InlineData("2026-12-14T08:00:00", null)]                   // exatamente 60 min depois de agora
    [InlineData("2027-03-02T10:00:00", "próximos 60 dias")]
    public void Valida_horario(string inicio, string? trechoDoErro)
    {
        var erro = RegrasAgenda.ValidarHorario(DateTime.Parse(inicio), 30, Agora, Opcoes);

        if (trechoDoErro is null)
            Assert.Null(erro);
        else
            Assert.Contains(trechoDoErro, erro);
    }

    [Fact]
    public void Horario_passado_e_rejeitado()
    {
        var erro = RegrasAgenda.ValidarHorario(new DateTime(2026, 12, 14, 8, 0, 0), 30, new DateTime(2026, 12, 14, 12, 0, 0), Opcoes);
        Assert.Contains("antecedência", erro);
    }

    [Theory]
    [InlineData(10, 11, 11, 12, false)] // encostados não colidem
    [InlineData(10, 12, 11, 13, true)]
    [InlineData(10, 13, 11, 12, true)]
    [InlineData(11, 12, 10, 11, false)]
    public void Sobreposicao(int iniA, int fimA, int iniB, int fimB, bool esperado)
    {
        var d = new DateTime(2026, 12, 15);
        Assert.Equal(esperado, RegrasAgenda.Sobrepoe(d.AddHours(iniA), d.AddHours(fimA), d.AddHours(iniB), d.AddHours(fimB)));
    }

    [Theory]
    [InlineData("(14) 99876-5432", "14998765432")]
    [InlineData("14 3222-1100", "1432221100")]
    [InlineData("+55 14 99876-5432", "14998765432")]
    [InlineData("99876-5432", null)]
    [InlineData("", null)]
    public void Normaliza_telefone(string entrada, string? esperado)
    {
        Assert.Equal(esperado, RegrasAgenda.NormalizarTelefone(entrada));
    }
}

public class SenhasTests
{
    [Fact]
    public void Hash_confere_com_a_senha_certa_e_nao_com_a_errada()
    {
        var hash = Senhas.Gerar("segredo123");

        Assert.StartsWith("pbkdf2$", hash);
        Assert.DoesNotContain("segredo123", hash);
        Assert.True(Senhas.Verificar("segredo123", hash));
        Assert.False(Senhas.Verificar("Segredo123", hash));
    }

    [Fact]
    public void Mesma_senha_gera_hashes_diferentes_por_causa_do_salt()
    {
        Assert.NotEqual(Senhas.Gerar("abc"), Senhas.Gerar("abc"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("texto-puro")]
    [InlineData("pbkdf2$abc$x$y")]
    [InlineData("pbkdf2$1000$***$***")]
    public void Hash_invalido_nao_autentica(string armazenado)
    {
        Assert.False(Senhas.Verificar("qualquer", armazenado));
    }
}
