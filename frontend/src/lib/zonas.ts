// Zonas y rutas de reparto: tipos de la API, días de la semana y el formulario de la ficha.
import { fecha } from "./format";

/** Respuesta de GET /zonas-reparto y /zonas-reparto/{id}. */
export interface Zona {
  id: string;
  nombre: string;
  codigo: string | null;
  /** 1 = lunes … 7 = domingo, ordenados. */
  diasReparto: number[];
  /** «lunes, miércoles y viernes». */
  diasTexto: string;
  orden: number;
  transportistaId: string | null;
  transportista: string | null;
  observaciones: string | null;
  activa: boolean;
  /** Próximo día en que sale la ruta (aaaa-mm-dd); null sin días fijos. */
  proximoReparto: string | null;
  /** Clientes que la tienen en su ficha. */
  clientes: number;
  /** Direcciones de envío que están en ella. */
  direcciones: number;
}

/** Un cliente de la zona: por su ficha o por una de sus direcciones de envío. */
export interface ClienteDeZona {
  clienteId: string;
  codigo: string | null;
  nombre: string;
  activo: boolean;
  porFicha: boolean;
  direccionId: string | null;
  direccionNombre: string | null;
  direccion: string;
  poblacion: string;
  contacto: string | null;
  telefono: string | null;
  observaciones: string | null;
}

export const DIAS_SEMANA = [
  { dia: 1, corto: "L", nombre: "Lunes" },
  { dia: 2, corto: "M", nombre: "Martes" },
  { dia: 3, corto: "X", nombre: "Miércoles" },
  { dia: 4, corto: "J", nombre: "Jueves" },
  { dia: 5, corto: "V", nombre: "Viernes" },
  { dia: 6, corto: "S", nombre: "Sábado" },
  { dia: 7, corto: "D", nombre: "Domingo" },
] as const;

/** «L · X · V»; vacío sin días. */
export const diasCortos = (dias: readonly number[]) =>
  DIAS_SEMANA.filter((d) => dias.includes(d.dia))
    .map((d) => d.corto)
    .join(" · ");

/** «lunes 21/12/2026» a partir de una fecha aaaa-mm-dd; vacío si no hay. */
export function proximoTexto(iso: string | null | undefined) {
  if (!iso) return "";
  const [a, m, d] = iso.slice(0, 10).split("-").map(Number);
  const f = new Date(a, m - 1, d);
  if (Number.isNaN(f.getTime())) return fecha(iso);
  return `${DIAS_SEMANA[(f.getDay() + 6) % 7].nombre.toLowerCase()} ${fecha(iso)}`;
}

export interface FormularioZona {
  nombre: string;
  codigo: string;
  dias: number[];
  orden: string;
  transportistaId: string;
  observaciones: string;
  activa: boolean;
}

export const formularioZonaVacio = (): FormularioZona => ({ nombre: "", codigo: "", dias: [], orden: "0", transportistaId: "", observaciones: "", activa: true });

export const formularioZonaDe = (z: Zona): FormularioZona => ({
  nombre: z.nombre,
  codigo: z.codigo ?? "",
  dias: [...z.diasReparto],
  orden: String(z.orden),
  transportistaId: z.transportistaId ?? "",
  observaciones: z.observaciones ?? "",
  activa: z.activa,
});

/** Cuerpo de POST/PUT /zonas-reparto. Lanza un Error con el motivo si algo no vale. */
export function cuerpoZona(f: FormularioZona) {
  const nombre = f.nombre.trim();
  if (!nombre) throw new Error("La zona/ruta necesita un nombre.");
  const orden = f.orden.trim() === "" ? 0 : Number(f.orden);
  if (!Number.isInteger(orden) || orden < 0) throw new Error("El orden de la ruta es un número entero desde 0.");
  return {
    nombre,
    codigo: f.codigo.trim() || null,
    diasReparto: [...f.dias].sort((a, b) => a - b),
    orden,
    transportistaId: f.transportistaId || null,
    observaciones: f.observaciones.trim() || null,
    activa: f.activa,
  };
}
