namespace AlxorCore.Documentos.Infraestructura;

/// <summary>Emblema del ticket de una empresa sin logotipo: una cesta de la compra en negro, la misma que al imprimirlo desde la caja.</summary>
internal static class EmblemaTicket
{
    public const string Cesta =
        """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64"><g fill="none" stroke="#000" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"><path d="M14 26 h36 l-4 26 h-28 z"/><path d="M20 26 a12 11 0 0 1 24 0"/><line x1="24" y1="31" x2="22" y2="47"/><line x1="32" y1="31" x2="32" y2="47"/><line x1="40" y1="31" x2="42" y2="47"/></g></svg>
        """;
}
