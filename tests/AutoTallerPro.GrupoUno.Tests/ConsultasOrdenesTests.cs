using AutoTallerPro.ConsultasOrdenes.Application.Consultas;
using AutoTallerPro.ConsultasOrdenes.Application.Estrategias;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Reportes;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ConsultasOrdenesTests
{
    [Fact] public async Task ListadoAgrupaCabecerasSinDuplicarTransacciones()
    {
        var f = new Datos(); f.Cabeceras.Add(f.Cabeceras[0]);
        var r = await f.Consultas.ListarAsync(f.Contexto, default);
        Assert.True(r.EsExitoso); Assert.Equal(3, r.Valor.Count); Assert.Equal(f.Id(2), r.Valor[0].Id);
        Assert.Equal(f.Contexto.Actor, f.Bitacora.Single().Actor); Assert.Equal(f.Contexto.CorrelationId, f.Bitacora.Single().CorrelationId);
    }
    [Fact] public async Task CabecerasContradictoriasNoSeOcultanConDistinct()
    {
        var f = new Datos(); f.Cabeceras.Add(f.Cabeceras[0] with { Estado = EstadoOrdenLectura.Anulada });
        Assert.Equal(TipoErrorConsulta.ContratoInvalido, (await f.Consultas.ListarAsync(f.Contexto, default)).Error!.Tipo);
    }
    [Fact] public async Task DetalleConservaLineasEImportesHistoricos()
    {
        var f = new Datos(); var r = await f.Consultas.ObtenerAsync(f.Id(3), f.Contexto, default);
        Assert.Equal(2, r.Valor.Lineas.Count); Assert.Equal(60m, r.Valor.Lineas.Sum(x => x.ImporteCapturado));
        Assert.Equal(f.Actor, r.Valor.Cabecera.Creador);
        Assert.Equal(TipoErrorConsulta.NoEncontrado, (await f.Consultas.ObtenerAsync(Guid.NewGuid(), f.Contexto, default)).Error!.Tipo);
    }
    [Fact] public async Task DetalleRechazaLineasDuplicadasOImportesInconsistentes()
    {
        var f = new Datos(); var original = f.Detalles[f.Id(3)];
        f.Detalles[f.Id(3)] = original with { Lineas = [original.Lineas[0], original.Lineas[0]] };
        Assert.Equal(TipoErrorConsulta.ContratoInvalido, (await f.Consultas.ObtenerAsync(f.Id(3), f.Contexto, default)).Error!.Tipo);
        f.Detalles[f.Id(3)] = original with { Lineas = [original.Lineas[0]] };
        Assert.False((await f.Consultas.ObtenerAsync(f.Id(3), f.Contexto, default)).EsExitoso);
    }
    [Fact] public async Task StrategyCambiaElOrdenDelMismoConjuntoEnTiempoDeEjecucion()
    {
        var f = new Datos(); var fecha = await f.R2.GenerarAsync(f.Contexto, f.Periodo, "fecha", false, default);
        var total = await f.R2.GenerarAsync(f.Contexto, f.Periodo, "total", false, default);
        Assert.Equal(new[] { f.Id(1), f.Id(3), f.Id(2) }, fecha.Valor.Select(x => x.OrdenId));
        Assert.Equal(new[] { f.Id(2), f.Id(1), f.Id(3) }, total.Valor.Select(x => x.OrdenId));
        Assert.Equal(2, f.LlamadasCatalogo); Assert.Equal(2, f.LlamadasListado);
        Assert.Equal(2, total.Valor.Single(x => x.OrdenId == f.Id(3)).Servicios.Count);
    }
    [Theory] [InlineData("fecha", false)] [InlineData("fecha", true)] [InlineData("total", false)] [InlineData("total", true)]
    public void EmpatesSiempreSeResuelvenPorIdentificador(string criterio, bool descendente)
    {
        var f = new Datos(); var filas = new[] { f.Id(3), f.Id(1), f.Id(2) }.Select(id => new FilaReporteR2(id, f.Id(10), f.Id(11), f.Inicio, 50m, EstadoOrdenLectura.Confirmada, []));
        Assert.Equal(new[] { f.Id(1), f.Id(2), f.Id(3) }, f.Ordenador.Ordenar(filas, criterio, descendente).Valor.Select(x => x.OrdenId));
        Assert.Empty(f.Ordenador.Ordenar([], criterio, descendente).Valor);
    }
    [Fact] public async Task OrdenDescendenteEInvalida()
    {
        var f = new Datos(); var r = await f.R2.GenerarAsync(f.Contexto, f.Periodo, "total", true, default);
        Assert.Equal(new[] { f.Id(3), f.Id(1), f.Id(2) }, r.Valor.Select(x => x.OrdenId));
        Assert.False((await f.R2.GenerarAsync(f.Contexto, f.Periodo, "inventada", false, default)).EsExitoso);
    }
    [Fact] public async Task R3ConciliaImportesCapturadosSinImpuestosPorCategoria()
    {
        var f = new Datos(); var r = await f.R3.GenerarAsync(f.Contexto, f.Periodo, default);
        Assert.Equal(110m, r.Valor.TotalSinImpuestos); Assert.Equal(3, r.Valor.OrdenesConfirmadas);
        Assert.Equal(60m, r.Valor.Categorias.Single(x => x.CategoriaId == f.Id(20)).Importe);
        Assert.Equal(50m, r.Valor.Categorias.Single(x => x.CategoriaId == f.Id(21)).Importe);
        Assert.Equal(6, r.Valor.Categorias.Sum(x => x.Cantidad));
        Assert.Equal(f.Contexto, f.UltimoContexto);
        Assert.Contains(f.Bitacora, x => x.Operacion == "GenerarR3" && x.Resultado == "Exitoso");
    }
    [Theory] [InlineData(EstadoOrdenLectura.Anulada)] [InlineData(EstadoOrdenLectura.Anulando)] [InlineData(EstadoOrdenLectura.Rechazada)] [InlineData(EstadoOrdenLectura.Pendiente)]
    public async Task R3ExcluyeEstadosNoConfirmados(EstadoOrdenLectura estado)
    {
        var f = new Datos(); var cabecera = f.Cabeceras[0] with { Estado = estado };
        f.Cabeceras[0] = cabecera; f.Detalles[cabecera.Id] = f.Detalles[cabecera.Id] with { Cabecera = cabecera };
        Assert.Equal(70m, (await f.R3.GenerarAsync(f.Contexto, f.Periodo, default)).Valor.TotalSinImpuestos);
    }
    [Fact] public async Task PeriodoTieneFinExclusivo()
    {
        var f = new Datos(); var filtro = new FiltroReporte(f.Inicio, f.Inicio.AddDays(1));
        Assert.Equal(40m, (await f.R3.GenerarAsync(f.Contexto, filtro, default)).Valor.TotalSinImpuestos);
        Assert.False((await f.R3.GenerarAsync(f.Contexto, new(f.Inicio, f.Inicio), default)).EsExitoso);
    }
    [Fact] public async Task ReportesVaciosConsultanAmbosOrigenesYNoInventanDatos()
    {
        var f = new Datos(); f.Cabeceras.Clear();
        Assert.Empty((await f.R2.GenerarAsync(f.Contexto, f.Periodo, "fecha", false, default)).Valor);
        Assert.Equal(0m, (await f.R3.GenerarAsync(f.Contexto, f.Periodo, default)).Valor.TotalSinImpuestos);
        Assert.Equal(2, f.LlamadasCatalogo); Assert.Equal(2, f.LlamadasListado);
    }
    [Theory] [InlineData("ordenes")] [InlineData("catalogo")]
    public async Task DependenciaCaidaNoSePresentaComoReporteVacio(string origen)
    {
        var f = new Datos { Fallar = origen };
        Assert.Equal(TipoErrorConsulta.NoDisponible, (await f.R2.GenerarAsync(f.Contexto, f.Periodo, "fecha", false, default)).Error!.Tipo);
        Assert.Equal(TipoErrorConsulta.NoDisponible, (await f.R3.GenerarAsync(f.Contexto, f.Periodo, default)).Error!.Tipo);
        Assert.Contains(f.Bitacora, x => x.Operacion == "GenerarR3" && x.Resultado != "Exitoso");
    }
    [Fact] public async Task CambiosYBajasDelCatalogoConservanLosServiciosDeCadaOrden()
    {
        var f = new Datos();
        foreach (var (id, detalle) in f.Detalles.ToArray())
            f.Detalles[id] = detalle with
            {
                Lineas = detalle.Lineas.Select(x => x.ServicioId == f.Id(30)
                    ? x with { ServicioNombreCapturado = id == f.Id(1) ? "A anterior" : "A histórica", CategoriaCapturada = "Categoría A" }
                    : x with { ServicioNombreCapturado = "B histórica", CategoriaCapturada = "Categoría B" }).ToArray()
            };

        f.Catalogo = new([new(f.Id(30), f.Id(22), "Nombre vigente")], [new(f.Id(22), "Categoría vigente")]);
        var r2 = (await f.R2.GenerarAsync(f.Contexto, f.Periodo, "total", true, default)).Valor;
        Assert.Equal("A anterior", Assert.Single(r2.Single(x => x.OrdenId == f.Id(1)).Servicios).Nombre);
        Assert.Contains(r2.Single(x => x.OrdenId == f.Id(3)).Servicios, x => x.Nombre == "A histórica");
        Assert.Contains(r2.Single(x => x.OrdenId == f.Id(3)).Servicios, x => x.Nombre == "B histórica" && x.Categoria == "Categoría B");
        Assert.All(r2.SelectMany(x => x.Servicios), x => Assert.Equal(Guid.Empty, x.CategoriaId));

        var r3 = (await f.R3.GenerarAsync(f.Contexto, f.Periodo, default)).Valor;
        Assert.Equal(110m, r3.TotalSinImpuestos);
        Assert.Equal(new[] { ("Categoría A", 3L, 60m), ("Categoría B", 3L, 50m) },
            r3.Categorias.Select(x => (x.Categoria, x.Cantidad, x.Importe)));
        Assert.Equal(2, f.LlamadasCatalogo);
        Assert.Equal(2, f.LlamadasListado);
    }

    [Fact] public async Task SinCapturaNiCatalogoMantieneLaLineaConDatosNoRegistrados()
    {
        var f = new Datos();
        f.Catalogo = f.Catalogo with { Servicios = [f.Catalogo.Servicios[0]] };
        var r2 = (await f.R2.GenerarAsync(f.Contexto, f.Periodo, "fecha", false, default)).Valor;
        var servicio = Assert.Single(r2.Single(x => x.OrdenId == f.Id(2)).Servicios);
        Assert.Equal(f.Id(31), servicio.ServicioId);
        Assert.Contains("nombre no registrado", servicio.Nombre);
        Assert.Equal("Categoría no registrada", servicio.Categoria);

        var r3 = (await f.R3.GenerarAsync(f.Contexto, f.Periodo, default)).Valor;
        Assert.Equal(110m, r3.TotalSinImpuestos);
        Assert.Equal(50m, r3.Categorias.Single(x => x.Categoria == "Categoría no registrada").Importe);
    }

    [Fact] public async Task CapturaConCategoriaAusenteNoSeCompletaConUnaCategoriaPosterior()
    {
        var f = new Datos();
        var detalle = f.Detalles[f.Id(1)];
        f.Detalles[f.Id(1)] = detalle with { Lineas = [detalle.Lineas[0] with { ServicioNombreCapturado = "Servicio registrado" }] };
        var r3 = (await f.R3.GenerarAsync(f.Contexto, f.Periodo, default)).Valor;
        Assert.Equal(40m, r3.Categorias.Single(x => x.Categoria == "Categoría no registrada").Importe);
        Assert.Equal(110m, r3.TotalSinImpuestos);
    }
    [Fact] public async Task FaltaDeIdentidadNoConsultaDependencias()
    {
        var f = new Datos(); var r = await f.R2.GenerarAsync(f.Contexto with { Actor = new("", "") }, f.Periodo, "fecha", false, default);
        Assert.Equal(TipoErrorConsulta.NoAutorizado, r.Error!.Tipo); Assert.Equal(0, f.LlamadasListado + f.LlamadasCatalogo);
    }
    [Fact] public async Task CambioConcurrenteEntreListaYDetalleSolicitaActualizar()
    {
        var f = new Datos(); var d = f.Detalles[f.Id(1)]; f.Detalles[f.Id(1)] = d with { Cabecera = d.Cabecera with { Estado = EstadoOrdenLectura.Anulada } };
        Assert.Equal("reporte.cambio_concurrente", (await f.R3.GenerarAsync(f.Contexto, f.Periodo, default)).Error!.Codigo);
    }

    [Fact] public async Task DatosNulosDeUnaDependenciaSeDevuelvenComoContratoInvalido()
    {
        var f = new Datos(); f.Detalles[f.Id(1)] = null!;
        Assert.Equal(TipoErrorConsulta.ContratoInvalido, (await f.Consultas.ObtenerAsync(f.Id(1), f.Contexto, default)).Error!.Tipo);
        f = new Datos(); f.Catalogo = null!;
        Assert.Equal(TipoErrorConsulta.ContratoInvalido, (await f.R3.GenerarAsync(f.Contexto, f.Periodo, default)).Error!.Tipo);
    }
    internal sealed class Datos : IListadoOrdenes, IDetalleOrdenes, ICatalogoServiciosConsulta, IBitacoraConsultas
    {
        internal readonly ActorConsulta Actor = new("https://identidad.ejemplo.invalid/realms/autotaller", "usuario-prueba");
        internal readonly DateTimeOffset Inicio = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        internal readonly List<CabeceraOrden> Cabeceras = [];
        internal readonly Dictionary<Guid, DetalleOrden> Detalles = [];
        internal readonly List<RegistroConsulta> Bitacora = [];
        internal ContextoConsulta Contexto => new(Actor, Id(99));
        internal FiltroReporte Periodo => new(Inicio, Inicio.AddMonths(1));
        internal CatalogoServicios Catalogo;
        internal string? Fallar;
        internal int LlamadasListado, LlamadasCatalogo;
        internal ContextoConsulta? UltimoContexto;
        internal ConsultaOrdenes Consultas => new(this, this, this, TimeProvider.System);
        internal OrdenadorReporteR2 Ordenador => new([new OrdenPorFecha(), new OrdenPorTotal()]);
        internal ReporteR2Servicio R2 => new(new(Consultas, this), Ordenador, Consultas);
        internal ReporteR3Servicio R3 => new(new(Consultas, this), Consultas);
        internal Guid Id(int i) => Guid.Parse($"00000000-0000-0000-0000-{i:D12}");
        internal Datos()
        {
            Catalogo = new([new(Id(30), Id(20), "Servicio A"), new(Id(31), Id(21), "Servicio B")], [new(Id(20), "Categoría A"), new(Id(21), "Categoría B")]);
            Agregar(1, 0, 40m, [new(Id(40), Id(30), 2, 20m, 40m)]);
            Agregar(2, 2, 10m, [new(Id(41), Id(31), 1, 10m, 10m)]);
            Agregar(3, 1, 60m, [new(Id(42), Id(30), 1, 20m, 20m), new(Id(43), Id(31), 2, 20m, 40m)]);
        }
        private void Agregar(int id, int dias, decimal subtotal, LineaOrden[] lineas)
        {
            var c = new CabeceraOrden(Id(id), Id(10), Id(11), "mecanico", Inicio.AddDays(dias), subtotal, subtotal / 10, subtotal * 1.1m, EstadoOrdenLectura.Confirmada, Actor);
            Cabeceras.Add(c); Detalles.Add(c.Id, new(c, lineas));
        }
        public Task<ResultadoConsulta<IReadOnlyList<CabeceraOrden>>> ListarAsync(ContextoConsulta contexto, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested(); LlamadasListado++; UltimoContexto = contexto;
            return Task.FromResult(Fallar == "ordenes" ? ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Fallo("ordenes.caidas", "Órdenes no disponible.", TipoErrorConsulta.NoDisponible)
                : ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Exito(Cabeceras.ToArray()));
        }
        public Task<ResultadoConsulta<DetalleOrden>> ObtenerAsync(Guid id, ContextoConsulta contexto, CancellationToken ct)
        {
            UltimoContexto = contexto;
            return Task.FromResult(Detalles.TryGetValue(id, out var d) ? ResultadoConsulta<DetalleOrden>.Exito(d)
                : ResultadoConsulta<DetalleOrden>.Fallo("orden.ausente", "No se encontró la orden.", TipoErrorConsulta.NoEncontrado));
        }
        public Task<ResultadoConsulta<CatalogoServicios>> ObtenerAsync(ContextoConsulta contexto, CancellationToken ct)
        {
            LlamadasCatalogo++; UltimoContexto = contexto;
            return Task.FromResult(Fallar == "catalogo" ? ResultadoConsulta<CatalogoServicios>.Fallo("catalogo.caido", "Catálogo no disponible.", TipoErrorConsulta.NoDisponible)
                : ResultadoConsulta<CatalogoServicios>.Exito(Catalogo));
        }
        public Task RegistrarAsync(RegistroConsulta registro, CancellationToken ct) { Bitacora.Add(registro); return Task.CompletedTask; }
    }
}
