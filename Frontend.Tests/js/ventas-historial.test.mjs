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
