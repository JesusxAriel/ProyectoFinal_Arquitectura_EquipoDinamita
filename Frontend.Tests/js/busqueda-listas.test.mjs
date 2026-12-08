import test from 'node:test';
import assert from 'node:assert/strict';
import { convieneBuscar } from '../../Frontend/wwwroot/js/proveedores-busqueda.mjs';
import { iniciarBusquedaUsuarios } from '../../Frontend/wwwroot/js/usuarios-busqueda.mjs';

test('busca desde dos caracteres o al borrar todo', () => {
  assert.equal(convieneBuscar(''), true);
  assert.equal(convieneBuscar('   '), true);
  assert.equal(convieneBuscar('a'), false);
  assert.equal(convieneBuscar(' a '), false);
  assert.equal(convieneBuscar('ab'), true);
});

test('el listado de usuarios se filtra sin botón, sin tildes y tras 300 ms', () => {
  let alEscribir;
  const input = { value: '', addEventListener: (_, callback) => { alEscribir = callback; } };
  const filas = ['María Pérez maria@x.com mperez Cajero', 'Juan Rojas juan@x.com jrojas Administrador']
    .map(texto => ({ hidden: false, dataset: { usuarioBuscable: texto } }));
  const contador = { textContent: '' };
  const vacio = { hidden: true };
  const esperas = [];
  iniciarBusquedaUsuarios({
    doc: {
      querySelector: s => s === '[data-usuarios-search]' ? input
        : s === '[data-usuarios-contador]' ? contador : vacio,
      querySelectorAll: () => filas
    },
    esperar: (accion, ms) => esperas.push({ accion, ms }),
    cancelarEspera: () => {}
  });
  const escribir = valor => { input.value = valor; alEscribir(); };

  escribir('p');
  assert.equal(esperas.length, 0);

  escribir('perez');
  assert.equal(esperas[0].ms, 300);
  esperas[0].accion();
  assert.deepEqual(filas.map(f => f.hidden), [false, true]);
  assert.equal(contador.textContent, '1 usuario');

  escribir('zz');
  esperas[1].accion();
  assert.equal(vacio.hidden, false);

  escribir('');
  esperas[2].accion();
  assert.deepEqual(filas.map(f => f.hidden), [false, false]);
  assert.equal(contador.textContent, '2 usuarios');
});
