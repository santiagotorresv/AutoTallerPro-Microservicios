using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Application.Puertos;
using AutoTallerPro.Ordenes.Domain;
using AutoTallerPro.Ordenes.Domain.Resultados;
namespace AutoTallerPro.Ordenes.Application.CasosDeUso;

// Prevalida catálogos y captura precios; la Saga valida de nuevo la referencia por RabbitMQ antes de reservar.
public sealed class CrearOrdenServicio(IRepositorioOrdenes ordenes, ICatalogosOrden catalogos, IBitacoraOrdenes bitacora, TimeProvider reloj)
{
    public async Task<Resultado<RespuestaAltaOrden>> CrearAsync(SolicitudAltaOrden solicitud, IdentidadAuditoria actor, Guid solicitudId, CancellationToken ct)
    {
        if (actor is null || !actor.EsValida)
            return Resultado<RespuestaAltaOrden>.Fallo("orden.identidad", "Se requiere una identidad autenticada.");
        if (solicitudId == Guid.Empty)
            return Resultado<RespuestaAltaOrden>.Fallo("orden.correlacion", "La correlación debe ser un UUID válido.");

        // Idempotencia: un reintento del mismo intento devuelve la orden ya registrada y su estado actual.
        var existente = await ordenes.ObtenerPorSolicitudAsync(solicitudId, actor, ct);
        if (existente is not null) return Resultado<RespuestaAltaOrden>.Exito(new(existente.Id, existente.Estado, false));

        var resultado = await ValidarYCrearAsync(solicitud, actor, solicitudId, ct);
        if (!resultado.EsExitoso)
        {
            await bitacora.RegistrarAsync(new(actor, "CrearOrden", "OrdenTrabajo", null, "Rechazada", resultado.Error!.Codigo,
                solicitudId.ToString(), reloj.GetUtcNow()), ct);
            return Resultado<RespuestaAltaOrden>.Fallo(resultado.Error!);
        }

        var orden = resultado.Valor;
        var registro = new RegistroBitacora(actor, "CrearOrden", "OrdenTrabajo", orden.Id, "Pendiente", null, solicitudId.ToString(), reloj.GetUtcNow());
        if (!await ordenes.CrearAsync(orden, FabricaMensajes.ValidarReferencia(FabricaMensajes.ValidarCliente, orden, solicitudId), registro, ct))
        {
            existente = await ordenes.ObtenerPorSolicitudAsync(solicitudId, actor, ct);
            return existente is null
                ? Resultado<RespuestaAltaOrden>.Fallo("orden.conflicto", "No se pudo registrar la orden.", TipoError.Conflicto)
                : Resultado<RespuestaAltaOrden>.Exito(new(existente.Id, existente.Estado, false));
        }
        return Resultado<RespuestaAltaOrden>.Exito(new(orden.Id, orden.Estado, true));
    }

    private async Task<Resultado<OrdenTrabajo>> ValidarYCrearAsync(SolicitudAltaOrden solicitud, IdentidadAuditoria actor, Guid solicitudId, CancellationToken ct)
    {
        if (solicitud is null || solicitud.ClienteId == Guid.Empty || solicitud.VehiculoId == Guid.Empty)
            return Resultado<OrdenTrabajo>.Fallo("orden.referencia", "El cliente y el vehículo son obligatorios.");
        if (!OrdenTrabajo.MecanicoIdValido(solicitud.MecanicoId))
            return Resultado<OrdenTrabajo>.Fallo("orden.mecanico", "Seleccione un mecánico válido.");
        var lineas = solicitud.Lineas ?? [];
        var validacion = OrdenTrabajo.ValidarLineas(lineas.Select(x => (x.ServicioId, x.Cantidad)).ToList());
        if (!validacion.EsExitoso) return Resultado<OrdenTrabajo>.Fallo(validacion.Error!);

        var referencia = await catalogos.ValidarReferenciaAsync(solicitud.ClienteId, solicitud.VehiculoId, solicitudId, ct);
        if (!referencia.EsExitoso) return Resultado<OrdenTrabajo>.Fallo(referencia.Error!);

        var mecanico = await catalogos.ObtenerMecanicoAsync(solicitud.MecanicoId!, solicitudId, ct);
        if (!mecanico.EsExitoso) return Resultado<OrdenTrabajo>.Fallo(mecanico.Error!);
        if (!mecanico.Valor.Activo)
            return Resultado<OrdenTrabajo>.Fallo("orden.mecanico_inactivo", "El mecánico seleccionado no está activo.", TipoError.Conflicto);

        var detalle = new List<DetalleOrdenTrabajo>();
        foreach (var linea in lineas)
        {
            var servicio = await catalogos.ObtenerServicioAsync(linea.ServicioId, solicitudId, ct);
            if (!servicio.EsExitoso) return Resultado<OrdenTrabajo>.Fallo(servicio.Error!);
            if (!servicio.Valor.Activo)
                return Resultado<OrdenTrabajo>.Fallo("orden.servicio_inactivo", $"El servicio {servicio.Valor.Nombre} no está activo.", TipoError.Conflicto);
            detalle.Add(new(Guid.NewGuid(), servicio.Valor.Id, servicio.Valor.Nombre, servicio.Valor.Categoria, linea.Cantidad, servicio.Valor.Precio));
        }

        return OrdenTrabajo.Crear(solicitudId, solicitud.ClienteId, referencia.Valor.NombreCliente, solicitud.VehiculoId, referencia.Valor.Placa,
            solicitud.MecanicoId!, mecanico.Valor.Nombre, detalle, actor, reloj.GetUtcNow());
    }
}
