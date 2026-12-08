import test from 'node:test';
import assert from 'node:assert/strict';
import { debeMantenerVentaBloqueada, describirItems, estimarTotales, mensajeStockInsuficiente, superaStock, validarVentaAntesDeEnviar } from '../../Frontend/wwwroot/js/ventas-reglas.mjs';

test('mantiene bloqueada la venta aceptada salvo que termine Cancelada', () => {
  assert.equal(debeMantenerVentaBloqueada('Pendiente'), true);
  assert.equal(debeMantenerVentaBloqueada('Confirmada'), true);
  assert.equal(debeMantenerVentaBloqueada('Anulada'), true);
  assert.equal(debeMantenerVentaBloqueada('Cancelada'), false);
  assert.equal(debeMantenerVentaBloqueada(' cancelada '), false);
  assert.equal(debeMantenerVentaBloqueada('Desconocido'), true);
});

const lineas = [
  { cantidad: 2, precioUnitario: 10 },
  { cantidad: 1, precioUnitario: 0.1 }
];

test('estima descuento del 5 % para un cliente registrado, redondeando como Ventas', () => {
  assert.deepEqual(estimarTotales(lineas, { esGenerico: false }),
    { productos: 2, unidades: 3, subtotal: 20.1, descuento: 1.01, total: 19.09 });
});

test('no aplica descuento al cliente genérico ni cuando no hay cliente', () => {
  assert.equal(estimarTotales(lineas, { esGenerico: true }).descuento, 0);
  assert.equal(estimarTotales(lineas, null).total, 20.1);
});

test('describe la cantidad de ítems en singular y plural', () => {
  assert.equal(describirItems({ productos: 1, unidades: 1 }), '1 unidad en 1 producto');
  assert.equal(describirItems({ productos: 2, unidades: 5 }), '5 unidades en 2 productos');
});

test('limita la cantidad al stock disponible', () => {
  assert.equal(superaStock(3, 3), false);
  assert.equal(superaStock(4, 3), true);
  assert.equal(superaStock(4, undefined), false);
  assert.equal(mensajeStockInsuficiente('Arroz', 0), '"Arroz" está agotado.');
  assert.equal(mensajeStockInsuficiente('Arroz', 1), 'De "Arroz" solo hay 1 unidad disponible.');
});

test('no deja registrar una línea con más unidades que el stock', () => {
  const linea = { productoId: 1, descripcion: 'Arroz', cantidad: 3, precioUnitario: 5, stock: 2 };
  assert.equal(validarVentaAntesDeEnviar({ cliente: { id: 1 }, lineas: [linea] }),
    'De "Arroz" solo hay 2 unidades disponibles.');
});
