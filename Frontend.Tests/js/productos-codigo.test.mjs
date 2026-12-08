import test from 'node:test';
import assert from 'node:assert/strict';
import { vistaPreviaDeCodigo, tieneLetras } from '../../Frontend/wwwroot/js/productos-codigo.mjs';

function preparar({ nombre = '', pedir } = {}) {
  const pedidos = [];
  const esperas = new Map();
  let serie = 0;
  let alEscribir;
  const origen = { value: nombre, addEventListener: (_, accion) => { alEscribir = accion; } };
  const destino = { value: '', dataset: { codePreviewUrl: '/Productos?handler=CodigoSugerido' } };
  vistaPreviaDeCodigo(destino, origen, {
    pedir: pedir ?? (async url => { pedidos.push(url); return { ok: true, json: async () => ({ codigo: 'PLA-001' }) }; }),
    esperar: (accion, ms) => { esperas.set(++serie, { accion, ms }); return serie; },
    cancelarEspera: id => esperas.delete(id)
  });
  return {
    destino, pedidos, esperas,
    escribir(texto) { origen.value = texto; alEscribir(); },
    async vencer() {
      const pendientes = [...esperas.values()];
      esperas.clear();
      for (const { accion } of pendientes) await accion();
    }
  };
}

test('consulta una sola vez, 300 ms después de dejar de escribir', async () => {
  const campo = preparar();

  campo.escribir('Plá');
  campo.escribir('Plátano');
  assert.equal(campo.esperas.size, 1);
  assert.equal([...campo.esperas.values()][0].ms, 300);
  await campo.vencer();

  assert.deepEqual(campo.pedidos, ['/Productos?handler=CodigoSugerido&nombre=Pl%C3%A1tano']);
  assert.equal(campo.destino.value, 'PLA-001');
});

test('sin letras vacía el campo y no consulta', async () => {
  const campo = preparar();
  campo.escribir('Plátano');
  await campo.vencer();

  campo.escribir(' 123 % ');

  assert.equal(campo.destino.value, '');
  assert.equal(campo.esperas.size, 0);
  assert.equal(campo.pedidos.length, 1);
  assert.equal(tieneLetras('ñ'), true);
});

test('descarta la respuesta de un nombre que ya cambió', async () => {
  let liberar;
  const campo = preparar({ pedir: () => new Promise(resolver => { liberar = resolver; }) });
  campo.escribir('Plátano');
  const enCurso = campo.vencer();

  campo.escribir('');
  liberar({ ok: true, json: async () => ({ codigo: 'PLA-001' }) });
  await enCurso;

  assert.equal(campo.destino.value, '');
});

test('si el formulario ya trae nombre lo consulta al abrir y tolera un fallo', async () => {
  const campo = preparar({ nombre: 'Arroz', pedir: async () => { throw new Error('sin conexión'); } });

  assert.equal(campo.esperas.size, 1);
  await campo.vencer();

  assert.equal(campo.destino.value, '');
});
