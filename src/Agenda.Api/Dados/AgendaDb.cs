using Agenda.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace Agenda.Api.Dados;

public class AgendaDb(DbContextOptions<AgendaDb> options) : DbContext(options)
{
    public DbSet<Profissional> Profissionais => Set<Profissional>();
    public DbSet<Servico> Servicos => Set<Servico>();
    public DbSet<Agendamento> Agendamentos => Set<Agendamento>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Profissional>(e =>
        {
            e.Property(p => p.Nome).HasMaxLength(100).IsRequired();
            e.Property(p => p.Especialidade).HasMaxLength(100);
        });

        model.Entity<Servico>(e =>
        {
            e.Property(s => s.Nome).HasMaxLength(100).IsRequired();
            // SQLite não tem decimal nativo; guardar em centavos evita erro de arredondamento e permite somar no banco.
            e.Property(s => s.Preco).HasConversion(v => (long)Math.Round(v * 100), v => v / 100m);
        });

        model.Entity<Agendamento>(e =>
        {
            e.Property(a => a.Codigo).HasMaxLength(8).IsRequired();
            e.HasIndex(a => a.Codigo).IsUnique();
            e.HasIndex(a => new { a.ProfissionalId, a.Inicio });
            e.Property(a => a.ClienteNome).HasMaxLength(100).IsRequired();
            e.Property(a => a.ClienteTelefone).HasMaxLength(11).IsRequired();
            e.Property(a => a.MotivoCancelamento).HasMaxLength(200);
            e.HasOne(a => a.Profissional).WithMany().HasForeignKey(a => a.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(a => a.Servico).WithMany().HasForeignKey(a => a.ServicoId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<Usuario>(e =>
        {
            e.Property(u => u.Login).HasMaxLength(50).IsRequired();
            e.HasIndex(u => u.Login).IsUnique();
        });
    }
}
