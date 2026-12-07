db.auditoria_operaciones.createIndex({ actorSujeto: 1, inicio: -1 }, { name: "ix_operaciones_actor_fecha" });
db.auditoria_operaciones.createIndex({ correlacionId: 1 }, { name: "ix_operaciones_correlacion" });
db.auditoria_operaciones.createIndex({ resultado: 1, inicio: 1 }, { name: "ix_operaciones_estado_fecha" });
