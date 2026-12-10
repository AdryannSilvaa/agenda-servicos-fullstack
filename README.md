# Agenda de Serviços: agendamento online full stack

[![ci](https://github.com/AdryannSilvaa/agenda-servicos-fullstack/actions/workflows/ci.yml/badge.svg)](https://github.com/AdryannSilvaa/agenda-servicos-fullstack/actions/workflows/ci.yml)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)
![SQLite](https://img.shields.io/badge/SQLite-EF%20Core-003B57)
![JWT](https://img.shields.io/badge/auth-JWT-orange)
![Licença MIT](https://img.shields.io/badge/licen%C3%A7a-MIT-green)

Sistema de agendamento para salões, barbearias, clínicas e outros negócios de serviço.
O cliente escolhe serviço, profissional e horário livre, e recebe um código para consultar
ou cancelar. O estabelecimento usa um painel protegido por login para acompanhar o dia.

- **Back-end:** ASP.NET Core 8 Minimal API, EF Core com SQLite, autenticação JWT, rate limiting no login, ProblemDetails, Swagger
- **Front-end:** HTML, CSS e JavaScript puro (ES modules), servidos pela própria API, sem build
- **Qualidade:** testes unitários das regras e testes de integração HTTP com `WebApplicationFactory` e relógio fixo; CI com build da imagem Docker

| Agendamento (cliente) | Painel (estabelecimento) |
|---|---|
| ![Página de agendamento](docs/agendamento.png) | ![Painel administrativo](docs/painel.png) |

## Regras de negócio

- Expediente configurável (padrão 08h às 18h, grade de 30 min, fechado aos domingos)
- O serviço precisa caber inteiro no expediente (um serviço de 90 min começa no máximo às 16h30)
- Um profissional não pode ter dois atendimentos sobrepostos. A checagem e a gravação ficam na mesma transação
- Antecedência mínima de 60 min e agenda aberta para os próximos 60 dias
- Horários calculados no fuso da empresa (`America/Sao_Paulo`), mesmo com o servidor em UTC
- Cancelamento pelo cliente exige código **e** telefone, e respeita a antecedência mínima
- O painel conclui (só depois do horário de início) ou cancela com motivo, e mostra faturamento previsto e realizado e a ocupação do dia

## Executando

Requisitos: [.NET 8 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/Agenda.Api
```

| Endereço | O que é |
|---|---|
| `http://localhost:5000/` | Página de agendamento |
| `http://localhost:5000/admin.html` | Painel (demo: `admin` / `admin123`) |
| `http://localhost:5000/swagger` | Documentação da API |

A porta pode variar; o `dotnet run` mostra o endereço. O banco `agenda.db` é criado na primeira execução, com serviços e profissionais de exemplo.

Com Docker:

```bash
docker compose up --build   # http://localhost:8080
```

Testes:

```bash
dotnet test tests/Agenda.Tests
```

## API

| Método | Rota | Acesso |
|---|---|---|
| GET | `/api/servicos` · `/api/profissionais` | público |
| GET | `/api/horarios?profissionalId=1&servicoId=1&data=2026-12-15` | público |
| POST | `/api/agendamentos` | público |
| GET / DELETE | `/api/agendamentos/{codigo}?telefone=...` | público (código + telefone) |
| POST | `/api/auth/login` | público, limitado a 10 tentativas por minuto |
| GET | `/api/admin/agendamentos?data=...&profissionalId=...` | JWT (admin) |
| GET | `/api/admin/resumo?data=...` | JWT (admin) |
| POST | `/api/admin/agendamentos/{id}/concluir` · `/cancelar` | JWT (admin) |

Erros seguem o padrão **ProblemDetails** (RFC 7807): 400 para regra violada, 404 para não encontrado, 409 para conflito de horário.

## Estrutura

```
src/Agenda.Api/
  Dominio/      entidades e RegrasAgenda (funções puras: grade, sobreposição, validação, telefone)
  Dados/        AgendaDb (EF Core) e dados iniciais
  Seguranca/    hash de senha PBKDF2 e emissão de JWT
  Servicos/     AgendaService (casos de uso) e contratos da API
  Endpoints/    rotas públicas, de autenticação e do painel
  wwwroot/      index.html, admin.html, css/, js/
tests/Agenda.Tests/
  RegrasAgendaTests   regras de horário, telefone e senha
  ApiTests            fluxo HTTP completo com SQLite em memória e relógio fixo
```

## Decisões técnicas

- **Regras como funções puras** (`RegrasAgenda`): recebem o "agora" por parâmetro, então os testes cobrem casos de borda sem esperar o relógio.
- **`TimeProvider`** (.NET 8) injetado no serviço. Nos testes de integração o relógio fica parado em uma segunda-feira, e os testes não quebram com a data real.
- **Senhas com PBKDF2-SHA256** (100 mil iterações, salt aleatório) e comparação em tempo constante.
- **Mesma resposta para usuário inexistente e senha errada**, para não revelar quais logins existem.
- **Preço em centavos no SQLite** (conversão no EF), porque o SQLite não tem tipo decimal.
- **Front-end sem `innerHTML`**: todo texto vindo da API entra com `textContent`, o que fecha a porta para XSS.
- **Código do cliente sem 0/O e 1/I**, para não haver confusão ao digitar.

## Próximos passos

- Cadastro de serviços e profissionais pelo painel
- Folgas e horários diferentes por profissional
- Lembrete por WhatsApp ou e-mail na véspera
- Trocar SQLite por PostgreSQL ou SQL Server em produção (só muda o provider do EF)

## Licença

[MIT](LICENSE)
