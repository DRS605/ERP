/** Estado de sesión persistido en el navegador (token y empresa activa). */
import type { Empresa, Usuario } from "./tipos";

const CLAVE = "alxor.sesion";

interface SesionGuardada {
  token: string;
  usuario: Usuario;
  empresa: Empresa;
}

let actual: SesionGuardada | null = leer();

function leer(): SesionGuardada | null {
  try {
    const bruto = localStorage.getItem(CLAVE);
    return bruto ? (JSON.parse(bruto) as SesionGuardada) : null;
  } catch {
    return null;
  }
}

/**
 * Permisos que lleva un token JWT (claim «permiso», uno o varios). Solo sirve para mostrar u ocultar
 * opciones: quien decide es la API.
 */
export function permisosDelToken(token: string | null): string[] {
  const carga = token?.split(".")[1];
  if (!carga) return [];
  try {
    const base64 = carga.replace(/-/g, "+").replace(/_/g, "/").padEnd(Math.ceil(carga.length / 4) * 4, "=");
    const bytes = Uint8Array.from(atob(base64), (c) => c.charCodeAt(0));
    const datos = JSON.parse(new TextDecoder().decode(bytes)) as { permiso?: string | string[] };
    return Array.isArray(datos.permiso) ? datos.permiso : datos.permiso ? [datos.permiso] : [];
  } catch {
    return [];
  }
}

export const sesion = {
  get token(): string | null {
    return actual?.token ?? null;
  },
  get usuario(): Usuario | null {
    return actual?.usuario ?? null;
  },
  get empresa(): Empresa | null {
    return actual?.empresa ?? null;
  },
  /** ¿Tiene el usuario este permiso en la empresa activa? */
  tienePermiso(permiso: string): boolean {
    return permisosDelToken(actual?.token ?? null).includes(permiso);
  },
  guardar(datos: SesionGuardada) {
    actual = datos;
    try {
      localStorage.setItem(CLAVE, JSON.stringify(datos));
    } catch {
      /* almacenamiento no disponible: la sesión vive solo en memoria */
    }
  },
  limpiar() {
    actual = null;
    try {
      localStorage.removeItem(CLAVE);
    } catch {
      /* ignore */
    }
  },
};
