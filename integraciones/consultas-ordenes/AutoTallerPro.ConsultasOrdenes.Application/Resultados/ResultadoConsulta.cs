namespace AutoTallerPro.ConsultasOrdenes.Application.Resultados;

public enum TipoErrorConsulta { Validacion, NoEncontrado, NoAutorizado, Prohibido, NoDisponible, ContratoInvalido }
public sealed record ErrorConsulta(string Codigo, string Mensaje, TipoErrorConsulta Tipo);
public sealed class ResultadoConsulta<T>
{
    private readonly T? valor;
    private ResultadoConsulta(T? valor, ErrorConsulta? error) { this.valor = valor; Error = error; }
    public ErrorConsulta? Error { get; }
    public bool EsExitoso => Error is null;
    public T Valor => EsExitoso ? valor! : throw new InvalidOperationException("La consulta no contiene un resultado.");
    public static ResultadoConsulta<T> Exito(T valor) => new(valor, null);
    public static ResultadoConsulta<T> Fallo(ErrorConsulta error) => new(default, error);
    public static ResultadoConsulta<T> Fallo(string codigo, string mensaje, TipoErrorConsulta tipo = TipoErrorConsulta.Validacion)
        => Fallo(new(codigo, mensaje, tipo));
}
