import test from 'node:test';
import assert from 'node:assert/strict';
import { iniciarProteccionDobleEnvio, protegerDobleEnvioAnulacion } from '../../Frontend/wwwroot/js/ventas-historial.mjs';

function crearFormularioFalso() {
  const eventos = new Map();
  const atributos = new Map();
  const boton = { disabled: false };
  return {
    boton,
    eventos,
    atributos,
    querySelector: selector => selector === '[data-anular-submit]' ? boton : null,
    addEventListener: (nombre, callback) => eventos.set(nombre, callback),
    setAttribute: (nombre, valor) => atributos.set(nombre, valor)
  };
}

test('deshabilita la confirmación y bloquea un segundo envío', () => {
  const formulario = crearFormularioFalso();
  protegerDobleEnvioAnulacion(formulario);
  const enviar = formulario.eventos.get('submit');
  let enviosPrevenidos = 0;

  enviar({ preventDefault: () => enviosPrevenidos++ });
  enviar({ preventDefault: () => enviosPrevenidos++ });

  assert.equal(formulario.boton.disabled, true);
  assert.equal(formulario.atributos.get('aria-busy'), 'true');
  assert.equal(enviosPrevenidos, 1);
});

test('inicia la protección en cada formulario de anulación', () => {
  const formularios = [crearFormularioFalso(), crearFormularioFalso()];
  iniciarProteccionDobleEnvio({ querySelectorAll: () => formularios });

  for (const formulario of formularios) {
    assert.equal(formulario.eventos.has('submit'), true);
  }
});

test('el filtro de estado se envía al elegir una opción', async () => {
  const { filtrarAlElegir } = await import('../../Frontend/wwwroot/js/ventas-historial.mjs');
  let envios = 0;
  let alCambiar;
  filtrarAlElegir({ addEventListener: (_, accion) => { alCambiar = accion; }, form: { requestSubmit: () => envios++ } });
  alCambiar();
  assert.equal(envios, 1);
});

const nodo = (texto, extra = {}) => ({
  textContent: texto,
  childNodes: [texto],
  dataset: {},
  replaceChildren(...hijos) { this.textContent = hijos.join(''); this.childNodes = hijos; },
  ...extra
});

function pagina(filas, estadoFilas = 'ok') {
  const partes = {
    '[data-historial-filas]': nodo(filas, { dataset: { historialFilas: estadoFilas } }),
    '[data-historial-conteo]': nodo('1 venta'),
    '[data-historial-pie]': nodo('Página 1 de 1')
  };
  return {
    partes,
    dataset: { urlLista: '/Ventas/Historial?Estado=Pendiente&Pagina=2', urlEstado: '/Ventas/Historial?handler=EstadoVenta' },
    querySelector(selector) {
      if (selector === 'tr[data-estado="Pendiente"]') return partes['[data-historial-filas]'].textContent.includes('Pendiente') || null;
      return partes[selector] ?? null;
    }
  };
}

function modalDetalle(estado) {
  const clases = () => ({
    lista: new Set(['d-none']),
    toggle(nombre, valor) { valor ? this.lista.add(nombre) : this.lista.delete(nombre); },
    remove(nombre) { this.lista.delete(nombre); }
  });
  const partes = {
    '[data-detalle-texto-estado]': { textContent: estado },
    '[data-detalle-comprobante]': { classList: clases() },
    '[data-detalle-texto-motivo]': { textContent: '' }
  };
  const motivo = [{ classList: clases() }, { classList: clases() }];
  return {
    partes,
    motivo,
    dataset: { detalleId: '7', detalleEstado: estado },
    querySelector: selector => partes[selector],
    querySelectorAll: () => motivo
  };
}

function reloj() {
  const cola = [];
  return {
    cola,
    esperar: (accion, ms) => cola.push({ accion, ms }),
    async vuelta() { await cola.shift().accion(); }
  };
}

test('actualiza la lista cada 3 segundos y para cuando no quedan pendientes', async () => {
  const { iniciarActualizacionAutomatica } = await import('../../Frontend/wwwroot/js/ventas-historial.mjs');
  const actual = pagina('V-1 Pendiente');
  const respuestas = [pagina('V-1 Pendiente'), pagina('V-1 Confirmada')];
  const pedidos = [];
  const tiempo = reloj();

  iniciarActualizacionAutomatica(actual, {
    esperar: tiempo.esperar,
    pedir: async url => { pedidos.push(url); return { text: async () => '' }; },
    analizar: () => respuestas.shift()
  });
  assert.equal(tiempo.cola[0].ms, 3000);
  await tiempo.vuelta();
  await tiempo.vuelta();

  assert.deepEqual(pedidos, Array(2).fill('/Ventas/Historial?Estado=Pendiente&Pagina=2'));
  assert.equal(actual.partes['[data-historial-filas]'].textContent, 'V-1 Confirmada');
  assert.equal(tiempo.cola.length, 0);
});

test('sin ventas pendientes no consulta nada', async () => {
  const { iniciarActualizacionAutomatica } = await import('../../Frontend/wwwroot/js/ventas-historial.mjs');
  const tiempo = reloj();
  iniciarActualizacionAutomatica(pagina('V-1 Confirmada'), { esperar: tiempo.esperar });
  assert.equal(tiempo.cola.length, 0);
});

test('un fallo de conexión se reintenta y un error del servidor conserva las filas', async () => {
  const { iniciarActualizacionAutomatica } = await import('../../Frontend/wwwroot/js/ventas-historial.mjs');
  const actual = pagina('V-1 Pendiente');
  const tiempo = reloj();
  let intentos = 0;

  iniciarActualizacionAutomatica(actual, {
    esperar: tiempo.esperar,
    pedir: async () => {
      if (++intentos === 1) throw new Error('sin conexión');
      return { text: async () => '' };
    },
    analizar: () => pagina('No se pudo cargar', 'error')
  });
  await tiempo.vuelta();
  await tiempo.vuelta();

  assert.equal(actual.partes['[data-historial-filas]'].textContent, 'V-1 Pendiente');
  assert.equal(tiempo.cola.length, 1);
});

test('el detalle abierto cambia de estado solo y muestra el comprobante al confirmarse', async () => {
  const { iniciarActualizacionAutomatica } = await import('../../Frontend/wwwroot/js/ventas-historial.mjs');
  const actual = pagina('');
  const detalle = modalDetalle('Pendiente');
  actual.partes['[data-detalle-estado]'] = detalle;
  const tiempo = reloj();
  const pedidos = [];

  iniciarActualizacionAutomatica(actual, {
    esperar: tiempo.esperar,
    pedir: async url => { pedidos.push(url); return { json: async () => ({ ok: true, estado: 'Confirmada' }) }; }
  });
  await tiempo.vuelta();

  assert.deepEqual(pedidos, ['/Ventas/Historial?handler=EstadoVenta&id=7']);
  assert.equal(detalle.partes['[data-detalle-texto-estado]'].textContent, 'Confirmada');
  assert.equal(detalle.partes['[data-detalle-comprobante]'].classList.lista.has('d-none'), false);
  assert.equal(tiempo.cola.length, 0);
});

test('el detalle cancelado muestra el motivo', async () => {
  const { aplicarEstadoDetalle } = await import('../../Frontend/wwwroot/js/ventas-historial.mjs');
  const detalle = modalDetalle('Pendiente');

  aplicarEstadoDetalle(detalle, { estado: 'Cancelada', motivo: 'Stock insuficiente de «Leche»: quedan 0.' });

  assert.match(detalle.partes['[data-detalle-texto-motivo]'].textContent, /Leche/);
  assert.equal(detalle.motivo.every(parte => !parte.classList.lista.has('d-none')), true);
  assert.equal(detalle.partes['[data-detalle-comprobante]'].classList.lista.has('d-none'), true);
});
