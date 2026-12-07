import test from 'node:test';
import assert from 'node:assert/strict';
import { debeMantenerVentaBloqueada } from '../../Frontend/wwwroot/js/ventas-reglas.mjs';

test('mantiene bloqueada la venta aceptada salvo que termine Cancelada', () => {
  assert.equal(debeMantenerVentaBloqueada('Pendiente'), true);
  assert.equal(debeMantenerVentaBloqueada('Confirmada'), true);
  assert.equal(debeMantenerVentaBloqueada('Anulada'), true);
  assert.equal(debeMantenerVentaBloqueada('Cancelada'), false);
  assert.equal(debeMantenerVentaBloqueada(' cancelada '), false);
  assert.equal(debeMantenerVentaBloqueada('Desconocido'), true);
});
