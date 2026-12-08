(() => {
  const origen = document.getElementById("datosDeGraficos");
  if (!origen) return;
  const datos = JSON.parse(origen.textContent);
  const colores = ["#F59E0B", "#1E293B", "#10B981", "#EF4444", "#3B82F6", "#8B5CF6", "#14B8A6", "#64748B", "#EC4899", "#84CC16"];

  const crear = (id, type, labels, data, etiqueta, extra = {}) => {
    const lienzo = document.getElementById(id);
    if (!lienzo) return;
    try {
      new Chart(lienzo, {
        type,
        data: {
          labels,
          datasets: [{
            label: etiqueta,
            data,
            backgroundColor: type === "doughnut" ? colores : "#F59E0B",
            borderColor: type === "line" ? "#1E293B" : "#FFFFFF",
            tension: 0.25
          }]
        },
        options: { responsive: true, maintainAspectRatio: false, plugins: { legend: { display: false } }, ...extra }
      });
    } catch {
      const aviso = document.createElement("p");
      aviso.className = "alert alert-warning";
      aviso.textContent = "No se pudo mostrar el gráfico. Los datos están en la tabla de esta página.";
      lienzo.replaceWith(aviso);
    }
  };

  crear("graficoCategorias", "bar", datos.categorias, datos.montos, "Monto (Bs.)");
  crear("graficoParticipacion", "doughnut", datos.categorias, datos.montos, "Monto (Bs.)",
    { plugins: { legend: { position: "right" } } });
  crear("graficoSemanas", "line", datos.semanas, datos.montosSemanales, "Monto (Bs.)");
  crear("graficoProductos", "bar", datos.productos, datos.unidades, "Unidades", { indexAxis: "y" });
})();
