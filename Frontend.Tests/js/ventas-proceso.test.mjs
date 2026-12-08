import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { seguirVenta, motivoLegible, vistaDelProceso } from '../../Frontend/wwwroot/js/ventas-proceso.mjs';

function reloj() {
  let ahora = 0;
  let serie = 0;
  const tareas = new Map();
  return {
    esperar(accion, ms) {
      tareas.set(++serie, { accion, en: ahora + ms });
      return serie;
    },
    cancelarEspera: id => tareas.delete(id),
    async avanzar(ms) {
      const fin = ahora + ms;
      for (;;) {
        const proxima = [...tareas].filter(([, t]) => t.en <= fin).sort((a, b) => a[1].en - b[1].en)[0];
        if (!proxima) break;
        tareas.delete(proxima[0]);
        ahora = proxima[1].en;
        await proxima[1].accion();
      }
      ahora = fin;
    },
    get pendientes() { return tareas.size; }
  };
}

function seguir(consultar) {
  const tiempo = reloj();
  const resultados = [];
  seguirVenta({ consultar, alTerminar: r => resultados.push(r), esperar: tiempo.esperar, cancelarEspera: tiempo.cancelarEspera });
  return { tiempo, resultados };
}

test('consulta cada segundo hasta que la venta se confirma', async () => {
  let consultas = 0;
  const { tiempo, resultados } = seguir(async () => ({ venta: { estado: ++consultas < 3 ? 'Pendiente' : 'Confirmada' } }));

  await tiempo.avanzar(999);
  assert.equal(consultas, 0);
  await tiempo.avanzar(5000);

  assert.equal(consultas, 3);
  assert.deepEqual(resultados.map(r => r.estado), ['Confirmada']);
  assert.equal(tiempo.pendientes, 0);
});

test('a los 30 segundos sin cambio deja de consultar y avisa que sigue en proceso', async () => {
  let consultas = 0;
  const { tiempo, resultados } = seguir(async () => {
    consultas++;
    if (consultas % 2) throw new Error('sin conexión');
    return { venta: { estado: 'Pendiente' } };
  });

  await tiempo.avanzar(60000);

  assert.ok(consultas >= 29 && consultas <= 30);
  assert.deepEqual(resultados, [{ estado: 'EnProceso' }]);
  assert.equal(tiempo.pendientes, 0);
});

test('una sesión sin permiso termina el seguimiento con su mensaje', async () => {
  const { tiempo, resultados } = seguir(async () => ({ sinPermiso: 'Su sesión venció.' }));

  await tiempo.avanzar(1000);

  assert.equal(resultados[0].estado, 'SinConsulta');
  assert.match(vistaDelProceso(resultados[0], { numero: 'V-7' }).mensaje, /^Su sesión venció\. La venta sigue en proceso/);
});

test('la venta confirmada muestra número, total, comprobante y nueva venta', () => {
  const vista = vistaDelProceso({ estado: 'Confirmada', venta: { total: 12.5, urlComprobante: '/c/7' } },
    { numero: 'V-7', formatear: monto => `Bs. ${monto.toFixed(2)}` });

  assert.equal(vista.titulo, 'Venta confirmada');
  assert.equal(vista.mensaje, 'Número: V-7. Total: Bs. 12.50.');
  assert.equal(vista.comprobante, '/c/7');
  assert.equal(vista.nueva, true);
  assert.equal(vista.reintentar, false);
});

test('la venta cancelada muestra en rojo el motivo con el nombre del producto', () => {
  const lineas = [{ productoId: 4, descripcion: 'Leche entera' }];
  const vista = vistaDelProceso({ estado: 'Cancelada', venta: { motivoAnulacion: 'Stock insuficiente de «Leche entera»: quedan 2.' } }, { lineas });

  assert.equal(vista.tono, 'danger');
  assert.equal(vista.reintentar, true);
  assert.equal(vista.nueva, false);
  assert.match(vista.mensaje, /Leche entera/);
  assert.equal(motivoLegible('El producto 4 no existe.', lineas), 'El producto «Leche entera» no existe.');
  assert.equal(motivoLegible(null), 'No se indicó el motivo.');
});

test('sin cambio de estado ofrece el historial', () => {
  const vista = vistaDelProceso({ estado: 'EnProceso' }, { numero: 'V-7' });

  assert.equal(vista.mensaje, 'La venta sigue en proceso. Puede revisarla en el historial.');
  assert.equal(vista.historial, true);
  assert.equal(vista.comprobante, '');
});

test('la pantalla usa un modal centrado que no se puede cerrar mientras procesa', () => {
  const pagina = readFileSync(new URL('../../Frontend/Pages/Ventas/Nueva.cshtml', import.meta.url), 'utf8');
  const modal = pagina.slice(pagina.indexOf('id="procesoVentaModal"'), pagina.indexOf('id="clienteRapidoModal"'));

  assert.match(modal, /data-bs-backdrop="static" data-bs-keyboard="false"/);
  assert.match(modal, /modal-dialog-centered/);
  assert.match(modal, /spinner-border/);
  assert.match(modal, /target="_blank"[^>]*data-proceso-comprobante/);
  assert.match(modal, /asp-page="\/Ventas\/Historial"/);
  assert.doesNotMatch(pagina, /data-venta-estado/);
});
