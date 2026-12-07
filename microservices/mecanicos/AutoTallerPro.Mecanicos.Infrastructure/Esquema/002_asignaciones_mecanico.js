if (!db.getCollectionNames().includes('asignaciones_mecanico')) {
  db.createCollection('asignaciones_mecanico', {
    validator: { $jsonSchema: {
      bsonType: 'object',
      required: ['_id', 'ordenId', 'estado', 'fechaAsignacion', 'fechaActualizacion', 'versionEsquema'],
      properties: {
        _id: { bsonType: 'string' },
        ordenId: { bsonType: 'string' },
        mecanicoId: { bsonType: ['string', 'null'] },
        estado: { enum: ['Asignada', 'Liberada'] },
        fechaAsignacion: { bsonType: 'date' },
        fechaActualizacion: { bsonType: 'date' },
        fechaLiberacion: { bsonType: ['date', 'null'] },
        versionEsquema: { enum: [1] }
      }
    } }, validationAction: 'error'
  });
}
db.asignaciones_mecanico.createIndex({ ordenId: 1 }, { unique: true, name: 'ux_asignaciones_orden' });
db.asignaciones_mecanico.createIndex({ mecanicoId: 1 }, { unique: true, name: 'ux_asignaciones_mecanico_activa', partialFilterExpression: { estado: 'Asignada' } });
db.asignaciones_mecanico.createIndex({ estado: 1 }, { name: 'ix_asignaciones_estado' });

if (!db.getCollectionNames().includes('mensajes_mecanicos')) {
  db.createCollection('mensajes_mecanicos', {
    validator: { $jsonSchema: {
      bsonType: 'object',
      required: ['_id', 'huella', 'operacion', 'ordenId', 'evento', 'procesadoUtc'],
      properties: {
        _id: { bsonType: 'string' }, huella: { bsonType: 'string' }, operacion: { bsonType: 'string' },
        ordenId: { bsonType: 'string' }, evento: { bsonType: 'string' }, procesadoUtc: { bsonType: 'date' }
      }
    } }, validationAction: 'error'
  });
}
db.mensajes_mecanicos.createIndex({ ordenId: 1 }, { name: 'ix_mensajes_orden' });

if (!db.getCollectionNames().includes('outbox_mecanicos')) {
  db.createCollection('outbox_mecanicos', {
    validator: { $jsonSchema: {
      bsonType: 'object',
      required: ['_id', 'ordenId', 'operacion', 'evento', 'creadoUtc', 'disponibleUtc', 'intentos'],
      properties: {
        _id: { bsonType: 'string' }, ordenId: { bsonType: 'string' }, operacion: { bsonType: 'string' },
        evento: { bsonType: 'string' }, creadoUtc: { bsonType: 'date' }, disponibleUtc: { bsonType: 'date' },
        intentos: { bsonType: 'int' }, arrendamiento: { bsonType: ['binData', 'null'] }, publicadoUtc: { bsonType: ['date', 'null'] }
      }
    } }, validationAction: 'error'
  });
}
db.outbox_mecanicos.createIndex({ publicadoUtc: 1, disponibleUtc: 1, creadoUtc: 1 }, { name: 'ix_outbox_pendientes' });

if (!db.getCollectionNames().includes('auditoria_mecanicos')) {
  db.createCollection('auditoria_mecanicos', {
    validator: { $jsonSchema: {
      bsonType: 'object',
      required: ['_id', 'ordenId', 'asignacionId', 'messageId', 'operacionId', 'correlationId', 'actorEmisor', 'actorSujeto', 'operacion', 'resultado', 'fechaUtc'],
      properties: {
        _id: { bsonType: 'string' }, ordenId: { bsonType: 'string' }, asignacionId: { bsonType: 'string' },
        mecanicoId: { bsonType: ['string', 'null'] }, messageId: { bsonType: 'string' }, operacionId: { bsonType: 'string' },
        correlationId: { bsonType: 'string' }, actorEmisor: { bsonType: 'string' }, actorSujeto: { bsonType: 'string' },
        operacion: { bsonType: 'string' }, resultado: { bsonType: 'string' }, fechaUtc: { bsonType: 'date' }
      }
    } }, validationAction: 'error'
  });
}
db.auditoria_mecanicos.createIndex({ ordenId: 1, fechaUtc: -1 }, { name: 'ix_auditoria_orden' });
db.auditoria_mecanicos.createIndex({ messageId: 1 }, { name: 'ix_auditoria_mensaje' });
