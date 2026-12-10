import { chamar, moeda, hora, dataIso, dataPorExtenso, el } from './api.js';

const estado = { servico: null, profissional: null, horario: null };
const $ = (id) => document.getElementById(id);

function mostrarMensagem(alvo, texto, tipo) {
  alvo.replaceChildren(texto ? el('div', { class: `mensagem ${tipo}` }, texto) : '');
}

function botaoOpcao(titulo, detalhe, selecionado, aoClicar) {
  return el('button', { type: 'button', class: 'opcao', 'aria-pressed': String(selecionado), onclick: aoClicar },
    el('strong', {}, titulo), detalhe ? el('small', {}, detalhe) : null);
}

function marcar(container, botao) {
  for (const b of container.querySelectorAll('.opcao')) b.setAttribute('aria-pressed', String(b === botao));
}

async function carregarCatalogo() {
  try {
    const [servicos, profissionais] = await Promise.all([chamar('/api/servicos'), chamar('/api/profissionais')]);

    $('servicos').replaceChildren(...servicos.map((s) => {
      const b = botaoOpcao(s.nome, `${s.duracaoMinutos} min · ${moeda(s.preco)}`, false, () => {
        estado.servico = s;
        marcar($('servicos'), b);
        carregarHorarios();
      });
      return b;
    }));

    $('profissionais').replaceChildren(...profissionais.map((p) => {
      const b = botaoOpcao(p.nome, p.especialidade, false, () => {
        estado.profissional = p;
        marcar($('profissionais'), b);
        carregarHorarios();
      });
      return b;
    }));
  } catch (erro) {
    mostrarMensagem($('mensagem'), `Não foi possível carregar os serviços: ${erro.message}`, 'erro');
  }
}

async function carregarHorarios() {
  estado.horario = null;
  atualizarResumo();
  const data = $('data').value;
  $('dia-extenso').textContent = data ? dataPorExtenso(data) : '';

  if (!estado.servico || !estado.profissional || !data) {
    $('horarios').replaceChildren(el('p', { class: 'vazio' }, 'Escolha o serviço e o profissional para ver os horários.'));
    return;
  }

  $('horarios').replaceChildren(el('p', { class: 'vazio' }, 'Carregando horários…'));
  try {
    const params = new URLSearchParams({ profissionalId: estado.profissional.id, servicoId: estado.servico.id, data });
    const r = await chamar(`/api/horarios?${params}`);

    if (r.horarios.length === 0) {
      $('horarios').replaceChildren(el('p', { class: 'vazio' }, 'Nenhum horário livre nesta data. Tente outro dia ou profissional.'));
      return;
    }

    $('horarios').replaceChildren(...r.horarios.map((h) => {
      const b = botaoOpcao(h, null, false, () => {
        estado.horario = `${data}T${h}:00`;
        marcar($('horarios'), b);
        atualizarResumo();
      });
      return b;
    }));
  } catch (erro) {
    $('horarios').replaceChildren(el('div', { class: 'mensagem erro' }, erro.message));
  }
}

function atualizarResumo() {
  const pronto = estado.servico && estado.profissional && estado.horario;
  $('confirmar').disabled = !pronto;
  $('resumo').replaceChildren(pronto
    ? `${estado.servico.nome} com ${estado.profissional.nome}, ${dataPorExtenso(estado.horario)} às ${hora(estado.horario)} · ${moeda(estado.servico.preco)}`
    : 'Selecione serviço, profissional e horário.');
}

async function confirmar(evento) {
  evento.preventDefault();
  const botao = $('confirmar');
  botao.disabled = true;
  mostrarMensagem($('mensagem'), '', '');

  try {
    const ag = await chamar('/api/agendamentos', {
      metodo: 'POST',
      corpo: {
        profissionalId: estado.profissional.id,
        servicoId: estado.servico.id,
        inicio: estado.horario,
        clienteNome: $('nome').value,
        clienteTelefone: $('telefone').value,
      },
    });

    $('mensagem').replaceChildren(el('div', { class: 'mensagem sucesso' },
      el('p', {}, `Pronto, ${ag.clienteNome.split(' ')[0]}! ${ag.servico} com ${ag.profissional} em ${dataPorExtenso(ag.inicio)} às ${hora(ag.inicio)}.`),
      el('p', {}, 'Guarde seu código para consultar ou cancelar:'),
      el('p', { class: 'codigo' }, ag.codigo)));
    $('form-agendamento').reset();
    await carregarHorarios();
  } catch (erro) {
    mostrarMensagem($('mensagem'), erro.message, 'erro');
    if (erro.status === 409) await carregarHorarios();
    else atualizarResumo();
  }
}

async function consultar(evento) {
  evento.preventDefault();
  const alvo = $('resultado-consulta');
  const codigo = $('codigo').value.trim();
  const telefone = $('telefone-consulta').value;
  const caminho = `/api/agendamentos/${encodeURIComponent(codigo)}?telefone=${encodeURIComponent(telefone)}`;

  try {
    const ag = await chamar(caminho);
    const podeCancelar = ag.status === 'Agendado';
    alvo.replaceChildren(el('div', { class: 'mensagem sucesso' },
      el('p', {}, `${ag.servico} com ${ag.profissional} em ${dataPorExtenso(ag.inicio)} às ${hora(ag.inicio)}.`),
      el('p', {}, el('span', { class: `selo ${ag.status}` }, ag.status), ag.motivoCancelamento ? ` ${ag.motivoCancelamento}` : ''),
      podeCancelar ? el('button', {
        type: 'button', class: 'botao perigo pequeno',
        onclick: async () => {
          if (!confirm('Cancelar este agendamento?')) return;
          try {
            await chamar(caminho, { metodo: 'DELETE' });
            mostrarMensagem(alvo, 'Agendamento cancelado. O horário foi liberado.', 'sucesso');
            carregarHorarios();
          } catch (erro) {
            mostrarMensagem(alvo, erro.message, 'erro');
          }
        },
      }, 'Cancelar agendamento') : null));
  } catch (erro) {
    mostrarMensagem(alvo, erro.message, 'erro');
  }
}

$('data').min = dataIso();
$('data').value = dataIso();
$('data').addEventListener('change', carregarHorarios);
$('form-agendamento').addEventListener('submit', confirmar);
$('form-consulta').addEventListener('submit', consultar);

await carregarCatalogo();
carregarHorarios();
