/** Régimen de IVA del agricultor en lo que vende a la empresa. */
export type RegimenAgricultor = "Reagp" | "General";

/** Agricultor o socio tal como lo devuelve la API (su IBAN es el de su cuenta predeterminada para pagos). */
export interface Agricultor {
  id: string;
  nombre: string;
  nombreComercial?: string | null;
  codigo: string | null;
  nifFiscal: string | null;
  email: string | null;
  calle: string;
  codigoPostal: string;
  poblacion: string;
  provincia: string;
  pais: string;
  porcentajeIrpfDefecto: number;
  iban: string | null;
  esSocio: boolean;
  numeroSocio: string | null;
  fechaAlta: string | null;
  actividadNegocioId: string | null;
  activo: boolean;
  sujetoId?: string | null;
  creadoEn?: string | null;
  actualizadoEn?: string | null;
  regimen?: RegimenAgricultor;
  codigoImpuesto?: string | null;
  claveRetencion?: string | null;
  autofacturacionDesde?: string | null;
  /** Ficha de proveedor con la que se le compra (su parte fiscal se lleva desde aquí). */
  proveedorId?: string | null;
  proveedorCodigo?: string | null;
  proveedorNombre?: string | null;
  proveedorActivo?: boolean | null;
  fechaBajaSocio?: string | null;
  observaciones?: string | null;
  fechaBaja?: string | null;
}

export const REGIMENES_AGRICULTOR: ReadonlyArray<{ valor: RegimenAgricultor; nombre: string; corto: string }> = [
  { valor: "Reagp", nombre: "Régimen especial de la agricultura (REAGP)", corto: "REAGP" },
  { valor: "General", nombre: "Régimen general (repercute IVA)", corto: "General" },
];

/** Claves de retención de las actividades agrarias (subclaves H del 190) y su porcentaje (art. 95 RIRPF). */
export const CLAVES_AGRARIAS: ReadonlyArray<{ codigo: string; nombre: string; porcentaje: number }> = [
  { codigo: "H01", nombre: "Actividad agrícola o ganadera", porcentaje: 2 },
  { codigo: "H02", nombre: "Engorde de porcino y avicultura", porcentaje: 1 },
  { codigo: "H03", nombre: "Actividad forestal", porcentaje: 2 },
  { codigo: "H04", nombre: "Actividades en módulos", porcentaje: 1 },
];

/** Porcentaje de retención de una clave agraria (0 si no lo es). */
export function porcentajeDeClave(codigo: string | null | undefined): number {
  return CLAVES_AGRARIAS.find((c) => c.codigo === codigo)?.porcentaje ?? 0;
}

/** Clases del catálogo de IVA que admite su régimen: la compensación en el REAGP; un IVA ordinario en el general. */
export function clasesIvaAgricultor(regimen: RegimenAgricultor): string[] {
  return regimen === "Reagp" ? ["AgriculturaCompensacion"] : ["Ordinario", "CriterioCaja"];
}

/** Impuesto que el servidor propone al régimen si no se elige otro. */
export function impuestoPropuesto(regimen: RegimenAgricultor): string {
  return regimen === "Reagp" ? "REAGP12" : "IVA4";
}

/**
 * Sociedades mercantiles (A, B, C, D), cooperativas (F) y SAT (V) no pueden estar en el REAGP (art. 124.Dos LIVA):
 * con un NIF así se propone el régimen general.
 */
export function excluidoDelReagp(nif: string | null | undefined): boolean {
  let limpio = (nif ?? "").trim().toUpperCase();
  if (limpio.length > 9 && limpio.startsWith("ES")) limpio = limpio.slice(2);
  return limpio.length > 0 && "ABCDFV".includes(limpio[0]);
}

/** El REAGP es de la península y Baleares: fuera de España, Canarias, Ceuta y Melilla no cabe. */
export function fueraDelTerritorioReagp(pais: string | null | undefined, codigoPostal: string | null | undefined): boolean {
  const p = (pais ?? "").trim().toUpperCase();
  if (p !== "" && p !== "ES") return true;
  return ["35", "38", "51", "52"].includes((codigoPostal ?? "").trim().slice(0, 2));
}

export function nombreRegimenAgricultor(regimen: RegimenAgricultor | null | undefined): string {
  return REGIMENES_AGRICULTOR.find((r) => r.valor === regimen)?.corto ?? "REAGP";
}
