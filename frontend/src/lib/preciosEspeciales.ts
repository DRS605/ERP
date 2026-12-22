// Precios especiales de un cliente o de un tipo de cliente: tipos de la API y sus reglas.
import { cantidad, fecha } from "./format";
import { vigencia, type LineaPrecios } from "./tarifas";

/** De quién son: de un cliente o de un tipo de cliente. */
export type DuenoPrecios = { clienteId: string; tipoClienteId?: undefined } | { tipoClienteId: string; clienteId?: undefined };

export interface HojaPrecios {
  id: string;
  fechaInicio: string | null;
  fechaFin: string | null;
  notas: string | null;
  divisa: string;
  preciosConIva: boolean;
  permiteCambiarPrecio: boolean;
  /** Su descuento se suma al de la tarifa del cliente; si no, lo sustituye. */
  sumaDescuentos: boolean;
  vigente: boolean;
  precios: LineaPrecios[];
  actualizadoEn: string;
}

/** Respuesta de GET /precios-especiales. */
export interface PreciosEspecialesDe {
  nombre: string;
  tarifaId: string | null;
  /** La tarifa sobre la que se aplican; null: el precio de la ficha del artículo. */
  tarifa: string | null;
  delGrupo: HojaPrecios | null;
  /** Los que solo valen en la empresa activa: van por delante. */
  deLaEmpresa: HojaPrecios | null;
  tipoId: string | null;
  tipo: string | null;
  preciosDeSuTipo: number;
}

/** El precio especial que le toca a un artículo para un cliente o un tipo (GET /productos/{id}/precios-especiales). */
export interface EspecialDeArticulo {
  id: string;
  clienteId: string | null;
  tipoClienteId: string | null;
  nombre: string;
  codigo: string | null;
  divisa: string;
  preciosConIva: boolean;
  soloEmpresa: boolean;
  vigente: boolean;
  /** El suyo o, si no tiene, el de su familia o el de todos los artículos. Solo el suyo dice cómo queda hoy. */
  linea: LineaPrecios;
}

export const consultaDueno = (d: DuenoPrecios) => (d.clienteId ? `clienteId=${d.clienteId}` : `tipoClienteId=${d.tipoClienteId}`);

export interface FormularioReglas {
  fechaInicio: string;
  fechaFin: string;
  notas: string;
  divisa: string;
  preciosConIva: boolean;
  permiteCambiarPrecio: boolean;
  sumaDescuentos: boolean;
}

/** Sin nada guardado: siempre, en euros sin IVA, su descuento se suma y el precio se puede cambiar. */
export const formularioReglasDe = (h: HojaPrecios | null): FormularioReglas => ({
  fechaInicio: h?.fechaInicio ?? "", fechaFin: h?.fechaFin ?? "", notas: h?.notas ?? "", divisa: h?.divisa ?? "EUR", preciosConIva: h?.preciosConIva ?? false,
  permiteCambiarPrecio: h?.permiteCambiarPrecio ?? true, sumaDescuentos: h?.sumaDescuentos ?? true,
});

export function cuerpoReglas(f: FormularioReglas, dueno: DuenoPrecios, soloEmpresa: boolean) {
  if (f.fechaInicio && f.fechaFin && f.fechaFin < f.fechaInicio) throw new Error("No pueden terminar antes de empezar.");
  return { ...dueno, soloEmpresa, ...f, fechaInicio: f.fechaInicio || null, fechaFin: f.fechaFin || null, notas: f.notas.trim() || null };
}

/** Las reglas con palabras: cuándo valen, en qué divisa, qué pasa con el descuento de la tarifa y si se puede cambiar el precio. */
export function describirReglas(h: HojaPrecios | null): string[] {
  const f = formularioReglasDe(h);
  return [
    (h && vigencia(h)) || "Sin fechas: valen siempre",
    `Precios en ${f.divisa} ${f.preciosConIva ? "con IVA" : "sin IVA"}`,
    f.sumaDescuentos ? "Su descuento se suma al de la tarifa" : "Su descuento sustituye al de la tarifa",
    f.permiteCambiarPrecio ? "El precio se puede cambiar en el documento" : "El precio no se puede cambiar en el documento",
  ];
}

/** Por qué no se aplican hoy; vacío si se aplican. */
export const motivoReglas = (h: HojaPrecios | null, hoy: string) => (!h || h.vigente ? "" : h.fechaInicio && h.fechaInicio > hoy ? `Empiezan el ${fecha(h.fechaInicio)}` : "Terminados");

/** Qué va antes que qué, en una frase. */
export function ordenDeAplicacion(e: PreciosEspecialesDe, dueno: DuenoPrecios): string {
  if (!dueno.clienteId) return "Se aplican a los clientes de este tipo, antes que su tarifa. Si un cliente tiene un precio propio, manda el suyo.";
  const tarifa = e.tarifa ? `la tarifa ${e.tarifa}` : "el precio de la ficha del artículo";
  const deTipo = e.preciosDeSuTipo > 0 ? `los de su tipo, ${e.tipo} (${cantidad(e.preciosDeSuTipo)}), y ` : "";
  return `Se aplican antes que ${deTipo}${tarifa}.`;
}
