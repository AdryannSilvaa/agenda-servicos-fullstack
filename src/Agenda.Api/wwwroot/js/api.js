// Cliente HTTP pequeno: JSON, token opcional e mensagens de erro vindas do ProblemDetails.

export class ErroApi extends Error {
  constructor(status, mensagem) {
    super(mensagem);
    this.status = status;
  }
}

export async function chamar(caminho, { metodo = 'GET', corpo, token } = {}) {
  const headers = { Accept: 'application/json' };
  if (corpo !== undefined) headers['Content-Type'] = 'application/json';
  if (token) headers.Authorization = `Bearer ${token}`;

  const resposta = await fetch(caminho, {
    method: metodo,
    headers,
    body: corpo === undefined ? undefined : JSON.stringify(corpo),
  });

  const texto = await resposta.text();
  const dados = texto ? JSON.parse(texto) : null;

  if (!resposta.ok) {
    const mensagem = dados?.detail || dados?.title || mensagemPadrao(resposta.status);
    throw new ErroApi(resposta.status, mensagem);
  }
  return dados;
}

function mensagemPadrao(status) {
  if (status === 401) return 'Sessão expirada. Entre novamente.';
  if (status === 429) return 'Muitas tentativas. Aguarde um minuto.';
  return `Erro ${status} ao falar com o servidor.`;
}

export const moeda = (valor) =>
  Number(valor).toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });

export const hora = (iso) => iso.slice(11, 16);

/** Data local no formato yyyy-MM-dd (toISOString usaria UTC e poderia trocar o dia). */
export function dataIso(data = new Date()) {
  const p = (n) => String(n).padStart(2, '0');
  return `${data.getFullYear()}-${p(data.getMonth() + 1)}-${p(data.getDate())}`;
}

export function dataPorExtenso(iso) {
  const [a, m, d] = iso.slice(0, 10).split('-').map(Number);
  return new Date(a, m - 1, d).toLocaleDateString('pt-BR', { weekday: 'long', day: '2-digit', month: 'long' });
}

/** Cria elementos sem innerHTML, para nunca interpretar texto vindo do servidor como HTML. */
export function el(tag, props = {}, ...filhos) {
  const elemento = document.createElement(tag);
  for (const [chave, valor] of Object.entries(props)) {
    if (chave.startsWith('on')) elemento.addEventListener(chave.slice(2), valor);
    else if (chave === 'class') elemento.className = valor;
    else if (valor !== undefined && valor !== null && valor !== false) elemento.setAttribute(chave, valor);
  }
  for (const filho of filhos.flat()) {
    if (filho !== null && filho !== undefined && filho !== false)
      elemento.append(filho instanceof Node ? filho : String(filho));
  }
  return elemento;
}
