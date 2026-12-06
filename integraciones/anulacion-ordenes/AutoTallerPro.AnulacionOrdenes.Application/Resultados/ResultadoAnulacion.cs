namespace AutoTallerPro.AnulacionOrdenes.Application.Resultados;

public enum TipoErrorAnulacion { Validacion, NoEncontrado, Conflicto, NoAutorizado, NoDisponible }
public sealed record ErrorAnulacion(string Codigo, string Mensaje, TipoErrorAnulacion Tipo);
public sealed class ResultadoAnulacion<T>
{
    private readonly T? valor;
    private ResultadoAnulacion(T? valor, ErrorAnulacion? error) { this.valor = valor; Error = error; }
    public ErrorAnulacion? Error { get; }
    public bool EsExitoso => Error is null;
    public T Valor => EsExitoso ? valor! : throw new InvalidOperationException("La operación no contiene un resultado.");
    public static ResultadoAnulacion<T> Exito(T valor) => new(valor, null);
    public static ResultadoAnulacion<T> Fallo(ErrorAnulacion error) => new(default, error);
    public static ResultadoAnulacion<T> Fallo(string codigo, string mensaje, TipoErrorAnulacion tipo = TipoErrorAnulacion.Validacion)
        => Fallo(new(codigo, mensaje, tipo));
}
