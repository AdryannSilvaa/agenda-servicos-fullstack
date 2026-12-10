namespace Agenda.Api.Dominio;

public enum StatusAgendamento
{
    Agendado = 0,
    Concluido = 1,
    Cancelado = 2
}

public class Profissional
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";
    public string Especialidade { get; set; } = "";
    public bool Ativo { get; set; } = true;
}

public class Servico
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";
    public int DuracaoMinutos { get; set; }
    public decimal Preco { get; set; }
    public bool Ativo { get; set; } = true;
}

public class Agendamento
{
    public int Id { get; set; }

    /// <summary>Código curto entregue ao cliente para consultar ou cancelar sem login.</summary>
    public string Codigo { get; set; } = "";

    public int ProfissionalId { get; set; }
    public Profissional? Profissional { get; set; }

    public int ServicoId { get; set; }
    public Servico? Servico { get; set; }

    public string ClienteNome { get; set; } = "";
    public string ClienteTelefone { get; set; } = "";

    public DateTime Inicio { get; set; }
    public DateTime Fim { get; set; }

    public StatusAgendamento Status { get; set; } = StatusAgendamento.Agendado;
    public string? MotivoCancelamento { get; set; }
    public DateTime CriadoEm { get; set; }
}

public class Usuario
{
    public int Id { get; set; }
    public string Login { get; set; } = "";
    public string SenhaHash { get; set; } = "";
}
