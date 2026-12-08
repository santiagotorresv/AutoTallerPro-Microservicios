using AutoTallerPro.ClientesVehiculos.Application.Puertos;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using AutoTallerPro.ClientesVehiculos.Domain;
using AutoTallerPro.ClientesVehiculos.Domain.Resultados;

namespace AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;

public sealed class ValidacionReferenciaServicio(IClienteRepositorio clientes, IVehiculoRepositorio vehiculos)
{
    public async Task<Resultado<ReferenciaClienteVehiculo>> ValidarAsync(Guid clienteId, Guid vehiculoId, CancellationToken ct)
    {
        if (clienteId == Guid.Empty || vehiculoId == Guid.Empty)
            return Resultado<ReferenciaClienteVehiculo>.Fallo("referencia.id", "Los identificadores de cliente y vehículo son obligatorios.");

        var cliente = await ObtenerClienteAsync(clienteId, ct);
        if (!cliente.EsExitoso) return Resultado<ReferenciaClienteVehiculo>.Fallo(cliente.Error!);

        var vehiculo = await ObtenerVehiculoAsync(clienteId, vehiculoId, ct);
        if (!vehiculo.EsExitoso) return Resultado<ReferenciaClienteVehiculo>.Fallo(vehiculo.Error!);
        if (!cliente.Valor.Activo || !vehiculo.Valor.Activo)
            return Resultado<ReferenciaClienteVehiculo>.Fallo(Inactiva);

        return Resultado<ReferenciaClienteVehiculo>.Exito(new(clienteId, cliente.Valor.Nombre, vehiculoId, vehiculo.Valor.Placa));
    }

    internal async Task<Error?> ValidarClienteAsync(Guid clienteId, CancellationToken ct)
    {
        var cliente = await ObtenerClienteAsync(clienteId, ct);
        return cliente.EsExitoso ? (cliente.Valor.Activo ? null : Inactiva) : cliente.Error;
    }

    internal async Task<Error?> ValidarVehiculoAsync(Guid clienteId, Guid vehiculoId, CancellationToken ct)
    {
        var vehiculo = await ObtenerVehiculoAsync(clienteId, vehiculoId, ct);
        return vehiculo.EsExitoso ? (vehiculo.Valor.Activo ? null : Inactiva) : vehiculo.Error;
    }

    private async Task<Resultado<Cliente>> ObtenerClienteAsync(Guid id, CancellationToken ct) =>
        await clientes.ObtenerAsync(id, ct) is { } cliente
            ? Resultado<Cliente>.Exito(cliente)
            : Resultado<Cliente>.Fallo("cliente.ausente", "No se encontró el cliente.", TipoError.NoEncontrado);

    private async Task<Resultado<Vehiculo>> ObtenerVehiculoAsync(Guid clienteId, Guid vehiculoId, CancellationToken ct)
    {
        var vehiculo = await vehiculos.ObtenerAsync(vehiculoId, ct);
        if (vehiculo is null)
            return Resultado<Vehiculo>.Fallo("vehiculo.ausente", "No se encontró el vehículo.", TipoError.NoEncontrado);
        if (vehiculo.ClienteId != clienteId)
            return Resultado<Vehiculo>.Fallo("referencia.propietario", "El vehículo no pertenece al cliente seleccionado.", TipoError.Conflicto);
        return Resultado<Vehiculo>.Exito(vehiculo);
    }

    private static readonly Error Inactiva = new("referencia.inactiva", "El cliente y el vehículo deben estar activos.", TipoError.Conflicto);
}
