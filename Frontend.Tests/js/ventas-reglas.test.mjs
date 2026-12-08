import test from 'node:test';
import assert from 'node:assert/strict';
import {
  debeMantenerVentaBloqueada,
  resumirVentaParaConfirmar
} from '../../Frontend/wwwroot/js/ventas-reglas.mjs';

test('mantiene bloqueada la venta aceptada salvo que termine Cancelada', () => {
  assert.equal(debeMantenerVentaBloqueada('Pendiente'), true);
  assert.equal(debeMantenerVentaBloqueada('Confirmada'), true);
  assert.equal(debeMantenerVentaBloqueada('Anulada'), true);
  assert.equal(debeMantenerVentaBloqueada('Cancelada'), false);
  assert.equal(debeMantenerVentaBloqueada(' cancelada '), false);
  assert.equal(debeMantenerVentaBloqueada('Desconocido'), true);
});

test('resume la venta con el cliente, los productos y el subtotal', () => {
  const resumen = resumirVentaParaConfirmar({
    cliente: { id: 4, razonSocial: '  JUAN   PÉREZ  ' },
    lineas: [
      { productoId: 3, descripcion: 'Arroz 1 kg', cantidad: 2, precioUnitario: 9.5 },
      { productoId: 7, descripcion: 'Azúcar 1 kg', cantidad: 1, precioUnitario: 7 }
    ]
  });

  assert.equal(resumen.cliente, 'JUAN PÉREZ');
  assert.equal(resumen.productos, '2 productos (3 unidades)');
  assert.equal(resumen.subtotal, 'Bs. 26,00');
});

test('usa el singular cuando hay un solo producto y una sola unidad', () => {
  const resumen = resumirVentaParaConfirmar({
    cliente: { id: 4, razonSocial: 'Cliente genérico' },
    lineas: [{ productoId: 3, descripcion: 'Arroz 1 kg', cantidad: 1, precioUnitario: 9.5 }]
  });

  assert.equal(resumen.productos, '1 producto (1 unidad)');
  assert.equal(resumen.subtotal, 'Bs. 9,50');
});

test('avisa cuando todavía no hay cliente ni productos', () => {
  const resumen = resumirVentaParaConfirmar();

  assert.equal(resumen.cliente, 'Sin cliente seleccionado');
  assert.equal(resumen.productos, '0 productos (0 unidades)');
  assert.equal(resumen.subtotal, 'Bs. 0,00');
});

test('no cuenta unidades de líneas con cantidad no válida', () => {
  const resumen = resumirVentaParaConfirmar({
    cliente: { id: 4, razonSocial: 'JUAN PÉREZ' },
    lineas: [
      { productoId: 3, descripcion: 'Arroz 1 kg', cantidad: 2, precioUnitario: 9.5 },
      { productoId: 7, descripcion: 'Azúcar 1 kg', cantidad: 0, precioUnitario: 7 }
    ]
  });

  assert.equal(resumen.productos, '2 productos (2 unidades)');
});
