using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Agenda.Api.Seguranca;

public class OpcoesJwt
{
    public string Emissor { get; set; } = "agenda-api";
    public string Audiencia { get; set; } = "agenda-admin";

    /// <summary>Chave HMAC com pelo menos 32 caracteres. Em produção venha de variável de ambiente ou cofre.</summary>
    public string Chave { get; set; } = "";

    public int ExpiracaoMinutos { get; set; } = 120;

    public SymmetricSecurityKey ChaveDeAssinatura()
    {
        if (Encoding.UTF8.GetByteCount(Chave) < 32)
            throw new InvalidOperationException("Configure Jwt:Chave com pelo menos 32 caracteres.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Chave));
    }
}

public sealed record TokenEmitido(string Token, DateTime ExpiraEmUtc);

/// <summary>
/// Emite o JWT do painel. Usa o relógio real (não o TimeProvider da agenda) porque quem valida
/// a validade do token é o middleware JwtBearer, que também usa o relógio real.
/// </summary>
public class ServicoDeTokens(IOptions<OpcoesJwt> opcoes)
{
    public const string ClaimPapel = "role";
    public const string ClaimNome = "name";

    public TokenEmitido Emitir(string login, string papel)
    {
        var o = opcoes.Value;
        var agora = DateTime.UtcNow;
        var expira = agora.AddMinutes(o.ExpiracaoMinutos);

        var token = new JwtSecurityToken(
            issuer: o.Emissor,
            audience: o.Audiencia,
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, login),
                new Claim(ClaimNome, login),
                new Claim(ClaimPapel, papel),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
            ],
            notBefore: agora,
            expires: expira,
            signingCredentials: new SigningCredentials(o.ChaveDeAssinatura(), SecurityAlgorithms.HmacSha256));

        return new TokenEmitido(new JwtSecurityTokenHandler().WriteToken(token), expira);
    }
}
