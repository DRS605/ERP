namespace AlxorCore.Persistencia;

/// <summary>
/// Lectura que, a propósito, no es de una empresa: saber de quién es una clave de API, qué empresas tienen facturas
/// periódicas por emitir o si un NIF ya está dado de alta. Mientras dura, las conexiones que se abren llevan
/// <c>app.lectura_global</c> y las pocas tablas que lo admiten (<see cref="RlsSql.PermitirLecturaGlobal"/>) se dejan
/// leer enteras; escribir en ellas sigue exigiendo su empresa. En el resto de tablas no cambia nada.
/// </summary>
/// <example><code>using (LecturaGlobal.Abrir()) { … }</code></example>
public static class LecturaGlobal
{
    private static readonly AsyncLocal<bool> Actual = new();

    /// <summary>Si el código que se está ejecutando la ha pedido.</summary>
    public static bool Activa => Actual.Value;

    /// <summary>La activa hasta que se libera lo que devuelve.</summary>
    public static IDisposable Abrir()
    {
        var anterior = Actual.Value;
        Actual.Value = true;
        return new Cierre(anterior);
    }

    private sealed class Cierre(bool anterior) : IDisposable
    {
        public void Dispose() => Actual.Value = anterior;
    }
}
