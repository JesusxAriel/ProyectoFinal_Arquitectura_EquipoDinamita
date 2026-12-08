-- Catálogos locales. No modifica los nombres de los existentes.
INSERT INTO categoria(nombre) VALUES ('Alimentos'), ('Bebidas'), ('Limpieza') ON CONFLICT(nombre) DO NOTHING;
INSERT INTO empaque(nombre) VALUES ('Unidad'), ('Caja'), ('Bolsa') ON CONFLICT(nombre) DO NOTHING;

-- Productos optativos de desarrollo: configurar un proveedor real y activo mediante
-- la opción de conexión PostgreSQL -c puntomarket.seed_proveedor_id=<id-real>.
-- Sin ese valor no se inventa una referencia externa ni se insertan productos.
-- Solo INSERT: el conflicto de código nunca repone stock ni altera datos previos.
WITH configuracion AS (
 SELECT NULLIF(current_setting('puntomarket.seed_proveedor_id', true), '') AS proveedor_id
), ejemplos(codigo,nombre,costo,precio_venta,categoria,empaque) AS (
 VALUES ('DEV-ARROZ-1KG','Arroz de desarrollo 1 kg',10.00,15.00,'Alimentos','Bolsa'),
        ('DEV-AGUA-1L','Agua de desarrollo 1 l',4.00,6.00,'Bebidas','Unidad'),
        ('DEV-DETERGENTE','Detergente de desarrollo',12.00,18.00,'Limpieza','Unidad')
)
INSERT INTO producto(codigo,nombre,costo,precio_venta,categoria_id,empaque_id,proveedor_id,id_usuario_creacion,stock)
SELECT ej.codigo,ej.nombre,ej.costo,ej.precio_venta,c.id,e.id,conf.proveedor_id,'seed-desarrollo',50
FROM ejemplos ej
JOIN categoria c ON c.nombre=ej.categoria
JOIN empaque e ON e.nombre=ej.empaque
CROSS JOIN configuracion conf
WHERE conf.proveedor_id IS NOT NULL
ON CONFLICT(codigo) DO NOTHING;
