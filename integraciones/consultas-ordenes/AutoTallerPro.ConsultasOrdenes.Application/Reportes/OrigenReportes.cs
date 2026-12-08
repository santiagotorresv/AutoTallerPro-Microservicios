using AutoTallerPro.ConsultasOrdenes.Application.Consultas;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
namespace AutoTallerPro.ConsultasOrdenes.Application.Reportes;

public sealed record LineaReporte(LineaOrden Captura, ServicioReporte Servicio);
public sealed record OrdenReporte(CabeceraOrden Cabecera, IReadOnlyList<LineaReporte> Lineas);

public sealed class OrigenReportes(ConsultaOrdenes consultas, ICatalogoServiciosConsulta catalogo)
{
    public async Task<ResultadoConsulta<IReadOnlyList<OrdenReporte>>> ObtenerAsync(ContextoConsulta contexto, FiltroReporte filtro,
        bool soloConfirmadas, CancellationToken ct)
    {
        if (filtro is null || !filtro.EsValido)
            return ResultadoConsulta<IReadOnlyList<OrdenReporte>>.Fallo("reporte.periodo", "La fecha final debe ser posterior a la inicial.");
        var cabeceras = await consultas.ListarAsync(contexto, ct);
        if (!cabeceras.EsExitoso) return ResultadoConsulta<IReadOnlyList<OrdenReporte>>.Fallo(cabeceras.Error!);
        // Se consulta el catálogo incluso si no hay órdenes: un origen caído no aparenta un reporte vacío correcto.
        var datosCatalogo = await catalogo.ObtenerAsync(contexto, ct);
        if (!datosCatalogo.EsExitoso) return ResultadoConsulta<IReadOnlyList<OrdenReporte>>.Fallo(datosCatalogo.Error!);
        var datos = datosCatalogo.Valor;
        if (datos is null || datos.Servicios is null || datos.Categorias is null || datos.Servicios.Any(x => x is null) || datos.Categorias.Any(x => x is null) || datos.Servicios.Select(x => x.Id).Distinct().Count() != datos.Servicios.Count
            || datos.Categorias.Select(x => x.Id).Distinct().Count() != datos.Categorias.Count)
            return Invalido();
        var categorias = datos.Categorias.ToDictionary(x => x.Id);
        var servicios = new Dictionary<Guid, ServicioReporte>();
        foreach (var servicio in datos.Servicios)
        {
            if (servicio.Id == Guid.Empty || string.IsNullOrWhiteSpace(servicio.Nombre)
                || !categorias.TryGetValue(servicio.CategoriaServicioId, out var categoria)
                || categoria.Id == Guid.Empty || string.IsNullOrWhiteSpace(categoria.Nombre)) return Invalido();
            servicios.Add(servicio.Id, new(servicio.Id, servicio.Nombre, categoria.Id, categoria.Nombre));
        }
        var ordenes = new List<OrdenReporte>();
        foreach (var cabecera in cabeceras.Valor.Where(x => filtro.Incluye(x.FechaCreacion)
            && (!soloConfirmadas || x.Estado == EstadoOrdenLectura.Confirmada)))
        {
            ct.ThrowIfCancellationRequested();
            var detalle = await consultas.ObtenerAsync(cabecera.Id, contexto, ct);
            if (!detalle.EsExitoso) return ResultadoConsulta<IReadOnlyList<OrdenReporte>>.Fallo(detalle.Error!);
            // Evita mezclar un encabezado anterior con un detalle cambiado durante la consulta.
            if (detalle.Valor.Cabecera != cabecera)
                return ResultadoConsulta<IReadOnlyList<OrdenReporte>>.Fallo("reporte.cambio_concurrente",
                    "Las órdenes cambiaron durante la consulta. Actualice el reporte.", TipoErrorConsulta.NoDisponible);
            var lineas = detalle.Valor.Lineas.Select(linea =>
                new LineaReporte(linea, Identificar(linea, servicios.GetValueOrDefault(linea.ServicioId)))).ToArray();
            ordenes.Add(new(detalle.Valor.Cabecera, lineas));
        }
        return ResultadoConsulta<IReadOnlyList<OrdenReporte>>.Exito(ordenes);
    }

    private static ServicioReporte Identificar(LineaOrden linea, ServicioReporte? vigente)
    {
        if (linea.ServicioNombreCapturado is null && linea.CategoriaCapturada is null && vigente is not null)
            return vigente;

        var nombre = string.IsNullOrWhiteSpace(linea.ServicioNombreCapturado)
            ? $"Servicio {linea.ServicioId:D} (nombre no registrado)"
            : linea.ServicioNombreCapturado;
        var categoria = string.IsNullOrWhiteSpace(linea.CategoriaCapturada) ? "Categoría no registrada" : linea.CategoriaCapturada;
        var categoriaId = vigente is not null && !string.IsNullOrWhiteSpace(linea.CategoriaCapturada)
            && string.Equals(categoria, vigente.Categoria, StringComparison.Ordinal) ? vigente.CategoriaId : Guid.Empty;
        return new(linea.ServicioId, nombre, categoriaId, categoria);
    }

    private static ResultadoConsulta<IReadOnlyList<OrdenReporte>> Invalido() => ResultadoConsulta<IReadOnlyList<OrdenReporte>>.Fallo(
        "reporte.catalogo", "El catálogo de servicios y categorías devolvió datos inconsistentes.", TipoErrorConsulta.ContratoInvalido);
}
