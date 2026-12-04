namespace AutoTallerPro.Frontend.GrupoUno;

public abstract class BitacoraInput
{
    public string? UsuarioRegistro { get; set; }
    public string? UsuarioActualizacion { get; set; }
    public ActorBitacora? ActorRegistro { get; set; }
    public ActorBitacora? ActorActualizacion { get; set; }
}

public sealed record ActorBitacora(string Emisor, string Sujeto);
