import { chamar, moeda, hora, dataIso, el } from './api.js';

const $ = (id) => document.getElementById(id);
const CHAVE_TOKEN = 'agenda.token';

// sessionStorage: o token some ao fechar a aba. Em ambiente que bloqueia storage, fica só em memória.
let token = null;
try { token = sessionStorage.getItem(CHAVE_TOKEN); } catch { /* sem storage */ }

function guardarToken(valor) {
  token = valor;
  try {
    if (valor) sessionStorage.setItem(CHAVE_TOKEN, valor);
    else sessionStorage.removeItem(CHAVE_TOKEN);
  } catch { /* sem storage */ }
}

function mostrarTela() {
  $('tela-login').hidden = Boolean(token);
  $('tela-painel').hidden = !token;
  if (token) carregar();
}

async function api(caminho, opcoes = {}) {
  try {
    return await chamar(caminho, { ...opcoes, token });
  } catch (erro) {
    if (erro.status === 401) {
      guardarToken(null);
      mostrarTela();
    }
    throw erro;
  }
}

async function entrar(evento) {
  evento.preventDefault();
  $('erro-login').replaceChildren();
  try {
    const r = await chamar('/api/auth/login', {
      metodo: 'POST',
      corpo: { login: $('login').value, senha: $('senha').value },
    });
    guardarToken(r.token);
    $('senha').value = '';
    await carregarProfissionais();
    mostrarTela();
  } catch (erro) {
    $('erro-login').replaceChildren(el('div', { class: 'mensagem erro' }, erro.message));
  }
}

async function carregarProfissionais() {
  const lista = await chamar('/api/profissionais');
  $('filtro-profissional').replaceChildren(
    el('option', { value: '' }, 'Todos'),
    ...lista.map((p) => el('option', { value: p.id }, p.nome)));
}

function indicador(titulo, valor) {
  return el('div', { class: 'indicador' }, el('span', {}, titulo), el('strong', {}, valor));
}

async function carregar() {
  const data = $('data').value;
  const profissional = $('filtro-profissional').value;
  const params = new URLSearchParams({ data });
  if (profissional) params.set('profissionalId', profissional);

  try {
    const [agendamentos, resumo] = await Promise.all([
      api(`/api/admin/agendamentos?${params}`),
      api(`/api/admin/resumo?data=${data}`),
    ]);

    $('indicadores').replaceChildren(
      indicador('Agendados', resumo.agendados),
      indicador('Concluídos', resumo.concluidos),
      indicador('Cancelados', resumo.cancelados),
      indicador('Previsto', moeda(resumo.faturamentoPrevisto)),
      indicador('Realizado', moeda(resumo.faturamentoRealizado)),
      indicador('Ocupação', `${resumo.ocupacaoPercentual.toLocaleString('pt-BR')}%`));

    if (agendamentos.length === 0) {
      $('linhas').replaceChildren(el('tr', {}, el('td', { colspan: 8, class: 'vazio' }, 'Nenhum agendamento nesta data.')));
      return;
    }

    $('linhas').replaceChildren(...agendamentos.map(linha));
  } catch (erro) {
    $('mensagem').replaceChildren(el('div', { class: 'mensagem erro' }, erro.message));
  }
}

function linha(a) {
  const acoes = a.status === 'Agendado'
    ? [
        el('button', { type: 'button', class: 'botao secundario pequeno', onclick: () => acao(a, 'concluir') }, 'Concluir'),
        ' ',
        el('button', { type: 'button', class: 'botao perigo pequeno', onclick: () => acao(a, 'cancelar') }, 'Cancelar'),
      ]
    : [a.motivoCancelamento ?? ''];

  return el('tr', {},
    el('td', {}, `${hora(a.inicio)}–${hora(a.fim)}`),
    el('td', {}, a.clienteNome, el('br'), el('small', { class: 'vazio' }, a.codigo)),
    el('td', {}, formatarTelefone(a.clienteTelefone)),
    el('td', {}, a.servico),
    el('td', {}, a.profissional),
    el('td', { class: 'num' }, moeda(a.preco)),
    el('td', {}, el('span', { class: `selo ${a.status}` }, a.status)),
    el('td', {}, ...acoes));
}

async function acao(agendamento, tipo) {
  $('mensagem').replaceChildren();
  let corpo;
  if (tipo === 'cancelar') {
    const motivo = prompt(`Motivo do cancelamento de ${agendamento.clienteNome}:`, '');
    if (motivo === null) return;
    corpo = { motivo };
  }

  try {
    await api(`/api/admin/agendamentos/${agendamento.id}/${tipo}`, { metodo: 'POST', corpo });
    await carregar();
  } catch (erro) {
    $('mensagem').replaceChildren(el('div', { class: 'mensagem erro' }, erro.message));
  }
}

function formatarTelefone(t) {
  return t.length === 11
    ? `(${t.slice(0, 2)}) ${t.slice(2, 7)}-${t.slice(7)}`
    : `(${t.slice(0, 2)}) ${t.slice(2, 6)}-${t.slice(6)}`;
}

$('data').value = dataIso();
$('data').addEventListener('change', carregar);
$('filtro-profissional').addEventListener('change', carregar);
$('form-login').addEventListener('submit', entrar);
$('sair').addEventListener('click', () => { guardarToken(null); mostrarTela(); });

if (token) await carregarProfissionais().catch(() => {});
mostrarTela();
