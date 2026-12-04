using AutoTallerPro.ClientesVehiculos.Application;
using AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;
using AutoTallerPro.ClientesVehiculos.Domain;
using AutoTallerPro.ClientesVehiculos.Domain.Resultados;
namespace AutoTallerPro.GrupoUno.Tests;
public sealed class ClientesVehiculosTests
{
    private readonly ClienteMemoria clientes = new();
    private ClienteServicio Servicio => new(clientes);
    private static DatosCliente Valido(string documento = "1234567", string nombre = "Ana Pérez") => new(documento, nombre, "76543210", "ana@example.com");
    [Fact]
    public async Task CrearYEditarNormalizanValidanYComparanElDocumento()
    {
        var datos = new DatosCliente(" 1234567-1a ", "  Ana  Pérez  ", " 76543210 ", " ana@example.com ");
        var alta = (await Servicio.GuardarAsync(null, datos, default)).Valor;
        Assert.Equal(("1234567-1A", "Ana  Pérez", "76543210", "ana@example.com"),
            (alta.Documento, alta.Nombre, alta.Telefono, alta.Correo));
        Assert.Equal(TipoError.Conflicto, (await Servicio.GuardarAsync(null, datos with { Documento = "1234567-1A" }, default)).Error!.Tipo);

        var edicion = (await Servicio.GuardarAsync(alta.Id, datos with { Nombre = "  Ana  López ", Correo = "  " }, default)).Valor;
        Assert.Equal("Ana  López", edicion.Nombre);
        Assert.Null(edicion.Correo);
        var otra = (await Servicio.GuardarAsync(null, Valido("7654321"), default)).Valor;
        Assert.Equal(TipoError.Conflicto, (await Servicio.GuardarAsync(otra.Id, datos, default)).Error!.Tipo);
    }
    [Theory]
    [InlineData("   ", "Ana", "76543210", null)]
    [InlineData("123 4567", "Ana", "76543210", null)]
    [InlineData("1234567", "Ana", "7654 3210", null)]
    [InlineData("1234567", "   ", "76543210", null)]
    [InlineData("1234567", "Ana", "   ", null)]
    [InlineData("AB-123", "Ana", "76543210", null)]
    [InlineData("1234", "Ana", "76543210", null)]
    [InlineData("1234567", "", "76543210", null)]
    [InlineData("1234567", "Ana", null, null)]
    [InlineData("1234567", "Ana", "12", null)]
    [InlineData("1234567", "Ana", "81234567", null)]
    [InlineData("1234567", "Ana", "76543210", "correo incorrecto")]
    public async Task CrearInvalidoNoEscribe(string doc, string nombre, string? telefono, string? correo)
    { var r = await Servicio.GuardarAsync(null, new(doc, nombre, telefono, correo), default); Assert.False(r.EsExitoso); Assert.Equal(TipoError.Validacion, r.Error!.Tipo); Assert.Equal(0, clientes.Escrituras); }
    [Fact] public async Task DocumentoDuplicadoEsConflicto() { await Servicio.GuardarAsync(null, Valido(), default); var r = await Servicio.GuardarAsync(null, Valido(), default); Assert.Equal(TipoError.Conflicto, r.Error!.Tipo); Assert.Equal(1, clientes.Escrituras); }
    [Fact] public async Task ActualizarConservaFechaRegistro() { var creado = (await Servicio.GuardarAsync(null, Valido(), default)).Valor; var r = await Servicio.GuardarAsync(creado.Id, Valido(nombre: "Ana López"), default); Assert.True(r.EsExitoso); Assert.Equal("Ana López", r.Valor.Nombre); Assert.Equal(creado.FechaRegistro, r.Valor.FechaRegistro); }
    [Fact] public async Task ActualizacionInvalidaNoModifica() { var creado = (await Servicio.GuardarAsync(null, Valido(), default)).Valor; var r = await Servicio.GuardarAsync(creado.Id, Valido(nombre: ""), default); Assert.False(r.EsExitoso); Assert.Equal("Ana Pérez", clientes.Datos[creado.Id].Nombre); Assert.Equal(1, clientes.Escrituras); }
    [Fact] public async Task AusenteDevuelveNoEncontrado() { var r = await Servicio.ObtenerAsync(Guid.NewGuid(), default); Assert.Equal(TipoError.NoEncontrado, r.Error!.Tipo); }
    [Fact] public async Task EliminarValidoRetiraRegistro() { var creado = (await Servicio.GuardarAsync(null, Valido(), default)).Valor; Assert.True((await Servicio.EliminarAsync(creado.Id, default)).EsExitoso); Assert.Empty(clientes.Datos); }
    [Fact] public async Task ListadoFiltraYOrdena() { await Servicio.GuardarAsync(null, Valido("1111111", "Beatriz"), default); await Servicio.GuardarAsync(null, Valido("2222222", "Ana"), default); var lista = (await Servicio.ListarAsync(null, "nombre", false, default)).Valor; Assert.Equal(new[] {"Ana", "Beatriz"}, lista.Select(x => x.Nombre)); Assert.Single((await Servicio.ListarAsync("ana", null, false, default)).Valor); Assert.Equal("Beatriz", (await Servicio.ListarAsync(null, "nombre", true, default)).Valor[0].Nombre); }
    [Fact] public async Task VehiculoSinPropietarioNoSeGuarda() { var memoria = new VehiculoMemoria(); var s = new VehiculoServicio(memoria, clientes); var r = await s.GuardarAsync(null, new(Guid.NewGuid(), "1234ABC", "Toyota", "Corolla", 2020, null), default); Assert.Equal(TipoError.NoEncontrado, r.Error!.Tipo); Assert.Equal(0, memoria.Escrituras); }
    [Theory] [InlineData("!", 2020)] [InlineData("DEMO01", 2020)] [InlineData("12ABC", 2020)] [InlineData("1234AB1", 2020)] [InlineData("1234ABC", 1800)] [InlineData("1234ABC", 9999)]
    public void VehiculoInvalidoSeRechaza(string placa, int anio) { Assert.False(Vehiculo.Crear(Guid.NewGuid(), Guid.NewGuid(), placa, "Toyota", "Corolla", anio, null, true).EsExitoso); }
    [Fact] public async Task VehiculoConPropietarioInactivoSeRechaza() { var cliente = (await Servicio.GuardarAsync(null, Valido() with { Activo = false }, default)).Valor; var memoria = new VehiculoMemoria(); var r = await new VehiculoServicio(memoria, clientes).GuardarAsync(null, new(cliente.Id, "1234ABC", "Toyota", "Corolla", 2020, null), default); Assert.Equal(TipoError.Conflicto, r.Error!.Tipo); Assert.Equal(0, memoria.Escrituras); }
    [Theory] [InlineData("1234-abc", "1234ABC")] [InlineData("123 ABC", "123ABC")]
    public void PlacaNacionalSeNormaliza(string placa, string esperada) { var r = Vehiculo.Crear(Guid.NewGuid(), Guid.NewGuid(), placa, "Toyota", "Corolla", 2020, null, true); Assert.True(r.EsExitoso); Assert.Equal(esperada, r.Valor.Placa); Assert.False(r.Valor.EsPlacaExtranjera); }
    [Fact] public void PlacaExtranjeraUsaSuPropioFormato()
    {
        var extranjera = Vehiculo.Crear(Guid.NewGuid(), Guid.NewGuid(), "ab-123-cd", "Toyota", "Corolla", 2020, null, true, esPlacaExtranjera: true);
        Assert.True(extranjera.EsExitoso); Assert.Equal("AB123CD", extranjera.Valor.Placa); Assert.True(extranjera.Valor.EsPlacaExtranjera);
        Assert.False(Vehiculo.Crear(Guid.NewGuid(), Guid.NewGuid(), "AB123CD", "Toyota", "Corolla", 2020, null, true).EsExitoso);
        Assert.False(Vehiculo.Crear(Guid.NewGuid(), Guid.NewGuid(), "A", "Toyota", "Corolla", 2020, null, true, esPlacaExtranjera: true).EsExitoso);
    }
    [Fact] public async Task BitacoraGuardaQuienRegistraYQuienModifica()
    {
        var autor = new IdentidadAuditoria(TokensPrueba.Emisor, "sujeto-autor");
        var editor = new IdentidadAuditoria(TokensPrueba.Emisor, "sujeto-editor");
        var cliente = (await Servicio.GuardarAsync(null, Valido(), default, autor)).Valor;
        Assert.Equal((autor, autor), (cliente.ActorRegistro, cliente.ActorActualizacion));
        var editado = (await Servicio.GuardarAsync(cliente.Id, Valido(nombre: "Ana López"), default, editor)).Valor;
        Assert.Equal((autor, editor), (editado.ActorRegistro, editado.ActorActualizacion));
        var vehiculos = new VehiculoServicio(new VehiculoMemoria(), clientes);
        var vehiculo = (await vehiculos.GuardarAsync(null, new(cliente.Id, "1234ABC", "Toyota", "Corolla", 2020, null), default, autor)).Valor;
        var vehiculoEditado = (await vehiculos.GuardarAsync(vehiculo.Id, new(cliente.Id, "1234ABC", "Toyota", "Yaris", 2020, null), default, editor)).Valor;
        Assert.Equal((autor, editor), (vehiculoEditado.ActorRegistro, vehiculoEditado.ActorActualizacion));
    }
    [Fact]
    public async Task EditarRegistroHistoricoConservaAmbosNombresSinAtribuirUnSujeto()
    {
        var anterior = Cliente.Crear(Guid.NewGuid(), "1234567", "Ana", "76543210", null, true,
            usuarioRegistro: "autor.anterior", usuarioActualizacion: "editor.anterior").Valor;
        await clientes.GuardarAsync(anterior, true, default);
        var actor = new IdentidadAuditoria(TokensPrueba.Emisor, "sujeto-actual");

        var actualizado = (await Servicio.GuardarAsync(anterior.Id, Valido(), default, actor)).Valor;

        Assert.Null(actualizado.ActorRegistro);
        Assert.Equal(actor, actualizado.ActorActualizacion);
        Assert.Equal(("autor.anterior", "editor.anterior"), (actualizado.UsuarioRegistro, actualizado.UsuarioActualizacion));
    }

    [Fact] public void ResultadoFallidoNoExponeValor() { var r = Resultado<Cliente>.Fallo("prueba", "Validación fallida."); Assert.Throws<InvalidOperationException>(() => r.Valor); }
}
