/** Cliente HTTP tipado de la API de ALXOR Core. Añade el token Bearer y normaliza los errores. */

export class ApiError extends Error {
  constructor(
    message: string,
    public readonly status: number,
    /** Código de error del dominio (p. ej. «riesgo.superado»), si la API lo envía. */
    public readonly codigo?: string,
  ) {
    super(message);
    this.name = "ApiError";
  }
}

/** Cabecera con la que quien tiene permiso pide vender por encima del límite de riesgo del cliente. */
export const CABECERA_FORZAR_RIESGO = { "X-Forzar-Riesgo": "true" } as const;

export interface OpcionesPeticion {
  method?: string;
  body?: unknown;
  headers?: Record<string, string>;
}

export type ObtenerToken = () => string | null;

/** Crea un cliente API con una función `fetch` y un proveedor de token inyectables (para pruebas). */
export function crearApi(fetchFn: typeof fetch, obtenerToken: ObtenerToken) {
  async function peticion<T>(ruta: string, opciones: OpcionesPeticion = {}): Promise<T> {
    const headers: Record<string, string> = { ...(opciones.headers ?? {}) };
    const token = obtenerToken();
    if (token) headers["Authorization"] = "Bearer " + token;

    let body: string | undefined;
    if (opciones.body !== undefined) {
      headers["Content-Type"] = "application/json";
      body = JSON.stringify(opciones.body);
    }

    const respuesta = await fetchFn(ruta, { method: opciones.method ?? "GET", headers, body });
    if (!respuesta.ok) {
      let mensaje = `HTTP ${respuesta.status}`;
      let codigo: string | undefined;
      try {
        const problema = (await respuesta.json()) as { title?: string; detail?: string; codigo?: string };
        mensaje = problema.detail || problema.title || mensaje;
        codigo = problema.codigo;
      } catch {
        /* sin cuerpo JSON */
      }
      throw new ApiError(mensaje, respuesta.status, codigo);
    }

    if (respuesta.status === 204) return undefined as T;
    const tipo = respuesta.headers.get("content-type") ?? "";
    return (tipo.includes("json") ? await respuesta.json() : await respuesta.text()) as T;
  }

  return {
    get: <T>(ruta: string) => peticion<T>(ruta),
    post: <T>(ruta: string, body?: unknown, headers?: Record<string, string>) => peticion<T>(ruta, { method: "POST", body, headers }),
    put: <T>(ruta: string, body?: unknown, headers?: Record<string, string>) => peticion<T>(ruta, { method: "PUT", body, headers }),
    del: <T>(ruta: string) => peticion<T>(ruta, { method: "DELETE" }),
  };
}

export type Api = ReturnType<typeof crearApi>;
