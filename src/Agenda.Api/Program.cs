using System.Reflection;
using System.Text.Json.Serialization;
using Agenda.Api.Dados;
using Agenda.Api.Dominio;
using Agenda.Api.Endpoints;
using Agenda.Api.Seguranca;
using Agenda.Api.Servicos;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------- Configuração ----------
builder.Services.Configure<OpcoesAgenda>(builder.Configuration.GetSection("Agenda"));
builder.Services.Configure<OpcoesJwt>(builder.Configuration.GetSection("Jwt"));
var opcoesJwt = builder.Configuration.GetSection("Jwt").Get<OpcoesJwt>() ?? new OpcoesJwt();

// ---------- Dados e serviços ----------
builder.Services.AddDbContext<AgendaDb>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Agenda") ?? "Data Source=agenda.db"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<AgendaService>();
builder.Services.AddSingleton<ServicoDeTokens>();

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// ---------- Segurança ----------
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = opcoesJwt.Emissor,
            ValidateAudience = true,
            ValidAudience = opcoesJwt.Audiencia,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = opcoesJwt.ChaveDeAssinatura(),
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ServicoDeTokens.ClaimNome,
            RoleClaimType = ServicoDeTokens.ClaimPapel
        };
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(RotasApi.PoliticaAdmin, p => p.RequireRole(RotasApi.PoliticaAdmin));

// Limita tentativas de login para dificultar força bruta.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddFixedWindowLimiter("login", janela =>
    {
        janela.PermitLimit = builder.Configuration.GetValue("Seguranca:LoginsPorMinuto", 10);
        janela.Window = TimeSpan.FromMinutes(1);
        janela.QueueLimit = 0;
    });
});

// ---------- Swagger ----------
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Agenda de Serviços API",
        Version = "v1",
        Description = "Agendamento online com horários livres, cancelamento pelo cliente e painel administrativo com JWT."
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Name = "Authorization",
        Description = "Cole o token devolvido por /api/auth/login"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
            Array.Empty<string>()
        }
    });
    var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xml)) c.IncludeXmlComments(xml);
});

var app = builder.Build();

// ---------- Pipeline ----------
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseDefaultFiles();   // wwwroot/index.html (agendamento) e wwwroot/admin.html (painel)
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.UseSwagger();
app.UseSwaggerUI(c => c.DocumentTitle = "Agenda de Serviços API");

app.MapHealthChecks("/health");
app.MapPublico();
app.MapAutenticacao();
app.MapAdmin();

// Cria o banco e os dados iniciais na primeira execução.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AgendaDb>();
    db.Database.EnsureCreated();
    DadosIniciais.Popular(db,
        app.Configuration["Admin:Login"] ?? "admin",
        app.Configuration["Admin:Senha"] ?? throw new InvalidOperationException("Configure Admin:Senha."));
}

app.Run();

/// <summary>Exposto para os testes de integração com WebApplicationFactory.</summary>
public partial class Program { }
