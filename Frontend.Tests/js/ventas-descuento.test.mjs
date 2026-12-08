import test from 'node:test';
import assert from 'node:assert/strict';
import { crearEstimadorDeDescuento, textosDeDescuento } from '../../Frontend/wwwroot/js/ventas-descuento.mjs';

function preparar(consultar) {
  const esperas = [];
  const vistos = [];
  const estimador = crearEstimadorDeDescuento({
    consultar,
    mostrar: estado => vistos.push(estado),
    esperar: (accion, ms) => esperas.push({ accion, ms }),
    cancelarEspera: () => {}
  });
  return { estimador, esperas, vistos };
}

test('consulta a Ventas tras una espera y muestra su respuesta', async () => {
  const pedidos = [];
  const respuesta = { etiqueta: 'Descuento por compra de Bs. 200 o más (3 %): − Bs. 7,50', total: 242.5, pista: null };
  const { estimador, esperas } = preparar(async subtotal => { pedidos.push(subtotal); return respuesta; });

  estimador.actualizar(250);
  assert.equal(estimador.estado.pendiente, true);
  assert.equal(esperas[0].ms, 300);
  await esperas[0].accion();
  estimador.actualizar(250);

  assert.deepEqual(pedidos, [250]);
  assert.equal(esperas.length, 1);
  assert.deepEqual(textosDeDescuento(estimador.estado, String),
    { etiqueta: respuesta.etiqueta, pista: '', total: '242.5' });
});

test('descarta la respuesta de un subtotal que ya cambió', async () => {
  let liberar;
  const { estimador, esperas } = preparar(subtotal => subtotal === 100
    ? new Promise(resolver => { liberar = resolver; })
    : Promise.resolve({ etiqueta: 'actual', total: subtotal, pista: 'Agregue más' }));

  estimador.actualizar(100);
  const primera = esperas[0].accion();
  estimador.actualizar(480);
  await esperas[1].accion();
  liberar({ etiqueta: 'antigua', total: 100 });
  await primera;

  assert.equal(estimador.estado.descuento.etiqueta, 'actual');
});

test('si Ventas no responde lo dice y no inventa un total', async () => {
  const { estimador, esperas } = preparar(async () => { throw new Error('sin conexión'); });

  estimador.actualizar(600);
  await esperas[0].accion();

  assert.deepEqual(textosDeDescuento(estimador.estado, String),
    { etiqueta: 'No se pudo calcular el descuento; se aplicará al registrar.', pista: '', total: '—' });
});
