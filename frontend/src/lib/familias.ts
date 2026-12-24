// Familias de artículos: tipos de la API, el formulario de su ficha y lo que reciben de ella los artículos nuevos.
import { nombreClase, SALIDAS_LOTE, SEGUIMIENTOS, type ClaseArticulo, type FormularioArticulo, type OrdenSalidaLote, type SeguimientoArticulo } from "./articulos";
import type { CaracteristicaDeFamilia, CaracteristicaEfectiva } from "./caracteristicas";
import { codigoConEspacios } from "./mercancias";
import { numeroDeTexto } from "./tabla";

/** Lo que una familia da a sus artículos. Null = no lo fija nadie en su rama. */
export interface ValoresFamilia {
  codigoIva: string | null;
  codigoIvaCompra: string | null;
  proveedorHabitualId: string | null;
  margenObjetivo: number | null;
  prefijoArticulos: string | null;
  clase: ClaseArticulo | null;
  unidad: string | null;
  controlarStock: boolean | null;
  seguimiento: SeguimientoArticulo | null;
  vidaUtilDias: number | null;
  diasMinimosVida: number | null;
  salidaLotes: OrdenSalidaLote | null;
  seVende: boolean | null;
  seCompra: boolean | null;
  codigoIntrastat: string | null;
  paisOrigen: string | null;
  comisionVenta: number | null;
}

/** Respuesta de GET /familias y /familias/{id}: los valores sueltos son los suyos; `efectivos`, con lo que hereda. */
export interface Familia {
  id: string;
  nombre: string;
  codigo: string | null;
  padreId: string | null;
  activo: boolean;
  rutaCompleta: string;
  nivel: number;
  efectivos: ValoresFamilia;
  observaciones: string | null;
  codigoIvaDefecto: string | null;
  codigoIvaCompraDefecto: string | null;
  proveedorHabitualId: string | null;
  margenObjetivo: number | null;
  prefijoArticulos: string | null;
  clase: ClaseArticulo | null;
  unidad: string | null;
  controlarStock: boolean | null;
  seguimiento: SeguimientoArticulo | null;
  vidaUtilDias: number | null;
  diasMinimosVida: number | null;
  salidaLotes: OrdenSalidaLote | null;
  seVende: boolean | null;
  seCompra: boolean | null;
  codigoIntrastat: string | null;
  paisOrigen: string | null;
  /** % que cobra el comercial al vender sus artículos. */
  comisionVenta: number | null;
  /** Las que añade ella, en su orden; una heredada solo está si cambia si es obligatoria. */
  caracteristicas?: CaracteristicaDeFamilia[];
  /** Las que llevan sus artículos, con las que hereda. */
  caracteristicasEfectivas?: CaracteristicaEfectiva[];
  /** Artículos de la propia familia, sin los de sus subfamilias. */
  articulos: number;
  creadoEn?: string;
  actualizadoEn?: string;
}

/** Vacío = lo que herede de la familia de la que cuelga. */
export interface FormularioFamilia {
  nombre: string;
  codigo: string;
  padreId: string;
  observaciones: string;
  codigoIvaDefecto: string;
  codigoIvaCompraDefecto: string;
  proveedorHabitualId: string;
  margenObjetivo: string;
  prefijoArticulos: string;
  clase: ClaseArticulo | "";
  unidad: string;
  controlarStock: SiNo;
  seguimiento: SeguimientoArticulo | "";
  vidaUtilDias: string;
  diasMinimosVida: string;
  salidaLotes: OrdenSalidaLote | "";
  seVende: SiNo;
  seCompra: SiNo;
  codigoIntrastat: string;
  paisOrigen: string;
  comisionVenta: string;
  caracteristicas: CaracteristicaDeFamilia[];
}
export type SiNo = "" | "si" | "no";

export const siNo = (v: boolean | null | undefined): SiNo => (v === true ? "si" : v === false ? "no" : "");
const deSiNo = (v: SiNo) => (v === "" ? null : v === "si");
const porcentaje = (n: number | null | undefined) => (n === null || n === undefined ? "" : String(n).replace(".", ","));

export const formularioFamiliaVacio = (padreId = ""): FormularioFamilia => ({
  nombre: "", codigo: "", padreId, observaciones: "", codigoIvaDefecto: "", codigoIvaCompraDefecto: "", proveedorHabitualId: "", margenObjetivo: "",
  prefijoArticulos: "", clase: "", unidad: "", controlarStock: "", seguimiento: "", vidaUtilDias: "", diasMinimosVida: "", salidaLotes: "",
  seVende: "", seCompra: "", codigoIntrastat: "", paisOrigen: "", comisionVenta: "", caracteristicas: [],
});

export const formularioFamiliaDe = (f: Familia): FormularioFamilia => ({
  nombre: f.nombre, codigo: f.codigo ?? "", padreId: f.padreId ?? "", observaciones: f.observaciones ?? "", codigoIvaDefecto: f.codigoIvaDefecto ?? "",
  codigoIvaCompraDefecto: f.codigoIvaCompraDefecto ?? "", proveedorHabitualId: f.proveedorHabitualId ?? "", margenObjetivo: porcentaje(f.margenObjetivo),
  prefijoArticulos: f.prefijoArticulos ?? "", clase: f.clase ?? "", unidad: f.unidad ?? "", controlarStock: siNo(f.controlarStock), seguimiento: f.seguimiento ?? "",
  vidaUtilDias: porcentaje(f.vidaUtilDias), diasMinimosVida: porcentaje(f.diasMinimosVida), salidaLotes: f.salidaLotes ?? "",
  seVende: siNo(f.seVende), seCompra: siNo(f.seCompra), codigoIntrastat: f.codigoIntrastat ?? "", paisOrigen: f.paisOrigen ?? "", comisionVenta: porcentaje(f.comisionVenta), caracteristicas: f.caracteristicas ?? [],
});

/** Error del formulario que indica la pestaña del campo a corregir. */
export class ErrorFamilia extends Error {
  constructor(message: string, public readonly pestana: string) {
    super(message);
    this.name = "ErrorFamilia";
  }
}

/** Cuerpo de POST y PUT /familias. */
export function cuerpoFamilia(f: FormularioFamilia) {
  if (!f.nombre.trim()) throw new ErrorFamilia("El nombre de la familia es obligatorio.", "datos");
  const margen = f.margenObjetivo.trim() ? numeroDeTexto(f.margenObjetivo) : null;
  if (f.margenObjetivo.trim() && (margen === null || margen < 0 || margen >= 100)) {
    throw new ErrorFamilia("El margen objetivo es sobre el precio de venta: de 0 a menos de 100 %.", "articulos-nuevos");
  }
  const comision = f.comisionVenta.trim() ? numeroDeTexto(f.comisionVenta) : null;
  if (f.comisionVenta.trim() && (comision === null || comision < 0 || comision > 100)) throw new ErrorFamilia("La comisión del comercial va de 0 a 100 %.", "articulos-nuevos");
  const servicio = f.clase === "Servicio";
  const sinLotes = servicio || f.controlarStock === "no" || f.seguimiento === "Ninguno";
  const dias = (texto: string, campo: string) => {
    if (sinLotes || !texto.trim()) return null;
    const n = numeroDeTexto(texto);
    if (n === null || !Number.isInteger(n) || n < 0) throw new ErrorFamilia(`${campo}: indica un número entero de días.`, "articulos-nuevos");
    return n;
  };
  return {
    nombre: f.nombre.trim(),
    codigo: f.codigo.trim() || null,
    padreId: f.padreId || null,
    observaciones: f.observaciones.trim() || null,
    codigoIvaDefecto: f.codigoIvaDefecto || null,
    codigoIvaCompraDefecto: f.codigoIvaCompraDefecto || null,
    proveedorHabitualId: f.proveedorHabitualId || null,
    margenObjetivo: margen,
    prefijoArticulos: f.prefijoArticulos.trim() || null,
    clase: f.clase || null,
    unidad: f.unidad || null,
    controlarStock: servicio ? null : deSiNo(f.controlarStock),
    seguimiento: servicio || f.controlarStock === "no" ? null : f.seguimiento || null,
    vidaUtilDias: dias(f.vidaUtilDias, "Vida útil"),
    diasMinimosVida: dias(f.diasMinimosVida, "Días mínimos al servir"),
    salidaLotes: sinLotes ? null : f.salidaLotes || null,
    seVende: deSiNo(f.seVende),
    seCompra: deSiNo(f.seCompra),
    codigoIntrastat: servicio ? null : f.codigoIntrastat.trim() || null,
    paisOrigen: servicio ? null : f.paisOrigen.trim().toUpperCase() || null,
    comisionVenta: comision,
    caracteristicas: f.caracteristicas,
  };
}

/** Pestaña en la que está el error que devuelve la API, por su texto. */
export function pestanaFamilia(mensaje: string): string {
  const m = mensaje.toLowerCase();
  if (/característica/.test(m)) return "caracteristicas";
  if (/\biva\b|igic|impuesto/.test(m)) return "fiscal";
  if (/margen|comisión|prefijo|clase|unidad|proveedor|stock|existencias|trazabilidad|vida útil|días mínimos|lote|serie|intrastat|mercancía|país|servicio/.test(m)) return "articulos-nuevos";
  return "datos";
}

/** El código que tomará una familia nueva sin código: el siguiente a los numéricos (como hace la API). */
export function siguienteCodigoFamilia(familias: Pick<Familia, "codigo">[]): string {
  const numericos = familias.map((f) => f.codigo ?? "").filter((c) => /^\d+$/.test(c));
  const mayor = numericos.reduce((m, c) => Math.max(m, Number(c)), 0);
  return String(mayor + 1).padStart(Math.max(3, ...numericos.map((c) => c.length)), "0");
}

/** La familia y todas las que cuelgan de ella. */
export function conSubfamilias<T extends { id: string; padreId: string | null }>(id: string, familias: T[]): Set<string> {
  const ids = new Set([id]);
  for (let antes = 0; antes !== ids.size; ) {
    antes = ids.size;
    for (const f of familias) if (f.padreId && ids.has(f.padreId)) ids.add(f.id);
  }
  return ids;
}

/** De quién hereda un valor la familia que cuelga de `padreId`: la más cercana que lo fija. */
export function quienFija(padreId: string, familias: Familia[], campo: keyof Familia): Familia | undefined {
  const vistas = new Set<string>();
  let f = familias.find((x) => x.id === padreId);
  while (f && !vistas.has(f.id)) {
    const valor = f[campo];
    if (valor !== null && valor !== undefined && valor !== "") return f;
    vistas.add(f.id);
    const arriba = f.padreId;
    f = familias.find((x) => x.id === arriba);
  }
  return undefined;
}

export type ValorDeFamilia = "IvaVenta" | "IvaCompra" | "Proveedor" | "Clase" | "ControlStock" | "Trazabilidad" | "SeVende" | "SeCompra" | "Intrastat" | "PaisOrigen"
  | "VidaUtil" | "DiasMinimosVida" | "SalidaLotes";

/** Lo que se puede poner en los artículos que ya tiene la familia. */
export const VALORES_DE_FAMILIA: { valor: ValorDeFamilia; nombre: string; campo: keyof ValoresFamilia }[] = [
  { valor: "IvaVenta", nombre: "IVA de venta", campo: "codigoIva" },
  { valor: "IvaCompra", nombre: "IVA de compra", campo: "codigoIvaCompra" },
  { valor: "Clase", nombre: "Clase", campo: "clase" },
  { valor: "SeVende", nombre: "Artículo de venta", campo: "seVende" },
  { valor: "SeCompra", nombre: "Artículo de compra", campo: "seCompra" },
  { valor: "ControlStock", nombre: "Control de stock", campo: "controlarStock" },
  { valor: "Trazabilidad", nombre: "Trazabilidad", campo: "seguimiento" },
  { valor: "VidaUtil", nombre: "Vida útil", campo: "vidaUtilDias" },
  { valor: "DiasMinimosVida", nombre: "Días mínimos al servir", campo: "diasMinimosVida" },
  { valor: "SalidaLotes", nombre: "Criterio de salida de lotes", campo: "salidaLotes" },
  { valor: "Proveedor", nombre: "Proveedor habitual", campo: "proveedorHabitualId" },
  { valor: "Intrastat", nombre: "Código de mercancía", campo: "codigoIntrastat" },
  { valor: "PaisOrigen", nombre: "País de origen", campo: "paisOrigen" },
];

export interface CambioDeFamilia { valor: ValorDeFamilia; antes: string | null; despues: string | null }
/** Respuesta de POST /familias/{id}/aplicar. */
export interface AplicacionFamilia {
  previsualizado: boolean;
  mirados: number;
  cambian: number;
  articulos: { id: string; codigo: string | null; nombre: string; cambios: CambioDeFamilia[] }[];
  omiten: number;
  omitidos: { id: string; codigo: string | null; nombre: string; motivo: string }[];
}

/** Un valor como se lee en pantalla: «Sí», «Por lote», el nombre del proveedor… */
export function textoValor(valor: ValorDeFamilia, guardado: string | number | boolean | null, proveedores: { id: string; nombre: string }[]): string {
  if (guardado === null || guardado === "") return "sin indicar";
  const texto = String(guardado);
  if (/^true$/i.test(texto)) return "Sí";
  if (/^false$/i.test(texto)) return "No";
  if (valor === "Clase") return nombreClase(texto as ClaseArticulo);
  if (valor === "Trazabilidad") return SEGUIMIENTOS.find((s) => s.valor === texto)?.nombre ?? texto;
  if (valor === "VidaUtil" || valor === "DiasMinimosVida") return `${texto} días`;
  if (valor === "SalidaLotes") return SALIDAS_LOTE.find((s) => s.valor === texto)?.nombre ?? texto;
  if (valor === "Proveedor") return proveedores.find((p) => p.id === texto)?.nombre ?? "otro proveedor";
  if (valor === "Intrastat") return codigoConEspacios(texto);
  return texto;
}

/** Los campos del formulario del artículo que salen de su familia (el IVA y el código se proponen aparte). */
function camposDe(valores: ValoresFamilia | undefined, unidad: string): Partial<FormularioArticulo> {
  const clase = valores?.clase ?? "Mercaderia";
  const servicio = clase === "Servicio";
  const conStock = !servicio && !!valores?.controlarStock;
  const conLote = conStock && !!valores?.seguimiento && valores.seguimiento !== "Ninguno";
  return {
    clase,
    unidad: valores?.unidad ?? unidad,
    seVende: valores?.seVende ?? true,
    seCompra: valores?.seCompra ?? true,
    controlarStock: conStock,
    seguimiento: conStock ? valores?.seguimiento ?? "Ninguno" : "Ninguno",
    vidaUtilDias: conLote ? porcentaje(valores?.vidaUtilDias) : "",
    diasMinimosVida: conLote ? porcentaje(valores?.diasMinimosVida) : "",
    salidaLotes: (conLote && valores?.salidaLotes) || "Caducidad",
    proveedorHabitualId: valores?.proveedorHabitualId ?? "",
    codigoIntrastat: servicio ? "" : valores?.codigoIntrastat ?? "",
    paisOrigen: servicio ? "" : valores?.paisOrigen ?? "",
  };
}

/**
 * El formulario de un artículo nuevo al ponerle otra familia: toma sus valores en lo que nadie ha tocado (lo que sigue como
 * lo dejó la familia anterior o como sale de serie) y conserva lo demás.
 */
export function conFamilia(form: FormularioArticulo, familiaId: string, antes: ValoresFamilia | undefined, despues: ValoresFamilia | undefined, unidad: string): FormularioArticulo {
  const previos = camposDe(antes, unidad);
  const nuevos = camposDe(despues, unidad);
  const cambios: Record<string, unknown> = {};
  for (const campo of Object.keys(nuevos) as (keyof FormularioArticulo)[]) {
    if (form[campo] === previos[campo]) cambios[campo] = nuevos[campo];
  }
  const f = { ...form, familiaId, ...cambios } as FormularioArticulo;
  if (f.clase === "Servicio") return { ...f, controlarStock: false, seguimiento: "Ninguno" };
  return f.controlarStock ? f : { ...f, seguimiento: "Ninguno" };
}

/** En qué se aparta un artículo de lo que fija su familia: qué cambiaría y cómo quedaría. El IVA se compara en su pestaña. */
export function diferenciasConFamilia(form: FormularioArticulo, valores: ValoresFamilia | undefined, proveedores: { id: string; nombre: string }[]) {
  if (!valores) return [];
  const servicio = (valores.clase ?? form.clase) === "Servicio";
  const conStock = !servicio && (valores.controlarStock ?? form.controlarStock);
  const seguimiento = conStock ? valores.seguimiento ?? form.seguimiento : "Ninguno";
  const deLotes = (v: unknown) => (seguimiento === "Ninguno" ? null : v);
  // Los días se escriben: en el formulario son texto.
  const dias = (n: number | null) => deLotes(n === null || n === undefined ? null : porcentaje(n));
  const deGenero = (v: unknown) => (servicio ? null : v);
  const filas: [string, ValorDeFamilia, keyof FormularioArticulo, unknown][] = [
    ["Clase", "Clase", "clase", valores.clase],
    ["Artículo de venta", "SeVende", "seVende", valores.seVende],
    ["Artículo de compra", "SeCompra", "seCompra", valores.seCompra],
    ["Control de stock", "ControlStock", "controlarStock", valores.controlarStock === null ? null : conStock],
    ["Trazabilidad", "Trazabilidad", "seguimiento", conStock ? valores.seguimiento : null],
    ["Vida útil", "VidaUtil", "vidaUtilDias", dias(valores.vidaUtilDias)],
    ["Días mínimos al servir", "DiasMinimosVida", "diasMinimosVida", dias(valores.diasMinimosVida)],
    ["Criterio de salida de lotes", "SalidaLotes", "salidaLotes", deLotes(valores.salidaLotes)],
    ["Proveedor habitual", "Proveedor", "proveedorHabitualId", valores.proveedorHabitualId],
    ["Código de mercancía", "Intrastat", "codigoIntrastat", deGenero(valores.codigoIntrastat)],
    ["País de origen", "PaisOrigen", "paisOrigen", deGenero(valores.paisOrigen)],
  ];
  return filas
    .filter(([, , campo, v]) => v !== null && v !== undefined && form[campo] !== v)
    .map(([nombre, valor, campo, v]) => ({ nombre, texto: textoValor(valor, v as string | boolean, proveedores), cambio: { [campo]: v } as Partial<FormularioArticulo> }));
}

/** El precio de venta que deja al menos ese margen (sobre la venta) con ese coste, a céntimos hacia arriba; por debajo de 1 €, con 4 decimales. */
export function precioConMargen(coste: number, margen: number): number {
  // A cuatro decimales antes de subir: 10,8300000001 es 10,83.
  const exacto = Math.round((coste / (1 - margen / 100)) * 10000) / 10000;
  return exacto < 1 ? exacto : Math.ceil(Math.round(exacto * 10000) / 100) / 100;
}

