// Comercial (vendedor de la casa o agente externo) tal como lo devuelve la API (ComercialDto) y la lógica de su ficha
// que no depende de la pantalla: formulario ↔ cuerpo de la petición y validaciones previas al guardado.
import type { Devengo } from "./comisiones";

/** Clase de comercial (enum TipoComercial de la API). */
export type TipoComercial = "Vendedor" | "Agente";

export const TIPOS_COMERCIAL: { valor: TipoComercial; nombre: string; ayuda: string }[] = [
  { valor: "Vendedor", nombre: "Vendedor de la empresa", ayuda: "Empleado: comisión informativa para la nómina." },
  { valor: "Agente", nombre: "Agente externo (comisionista)", ayuda: "Factura las comisiones como acreedor, con IVA y retención." },
];

/** Comisión particular pactada para un cliente, una familia (y sus subfamilias) o un cliente en una familia. */
export interface ComisionComercial {
  id: string;
  clienteId: string | null;
  cliente: string | null;
  familiaId: string | null;
  familia: string | null;
  porcentaje: number;
}

export interface Comercial {
  id: string;
  codigo: string | null;
  nombre: string;
  nifFiscal: string | null;
  sujetoId: string | null;
  tipo: TipoComercial;
  email: string | null;
  calle: string | null;
  codigoPostal: string | null;
  poblacion: string | null;
  provincia: string | null;
  pais: string;
  comisionPorcentaje: number;
  /** Cuándo gana la comisión: al facturar o al cobrar (lo que se le liquida). */
  devengo?: Devengo;
  responsableId: string | null;
  responsable: string | null;
  proveedorId: string | null;
  proveedor: string | null;
  observaciones: string | null;
  activo: boolean;
  fechaBaja: string | null;
  creadoEn: string | null;
  actualizadoEn: string | null;
  numClientes: number;
  comisiones: ComisionComercial[];
}

/** Cliente que atiende un comercial (GET /comerciales/{id}/clientes). */
export interface ClienteDeComercial {
  id: string;
  codigo: string | null;
  nombre: string;
  nombreComercial: string | null;
  poblacion: string | null;
  activo: boolean;
}

/** Regla de comisión en edición (los controles trabajan con texto). */
export interface FilaComision {
  clave: string;
  clienteId: string;
  familiaId: string;
  porcentaje: string;
}

export interface FormularioComercial {
  codigo: string;
  nombre: string;
  nifFiscal: string;
  pais: string;
  tipo: TipoComercial;
  email: string;
  calle: string;
  codigoPostal: string;
  poblacion: string;
  provincia: string;
  comisionPorcentaje: string;
  devengo: Devengo;
  responsableId: string;
  proveedorId: string;
  observaciones: string;
  comisiones: FilaComision[];
}

let contador = 0;
export const nuevaClave = () => `c${++contador}`;

export const formularioVacio = (): FormularioComercial => ({
  codigo: "", nombre: "", nifFiscal: "", pais: "ES", tipo: "Vendedor", email: "", calle: "", codigoPostal: "", poblacion: "", provincia: "",
  comisionPorcentaje: "0", devengo: "AlFacturar", responsableId: "", proveedorId: "", observaciones: "", comisiones: [],
});

const conComa = (n: number) => String(n).replace(".", ",");

export function formularioDe(c: Comercial): FormularioComercial {
  return {
    codigo: c.codigo ?? "",
    nombre: c.nombre,
    nifFiscal: c.nifFiscal ?? "",
    pais: c.pais || "ES",
    tipo: c.tipo ?? "Vendedor",
    email: c.email ?? "",
    calle: c.calle ?? "",
    codigoPostal: c.codigoPostal ?? "",
    poblacion: c.poblacion ?? "",
    provincia: c.provincia ?? "",
    comisionPorcentaje: conComa(c.comisionPorcentaje ?? 0),
    devengo: c.devengo ?? "AlFacturar",
    responsableId: c.responsableId ?? "",
    proveedorId: c.proveedorId ?? "",
    observaciones: c.observaciones ?? "",
    comisiones: (c.comisiones ?? []).map((r) => ({ clave: r.id, clienteId: r.clienteId ?? "", familiaId: r.familiaId ?? "", porcentaje: conComa(r.porcentaje) })),
  };
}

/** Error de validación de la ficha con la pestaña en la que se corrige. */
export class ErrorComercial extends Error {
  constructor(message: string, public readonly pestana: string) {
    super(message);
    this.name = "ErrorComercial";
  }
}

const numero = (v: string) => Number(v.trim().replace(",", "."));
const texto = (v: string) => (v.trim() === "" ? null : v.trim());
const ref = (v: string) => (v === "" ? null : v);

function porcentaje(v: string, que: string, pestana: string): number {
  const n = numero(v === "" ? "0" : v);
  if (Number.isNaN(n) || n < 0 || n > 100) throw new ErrorComercial(`${que}: el porcentaje va de 0 a 100 %.`, pestana);
  return Math.round(n * 100) / 100;
}

/**
 * Cuerpo de alta o modificación (DatosComercial). Lanza ErrorComercial si algo no es válido: comisiones fuera de
 * 0–100 %, una regla sin cliente ni familia o dos reglas para lo mismo, o un acreedor en un vendedor de la casa.
 */
export function cuerpoComercial(f: FormularioComercial) {
  if (!f.nombre.trim()) throw new ErrorComercial("Indica el nombre y apellidos o la razón social del comercial.", "datos");
  const general = porcentaje(f.comisionPorcentaje, "Comisión general", "datos");
  const vistas = new Set<string>();
  const comisiones = f.comisiones.map((r, i) => {
    if (!r.clienteId && !r.familiaId) throw new ErrorComercial(`Comisión particular ${i + 1}: selecciona el cliente, la familia o ambos.`, "comisiones");
    const clave = `${r.clienteId}|${r.familiaId}`;
    if (vistas.has(clave)) throw new ErrorComercial(`Comisión particular ${i + 1}: ya hay otra para el mismo cliente y familia.`, "comisiones");
    vistas.add(clave);
    return { clienteId: ref(r.clienteId), familiaId: ref(r.familiaId), porcentaje: porcentaje(r.porcentaje, `Comisión particular ${i + 1}`, "comisiones") };
  });
  return {
    codigo: texto(f.codigo),
    nombre: f.nombre.trim(),
    nifFiscal: texto(f.nifFiscal),
    pais: texto(f.pais) ?? "ES",
    tipo: f.tipo,
    email: texto(f.email),
    calle: texto(f.calle),
    codigoPostal: texto(f.codigoPostal),
    poblacion: texto(f.poblacion),
    provincia: texto(f.provincia),
    comisionPorcentaje: general,
    devengo: f.devengo,
    responsableId: ref(f.responsableId),
    // Solo un agente factura sus comisiones: un vendedor de la casa no tiene ficha de acreedor.
    proveedorId: f.tipo === "Agente" ? ref(f.proveedorId) : null,
    observaciones: f.observaciones.trim() === "" ? null : f.observaciones,
    comisiones,
  };
}

/** Qué regla es: «Cliente y familia», «Cliente» o «Familia» (gana la más concreta). */
export function ambitoRegla(r: { clienteId: string; familiaId: string }): string {
  if (r.clienteId && r.familiaId) return "Cliente en la familia";
  if (r.clienteId) return "Todas las ventas del cliente";
  if (r.familiaId) return "La familia y sus subfamilias";
  return "Sin ámbito";
}
