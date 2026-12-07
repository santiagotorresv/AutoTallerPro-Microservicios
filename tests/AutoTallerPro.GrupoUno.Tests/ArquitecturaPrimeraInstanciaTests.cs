using System.Reflection;
using System.Xml.Linq;
using AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;
using AutoTallerPro.ConsultasOrdenes.Application.Consultas;
using AutoTallerPro.Servicios.Application.CasosDeUso;
namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ArquitecturaPrimeraInstanciaTests
{
    [Fact] public void NucleosDeP1P2YConsultasNoDependenDeDriversNiHttpNiBroker()
    {
        var ensamblados = new[] { typeof(ValidacionReferenciaServicio).Assembly,
            typeof(AutoTallerPro.ClientesVehiculos.Domain.Cliente).Assembly,
            typeof(ReservaServiciosServicio).Assembly, typeof(AutoTallerPro.Servicios.Domain.Servicio).Assembly,
            typeof(ConsultaOrdenes).Assembly, typeof(AutoTallerPro.Reportes.Application.CasosDeUso.GenerarComprobanteServicio).Assembly,
            typeof(AutoTallerPro.Reportes.Domain.ComprobanteOrden).Assembly,
            typeof(AutoTallerPro.Ordenes.Application.CasosDeUso.OrquestadorSaga).Assembly,
            typeof(AutoTallerPro.Ordenes.Domain.OrdenTrabajo).Assembly };
        foreach (var ensamblado in ensamblados)
        foreach (var referencia in ensamblado.GetReferencedAssemblies())
            Assert.DoesNotContain(new[] { "MySql", "Npgsql", "MongoDB", "RabbitMQ", "Microsoft.AspNetCore", "Yarp", "Infrastructure" },
                prohibido => referencia.Name!.Contains(prohibido, StringComparison.OrdinalIgnoreCase));
    }
    [Fact] public void ProyectosConservanFronterasEntreMicroserviciosYConsultasEsIndependiente()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "AutoTallerPro.sln"))) raiz = raiz.Parent;
        Assert.NotNull(raiz);
        var microservicios = Path.Combine(raiz.FullName, "microservices");
        foreach (var proyecto in Directory.EnumerateFiles(microservicios, "*.csproj", SearchOption.AllDirectories))
        {
            var modulo = Path.GetRelativePath(microservicios, proyecto).Split(Path.DirectorySeparatorChar)[0];
            foreach (var referencia in XDocument.Load(proyecto).Descendants("ProjectReference"))
            {
                var destino = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(proyecto)!, referencia.Attribute("Include")!.Value.Replace('\\', Path.DirectorySeparatorChar)));
                if (destino.StartsWith(microservicios + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    Assert.Equal(modulo, Path.GetRelativePath(microservicios, destino).Split(Path.DirectorySeparatorChar)[0]);
            }
        }
        var consultas = XDocument.Load(Path.Combine(raiz.FullName, "integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/AutoTallerPro.ConsultasOrdenes.Application.csproj"));
        Assert.Empty(consultas.Descendants("ProjectReference")); Assert.Empty(consultas.Descendants("PackageReference"));
        Assert.Empty(consultas.Descendants("FrameworkReference"));
    }
}
