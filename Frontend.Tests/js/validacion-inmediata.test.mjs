import test from 'node:test';
import assert from 'node:assert/strict';
import { validarCampoProducto } from '../../Frontend/wwwroot/js/productos-validacion.mjs';
import { validarAlInstante } from '../../Frontend/wwwroot/js/validacion-inmediata.mjs';
import { vigilarAviso } from '../../Frontend/wwwroot/js/avisos-temporales.mjs';

function campo(name, value = '') {
  const eventos = {};
  const clases = new Set();
  return {
    name, value, eventos, clases,
    classList: { toggle: (c, si) => (si ? clases.add(c) : clases.delete(c)) },
    addEventListener: (nombre, accion) => { eventos[nombre] = accion; },
    setAttribute() {},
    setCustomValidity() {},
    focus() {}
  };
}

test('el precio menor que el costo tiene su propio mensaje', () => {
  assert.equal(validarCampoProducto('PrecioVenta', { Costo: '10', PrecioVenta: '9.5' }),
    'El precio de venta no puede ser menor que el costo.');
  assert.equal(validarCampoProducto('PrecioVenta', { Costo: '10', PrecioVenta: '10' }), '');
  assert.equal(validarCampoProducto('MotivoCambioPrecio', { PrecioVenta: '12', MotivoCambioPrecio: '' }, 10),
    'Indique el motivo del cambio de precio de venta.');
});

test('el error aparece al salir del campo y el precio se revalida al cambiar el costo', () => {
  const costo = campo('Form.Costo', '5');
  const precio = campo('Form.PrecioVenta', '7');
  const mensajes = { 'Form.Costo': { textContent: '' }, 'Form.PrecioVenta': { textContent: '' } };
  const formulario = {
    addEventListener() {},
    querySelector: selector => mensajes[selector.match(/"(.+)"/)[1]]
  };
  validarAlInstante(formulario, [costo, precio],
    nombre => validarCampoProducto(nombre.slice(5), { Costo: costo.value, PrecioVenta: precio.value }),
    { 'Form.Costo': ['Form.PrecioVenta'] });
  assert.equal(mensajes['Form.PrecioVenta'].textContent, '');

  costo.value = '9';
  costo.eventos.input();

  assert.equal(mensajes['Form.PrecioVenta'].textContent, 'El precio de venta no puede ser menor que el costo.');
  assert.ok(precio.clases.has('is-invalid'));
  assert.equal(mensajes['Form.Costo'].textContent, '');
});

test('un aviso mostrado por la página se cierra a los 5 segundos y tiene botón para cerrarlo', () => {
  const clases = new Set(['alert', 'alert-danger']);
  const hijos = [];
  const aviso = {
    hidden: false, textContent: 'No se pudo conectar.',
    classList: { contains: c => clases.has(c), add: c => clases.add(c) },
    querySelector: () => hijos[0] ?? null,
    append: boton => hijos.push(boton)
  };
  const programados = [];
  const revisar = vigilarAviso(aviso, {
    temporizador: (accion, ms) => programados.push({ accion, ms }),
    cancelar() {},
    crearBoton: () => ({})
  });

  revisar();
  revisar();

  assert.equal(hijos.length, 1);
  assert.deepEqual(programados.map(p => p.ms), [5000]);
  programados[0].accion();
  assert.ok(clases.has('d-none'));
});
