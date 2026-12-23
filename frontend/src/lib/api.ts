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
  /** Devuelve el cuerpo como Blob (PDF, ficheros), sea cual sea su tipo. */
  binario?: boolean;
}

export type ObtenerToken = () => string | null;

/** Cabecera con los avisos de una operación que se ha hecho (p. ej. un aviso puesto al cliente): JSON con un array de textos, codificado. */
export const CABECERA_AVISOS = "X-Avisos";

type OyenteAvisos = (avisos: string[]) => void;
const oyentesAvisos = new Set<OyenteAvisos>();

/**
 * Se suscribe a los avisos que devuelve la API en operaciones correctas (la cabecera X-Avisos): la operación se ha
 * hecho, pero hay algo que quien la hace debe saber. Devuelve la función para darse de baja.
 */
export function escucharAvisos(oyente: OyenteAvisos): () => void {
  oyentesAvisos.add(oyente);
  return () => {
    oyentesAvisos.delete(oyente);
  };
}

/** Lee la cabecera de avisos; una cabecera mal formada no rompe la operación, se ignora. */
export function leerAvisos(valor: string | null): string[] {
  if (!valor) return [];
  try {
    const datos = JSON.parse(decodeURIComponent(valor)) as unknown;
    return Array.isArray(datos) ? datos.filter((x): x is string => typeof x === "string" && x.trim() !== "") : [];
  } catch {
    return [];
  }
}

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

    const avisos = leerAvisos(respuesta.headers?.get(CABECERA_AVISOS) ?? null);
    if (avisos.length > 0) oyentesAvisos.forEach((o) => o(avisos));

    if (respuesta.status === 204) return undefined as T;
    if (opciones.binario) return (await respuesta.blob()) as T;
    const tipo = respuesta.headers.get("content-type") ?? "";
    // A una dirección que no existe el servidor contesta con la página: no son datos.
    if (tipo.includes("text/html")) throw new ApiError("No existe lo que se busca.", 404);
    return (tipo.includes("json") ? await respuesta.json() : await respuesta.text()) as T;
  }

  return {
    get: <T>(ruta: string) => peticion<T>(ruta),
    post: <T>(ruta: string, body?: unknown, headers?: Record<string, string>) => peticion<T>(ruta, { method: "POST", body, headers }),
    put: <T>(ruta: string, body?: unknown, headers?: Record<string, string>) => peticion<T>(ruta, { method: "PUT", body, headers }),
    del: <T>(ruta: string) => peticion<T>(ruta, { method: "DELETE" }),
    /** Descarga un fichero (PDF, remesa…) con la sesión; los errores llegan como ApiError con el motivo. */
    archivo: (ruta: string, body?: unknown) => peticion<Blob>(ruta, body === undefined ? { binario: true } : { binario: true, method: "POST", body }),
  };
}

export type Api = ReturnType<typeof crearApi>;
