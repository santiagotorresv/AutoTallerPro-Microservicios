using System.Data.Common;
using Npgsql;
using AutoTallerPro.Ordenes.Domain;
namespace AutoTallerPro.Ordenes.Infrastructure.Persistencia;

public sealed class Conexion(string cadena)
{
    public NpgsqlConnection Crear() => new(cadena);
}

internal static class Sql
{
    internal static DbCommand Comando(DbConnection conexion, string sql, params (string Nombre, object? Valor)[] parametros)
    {
        var comando = conexion.CreateCommand(); comando.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
        {
            var parametro = comando.CreateParameter(); parametro.ParameterName = nombre;
            parametro.Value = valor ?? DBNull.Value; comando.Parameters.Add(parametro);
        }
        return comando;
    }

    internal static DbCommand Comando(DbConnection conexion, DbTransaction transaccion, string sql, params (string Nombre, object? Valor)[] parametros)
    {
        var comando = Comando(conexion, sql, parametros); comando.Transaction = transaccion;
        return comando;
    }

    internal static string? Texto(DbDataReader lector, string nombre) => lector[nombre] is DBNull ? null : (string)lector[nombre];

    internal static DateTimeOffset Fecha(DbDataReader lector, string nombre)
        => new(DateTime.SpecifyKind((DateTime)lector[nombre], DateTimeKind.Utc));

    internal static DateTimeOffset? FechaOpcional(DbDataReader lector, string nombre)
        => lector[nombre] is DBNull ? null : Fecha(lector, nombre);

    internal static IdentidadAuditoria? Actor(DbDataReader lector, string sufijo)
        => Texto(lector, "emisor_" + sufijo) is { } emisor && Texto(lector, "sujeto_" + sufijo) is { } sujeto
            ? new(emisor, sujeto, Texto(lector, "nombre_" + sufijo)) : null;
}
