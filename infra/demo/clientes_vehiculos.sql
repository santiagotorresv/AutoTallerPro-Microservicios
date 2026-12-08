-- Datos de ejemplo de Clientes/Vehículos para demostraciones.
-- Se puede repetir: los índices únicos de documento y placa evitan duplicados.
BEGIN;
-- Las personas guardan nombres y apellidos por separado; la empresa (NIT) solo su razón social.
INSERT INTO clientes (id, documento, nombre, nombres, primerapellido, segundoapellido, telefono, correo, activo, fecharegistro, fechaactualizacion, usuarioregistro, usuarioactualizacion) VALUES
 (gen_random_uuid(), '4812736', 'María Quispe Mamani', 'María', 'Quispe', 'Mamani', '71234567', 'maria.quispe@demo.test', true, now(), now(), 'datos-demo', 'datos-demo'),
 (gen_random_uuid(), '1020304025', 'Transportes Illimani S.R.L.', NULL, NULL, NULL, '62445566', 'contacto@demo.test', true, now(), now(), 'datos-demo', 'datos-demo'),
 (gen_random_uuid(), '6234519-1A', 'Carlos Rojas Vargas', 'Carlos', 'Rojas', 'Vargas', '76543210', NULL, true, now(), now(), 'datos-demo', 'datos-demo')
ON CONFLICT DO NOTHING;

-- Completa los apellidos de los ejemplos cargados antes con el nombre completo, sin tocar clientes reales.
UPDATE clientes c SET nombres = v.nombres, primerapellido = v.primer, segundoapellido = v.segundo
FROM (VALUES
 ('4812736', 'María Quispe Mamani', 'María', 'Quispe', 'Mamani'),
 ('6234519-1A', 'Carlos Rojas Vargas', 'Carlos', 'Rojas', 'Vargas')
) AS v(documento, nombre, nombres, primer, segundo)
WHERE upper(c.documento) = v.documento AND c.nombre = v.nombre AND c.usuarioregistro = 'datos-demo'
  AND c.nombres IS NULL AND c.primerapellido IS NULL AND c.segundoapellido IS NULL;

INSERT INTO vehiculos (id, clienteid, placa, esplacaextranjera, marca, modelo, anio, color, activo, fecharegistro, fechaactualizacion, usuarioregistro, usuarioactualizacion)
SELECT gen_random_uuid(), c.id, v.placa, v.extranjera, v.marca, v.modelo, v.anio, v.color, true, now(), now(), 'datos-demo', 'datos-demo'
FROM (VALUES
 ('4812736', '2345ABC', false, 'Toyota', 'Corolla', 2018, 'Blanco'),
 ('1020304025', '1987KLM', false, 'Nissan', 'Frontier', 2021, 'Gris'),
 ('6234519-1A', '456XYZ', false, 'Suzuki', 'Swift', 2016, 'Rojo'),
 ('1020304025', 'AB123CD', true, 'Volkswagen', 'Amarok', 2020, 'Negro')
) AS v(documento, placa, extranjera, marca, modelo, anio, color)
JOIN clientes c ON upper(c.documento) = v.documento
ON CONFLICT DO NOTHING;
COMMIT;
