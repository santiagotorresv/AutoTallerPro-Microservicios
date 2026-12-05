using AutoTallerPro.ClientesVehiculos.Application.Puertos;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using AutoTallerPro.ClientesVehiculos.Domain.Resultados;

namespace AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;

public sealed class ValidacionReferenciaServicio(IClienteRepositorio clientes, IVehiculoRepositorio vehiculos)
{
    public async Task<Resultado<ReferenciaClienteVehiculo>> ValidarAsync(Guid clienteId, Guid vehiculoId, CancellationToken ct)
    {
        if (clienteId == Guid.Empty || vehiculoId == Guid.Empty)
            return Resultado<ReferenciaClienteVehiculo>.Fallo("referencia.id", "Los identificadores de cliente y vehículo son obligatorios.");

        var cliente = await clientes.ObtenerAsync(clienteId, ct);
        if (cliente is null)
            return Resultado<ReferenciaClienteVehiculo>.Fallo("cliente.ausente", "No se encontró el cliente.", TipoError.NoEncontrado);
        var vehiculo = await vehiculos.ObtenerAsync(vehiculoId, ct);
        if (vehiculo is null)
            return Resultado<ReferenciaClienteVehiculo>.Fallo("vehiculo.ausente", "No se encontró el vehículo.", TipoError.NoEncontrado);
        if (vehiculo.ClienteId != cliente.Id)
            return Resultado<ReferenciaClienteVehiculo>.Fallo("referencia.propietario", "El vehículo no pertenece al cliente seleccionado.", TipoError.Conflicto);
        if (!cliente.Activo || !vehiculo.Activo)
            return Resultado<ReferenciaClienteVehiculo>.Fallo("referencia.inactiva", "El cliente y el vehículo deben estar activos.", TipoError.Conflicto);

        return Resultado<ReferenciaClienteVehiculo>.Exito(new(cliente.Id, cliente.Nombre, vehiculo.Id, vehiculo.Placa));
    }
}
