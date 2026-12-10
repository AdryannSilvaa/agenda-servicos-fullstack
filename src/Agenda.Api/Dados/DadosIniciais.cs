using Agenda.Api.Dominio;
using Agenda.Api.Seguranca;

namespace Agenda.Api.Dados;

public static class DadosIniciais
{
    /// <summary>Cria o administrador e o catálogo de exemplo quando o banco está vazio.</summary>
    public static void Popular(AgendaDb db, string loginAdmin, string senhaAdmin)
    {
        if (!db.Usuarios.Any())
            db.Usuarios.Add(new Usuario { Login = loginAdmin, SenhaHash = Senhas.Gerar(senhaAdmin) });

        if (!db.Servicos.Any())
        {
            db.Servicos.AddRange(
                new Servico { Nome = "Corte de cabelo", DuracaoMinutos = 30, Preco = 45m },
                new Servico { Nome = "Barba", DuracaoMinutos = 30, Preco = 35m },
                new Servico { Nome = "Corte + barba", DuracaoMinutos = 60, Preco = 70m },
                new Servico { Nome = "Coloração", DuracaoMinutos = 90, Preco = 120m });
        }

        if (!db.Profissionais.Any())
        {
            db.Profissionais.AddRange(
                new Profissional { Nome = "Rafael Lima", Especialidade = "Cortes masculinos" },
                new Profissional { Nome = "Juliana Torres", Especialidade = "Coloração e cortes" },
                new Profissional { Nome = "Marcos Vieira", Especialidade = "Barba e acabamento" });
        }

        db.SaveChanges();
    }
}
