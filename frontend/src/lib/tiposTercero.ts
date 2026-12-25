// Tipos de cliente/proveedor: tipos de la API, ámbitos y el formulario de la ficha.

export type AmbitoTipo = "Cliente" | "Proveedor" | "Ambos";

export const AMBITOS_TIPO: { valor: AmbitoTipo; etiqueta: string }[] = [
  { valor: "Cliente", etiqueta: "Solo clientes" },
  { valor: "Proveedor", etiqueta: "Solo proveedores" },
  { valor: "Ambos", etiqueta: "Clientes y proveedores" },
];

export const nombreAmbito = (a: string) => AMBITOS_TIPO.find((x) => x.valor === a)?.etiqueta ?? a;

/** Respuesta de GET /tipos-tercero y /tipos-tercero/{id}. */
export interface TipoTercero {
  id: string;
  codigo: string | null;
  nombre: string;
  ambito: AmbitoTipo;
  activo: boolean;
  observaciones: string | null;
  /** Clientes del grupo que lo llevan. */
  clientes: number;
  /** Proveedores y acreedores del grupo que lo llevan. */
  proveedores: number;
  creadoEn: string;
  actualizadoEn: string;
}

export interface TerceroDeTipo {
  id: string;
  codigo: string | null;
  nombre: string;
  nifFiscal: string | null;
  activo: boolean;
  esAcreedor: boolean;
}

/** Reglas de contabilización y cargos por defecto de una empresa del grupo que guardan el tipo. */
export interface UsoTipoFuera {
  origen: "regla_venta" | "regla_compra" | "cargo_defecto" | "concepto_compra";
  descripcion: string;
  empresa: string;
  cantidad: number;
}

/** Respuesta de GET /tipos-tercero/{id}/uso. */
export interface UsoTipoTercero {
  clientes: TerceroDeTipo[];
  proveedores: TerceroDeTipo[];
  otros: UsoTipoFuera[];
}

export interface FormularioTipo {
  codigo: string;
  nombre: string;
  ambito: AmbitoTipo;
  observaciones: string;
  activo: boolean;
}

export const LONGITUD_CODIGO = 10;
export const LONGITUD_NOMBRE = 80;
export const LONGITUD_OBSERVACIONES = 500;

export const formularioTipoVacio = (): FormularioTipo => ({ codigo: "", nombre: "", ambito: "Cliente", observaciones: "", activo: true });

export const formularioTipoDe = (t: TipoTercero): FormularioTipo => ({
  codigo: t.codigo ?? "",
  nombre: t.nombre,
  ambito: t.ambito,
  observaciones: t.observaciones ?? "",
  activo: t.activo,
});

/** Cuerpo de POST/PUT /tipos-tercero; lanza un error con el motivo si algo no vale. */
export function cuerpoTipo(f: FormularioTipo) {
  const nombre = f.nombre.trim();
  if (!nombre) throw new Error("El tipo necesita un nombre.");
  const codigo = f.codigo.trim();
  if (/\s/.test(codigo)) throw new Error("El código del tipo no admite espacios.");
  return {
    codigo: codigo || null,
    nombre,
    ambito: f.ambito,
    observaciones: f.observaciones.trim() || null,
    activo: f.activo,
  };
}

/** ¿Deja el ámbito nuevo fuera a un lado que ya lleva el tipo? Devuelve el motivo, o null si se puede. */
export function ambitoBloqueado(tipo: TipoTercero, nuevo: AmbitoTipo, uso: UsoTipoTercero | null): string | null {
  const otros = uso?.otros ?? [];
  const usanClientes = (uso ? uso.clientes.length : tipo.clientes) > 0 || otros.some((o) => o.origen !== "regla_compra");
  const usanProveedores = (uso ? uso.proveedores.length : tipo.proveedores) > 0 || otros.some((o) => o.origen === "regla_compra");
  if (nuevo === "Proveedor" && usanClientes) return "Asignado a clientes, reglas de ventas o conceptos adicionales: no se puede quitar el uso en clientes.";
  if (nuevo === "Cliente" && usanProveedores) return "Asignado a proveedores o reglas de compras: no se puede quitar el uso en proveedores.";
  return null;
}

const plural = (n: number, uno: string, varios: string) => `${n} ${n === 1 ? uno : varios}`;

/** «a», «a y b», «a, b y c» (sin los vacíos). */
export function enumerar(partes: string[]) {
  const p = partes.filter(Boolean);
  return p.length <= 1 ? (p[0] ?? "") : `${p.slice(0, -1).join(", ")} y ${p[p.length - 1]}`;
}

/** [«3 clientes», «1 proveedor»], sin los que no hay. */
export const partesTerceros = (clientes: number, proveedores: number) =>
  [clientes ? plural(clientes, "cliente", "clientes") : "", proveedores ? plural(proveedores, "proveedor", "proveedores") : ""].filter(Boolean);

/** «3 clientes y 1 proveedor»; vacío si nadie lo lleva. */
export const describirTerceros = (clientes: number, proveedores: number) => enumerar(partesTerceros(clientes, proveedores));

/** El verbo va en singular con un solo tercero (o ninguno): «1 proveedor pasa», «1 cliente y 1 proveedor pasan». */
export const verboTerceros = (clientes: number, proveedores: number, singular: string, plural: string) =>
  clientes + proveedores <= 1 ? singular : plural;

/** «Lo lleva 1 proveedor», «Lo llevan 2 clientes y 1 proveedor»; vacío si nadie lo lleva. */
export function quienLoLleva(clientes: number, proveedores: number) {
  const terceros = describirTerceros(clientes, proveedores);
  return terceros ? `${verboTerceros(clientes, proveedores, "Asignado a", "Asignado a")} ${terceros}` : "";
}
