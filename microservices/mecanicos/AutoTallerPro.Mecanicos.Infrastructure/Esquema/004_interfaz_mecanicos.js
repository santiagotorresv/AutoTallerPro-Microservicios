// Actualización aditiva e idempotente. Conserva documentos, índices y reglas ajenas.
const informacionMecanicos = db.getCollectionInfos({ name: 'mecanicos' })[0];
if (!informacionMecanicos) throw new Error('Debe existir la colección mecanicos antes de aplicar 004.');
const validadorMecanicos = informacionMecanicos.options.validator || {};
if (Object.keys(validadorMecanicos).length && !validadorMecanicos.$jsonSchema)
  throw new Error('El validador actual requiere revisión manual; no se reemplazó.');
const esquemaMecanicos = validadorMecanicos.$jsonSchema || { bsonType: 'object', properties: {} };
esquemaMecanicos.properties ||= {};
for (const [campo, maximo] of [['nombres', 100], ['apellidos', 201]]) {
  esquemaMecanicos.properties[campo] ||= { bsonType: 'string', minLength: 1 };
  esquemaMecanicos.properties[campo].maxLength = Math.max(esquemaMecanicos.properties[campo].maxLength || 0, maximo);
}
esquemaMecanicos.properties.primerApellido = { bsonType: ['string', 'null'], maxLength: 100 };
esquemaMecanicos.properties.segundoApellido = { bsonType: ['string', 'null'], maxLength: 100 };
esquemaMecanicos.properties.genero = { enum: ['Femenino', 'Masculino', null] };
const especialidadesMecanicos = ['Carrocería Automotriz', 'Climatización Automotriz', 'Electricidad Automotriz', 'Mecánica Automotriz General', 'Motores', 'Sin Especialidad', 'Mecánica general', 'Electricidad', 'Diagnóstico', 'Carrocería'];
esquemaMecanicos.properties.especialidad ||= {};
esquemaMecanicos.properties.especialidad.enum = [...new Set([...(esquemaMecanicos.properties.especialidad.enum || []), ...especialidadesMecanicos])];
validadorMecanicos.$jsonSchema = esquemaMecanicos;
const resultadoInterfazMecanicos = db.runCommand({ collMod: 'mecanicos', validator: validadorMecanicos });
if (!resultadoInterfazMecanicos.ok) throw new Error('No se pudo actualizar el validador de Mecánicos.');
