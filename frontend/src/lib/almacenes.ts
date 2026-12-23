// Almacenes y sus ubicaciones: tipos de la API, qué almacén vale para cada cosa y los formularios de sus fichas.
import { api } from "./cliente";
import type { Almacen, Ubicacion } from "./movimientosStock";

export type TipoAlmacen = "Propio" | "Deposito" | "Movil" | "Transito";
export const TIPOS_ALMACEN: { valor: TipoAlmacen; nombre: string; ayuda: string }[] = [
  { valor: "Propio", nombre: "Local propio", ayuda: "" },
  { valor: "Deposito", nombre: "Depósito en un cliente o proveedor", ayuda: "La mercancía es de la empresa y la tiene otro." },
  { valor: "Movil", nombre: "Vehículo", ayuda: "Un camión o una furgoneta que lleva existencias." },
  { valor: "Transito", nombre: "En tránsito", ayuda: "Lo que va de un almacén a otro. Solo recibe traspasos y nada sale de aquí a un cliente." },
];
export const nombreTipoAlmacen = (t?: TipoAlmacen) => (t === "Deposito" ? "Depósito" : TIPOS_ALMACEN.find((x) => x.valor === t)?.nombre ?? "Local propio");

export interface Direccion { calle: string; codigoPostal: string; poblacion: string; provincia: string; pais: string }

/** Respuesta de GET /inventario/almacenes y /inventario/almacenes/{id}. */
export interface AlmacenCompleto extends Almacen {
  esCompartido: boolean;
  empresaId: string;
  tipo: TipoAlmacen;
  clienteId: string | null;
  proveedorId: string | null;
  /** Quién tiene la mercancía, en un depósito. */
  depositario: string | null;
  matricula: string | null;
  sirveVentas: boolean;
  direccion: Direccion;
  responsable: string | null;
  telefono: string | null;
  email: string | null;
  horario: string | null;
  ubicacionEntradaId: string | null;
  centroCosteId: string | null;
  /** La de sus existencias, si no van a la de cada artículo. */
  cuentaExistencias?: string | null;
  observaciones: string | null;
  bloqueado: boolean;
  motivoBloqueo: string | null;
  bloqueadoDesde: string | null;
  esPrincipal: boolean;
  /** De la empresa activa, y no de otra del grupo que lo comparte. */
  esPropio: boolean;
  ubicaciones: number;
  articulos: number;
}

const vale = (a: Almacen) => a.activo !== false;
/** Los que se pueden elegir para sacar, contar o traspasar: también uno bloqueado, que es como se vacía. */
export const almacenesEnUso = <A extends Almacen>(lista: A[]) => lista.filter(vale);
/** Los que admiten mercancía: ni bloqueados ni en tránsito, que solo recibe traspasos. */
export const almacenesDeEntrada = <A extends Almacen>(lista: A[]) => lista.filter((a) => vale(a) && !a.bloqueado && a.tipo !== "Transito");
/** A dónde se puede llevar algo con un traspaso. */
export const almacenesDeTraspaso = <A extends Almacen>(lista: A[]) => lista.filter((a) => vale(a) && !a.bloqueado);
/** El principal de la empresa si está en la lista; si no, el primero. */
export const almacenDePartida = (lista: Almacen[]) => (lista.find((a) => a.esPrincipal) ?? lista[0])?.id ?? "";
/** «Nave 2 (bloqueado)»: en una lista de la que se puede sacar, para que no sorprenda. */
export const textoAlmacen = (a: Almacen) => (a.bloqueado ? `${a.nombre} (bloqueado)` : a.nombre);

/** Los almacenes de la empresa que siguen en uso; vacío si no se pueden leer. */
export const leerAlmacenes = (): Promise<Almacen[]> =>
  api.get<Almacen[]>("/inventario/almacenes").then((l) => (Array.isArray(l) ? almacenesEnUso(l) : [])).catch(() => []);

// ------------------------------------------------------------------ Formulario del almacén
export interface FormularioAlmacen {
  codigo: string;
  nombre: string;
  tipo: TipoAlmacen;
  /** Quién tiene la mercancía de un depósito: «cliente» o «proveedor», y cuál. */
  deposito: "cliente" | "proveedor";
  depositarioId: string;
  depositario: string;
  matricula: string;
  sirveVentas: boolean;
  esCompartido: boolean;
  direccion: Direccion;
  responsable: string;
  telefono: string;
  email: string;
  horario: string;
  ubicacionEntradaId: string;
  centroCosteId: string;
  cuentaExistencias: string;
  observaciones: string;
}

const SIN_DIRECCION: Direccion = { calle: "", codigoPostal: "", poblacion: "", provincia: "", pais: "ES" };

export const formularioAlmacenVacio = (): FormularioAlmacen => ({
  codigo: "", nombre: "", tipo: "Propio", deposito: "cliente", depositarioId: "", depositario: "", matricula: "", sirveVentas: true, esCompartido: false,
  direccion: SIN_DIRECCION, responsable: "", telefono: "", email: "", horario: "", ubicacionEntradaId: "", centroCosteId: "", cuentaExistencias: "", observaciones: "",
});

export const formularioAlmacenDe = (a: AlmacenCompleto): FormularioAlmacen => ({
  codigo: a.codigo, nombre: a.nombre, tipo: a.tipo ?? "Propio", deposito: a.proveedorId ? "proveedor" : "cliente", depositarioId: a.clienteId ?? a.proveedorId ?? "",
  depositario: a.depositario ?? "", matricula: a.matricula ?? "", sirveVentas: a.sirveVentas !== false, esCompartido: a.esCompartido,
  direccion: { ...SIN_DIRECCION, ...a.direccion, pais: a.direccion?.pais || "ES" }, responsable: a.responsable ?? "", telefono: a.telefono ?? "", email: a.email ?? "",
  horario: a.horario ?? "", ubicacionEntradaId: a.ubicacionEntradaId ?? "", centroCosteId: a.centroCosteId ?? "", cuentaExistencias: a.cuentaExistencias ?? "", observaciones: a.observaciones ?? "",
});

const texto = (t: string) => t.trim() || null;

/** Cuerpo de POST/PUT /inventario/almacenes. Lanza un Error con el motivo si algo no vale. */
export function cuerpoAlmacen(f: FormularioAlmacen) {
  if (!f.codigo.trim()) throw new Error("El almacén necesita un código.");
  if (!f.nombre.trim()) throw new Error("El almacén necesita un nombre.");
  const deposito = f.tipo === "Deposito";
  if (deposito && !f.depositarioId) throw new Error(`Indica qué ${f.deposito} tiene la mercancía.`);
  return {
    codigo: f.codigo.trim(), nombre: f.nombre.trim(), tipo: f.tipo,
    clienteId: deposito && f.deposito === "cliente" ? f.depositarioId : null,
    proveedorId: deposito && f.deposito === "proveedor" ? f.depositarioId : null,
    matricula: f.tipo === "Movil" ? texto(f.matricula) : null,
    sirveVentas: f.tipo !== "Transito" && f.sirveVentas,
    direccion: f.direccion, responsable: texto(f.responsable), telefono: texto(f.telefono), email: texto(f.email), horario: texto(f.horario),
    ubicacionEntradaId: f.ubicacionEntradaId || null, centroCosteId: f.centroCosteId || null, cuentaExistencias: texto(f.cuentaExistencias), observaciones: texto(f.observaciones),
  };
}

/** Pestaña en la que se corrige un error de la API al guardar un almacén. */
export const pestanaDeAlmacen = (codigo?: string) =>
  codigo?.startsWith("contacto.") || codigo?.startsWith("direccion.") ? "contacto" : codigo === "almacen.ubicacion_entrada" || codigo === "almacen.cuenta_existencias" || codigo?.startsWith("centro") ? "uso" : "datos";

// ------------------------------------------------------------------ Ubicaciones
export type TipoUbicacion = "Almacenaje" | "Picking" | "Recepcion" | "Expedicion" | "Cuarentena" | "Devoluciones";
export const TIPOS_UBICACION: { id: TipoUbicacion; nombre: string }[] = [
  { id: "Almacenaje", nombre: "Almacenaje" }, { id: "Picking", nombre: "Preparación" }, { id: "Recepcion", nombre: "Recepción" },
  { id: "Expedicion", nombre: "Expedición" }, { id: "Cuarentena", nombre: "Cuarentena" }, { id: "Devoluciones", nombre: "Devoluciones" },
];
export const AYUDA_UBICACION: Record<TipoUbicacion, string> = {
  Almacenaje: "", Picking: "Al servir se coge primero de aquí.", Recepcion: "", Expedicion: "",
  Cuarentena: "Lo que hay aquí ni se sirve ni se reserva.", Devoluciones: "Lo que hay aquí ni se sirve ni se reserva.",
};
export const nombreTipoUbicacion = (t?: TipoUbicacion) => TIPOS_UBICACION.find((x) => x.id === t)?.nombre ?? "Almacenaje";

export interface UbicacionCompleta extends Ubicacion {
  tipo: TipoUbicacion;
  zona: string | null;
  pasillo: string | null;
  estanteria: string | null;
  altura: string | null;
  hueco: string | null;
  ordenPicking: number | null;
  cargaMaximaKg: number | null;
  capacidadPales: number | null;
  volumenM3: number | null;
  observaciones: string | null;
  activa: boolean;
  bloqueada: boolean;
  motivoBloqueo: string | null;
  bloqueadaDesde: string | null;
}
/** Una ubicación con lo que tiene (GET /inventario/almacenes/{id}/ubicaciones). */
export interface UbicacionOcupada { ubicacion: UbicacionCompleta; articulos: number; kilos: number; metros: number; sobrecargada: boolean }
/** Lo que hay de un artículo en un sitio (GET /inventario/almacenes/{id}/contenido). */
export interface ContenidoAlmacen {
  productoId: string; referencia: string | null; articulo: string; unidad: string | null; ubicacionId: string | null; ubicacion: string | null;
  lote: string | null; caducidad: string | null; cantidad: number; retenido: string | null;
  /** La ficha del lote. */
  loteId?: string | null;
}

/** Lo que tienen en común varias ubicaciones de una serie, y una sola. */
export interface ComunesUbicacion { tipo: TipoUbicacion; cargaMaximaKg: string; capacidadPales: string; volumenM3: string; observaciones: string }
export interface FormularioUbicacion extends ComunesUbicacion {
  codigo: string; nombre: string; zona: string; pasillo: string; estanteria: string; altura: string; hueco: string; ordenPicking: string;
}
const COMUNES: ComunesUbicacion = { tipo: "Almacenaje", cargaMaximaKg: "", capacidadPales: "", volumenM3: "", observaciones: "" };
const escrito = (n: number | null | undefined) => (n == null ? "" : String(n).replace(".", ","));

export const formularioUbicacionDe = (u: UbicacionCompleta | null): FormularioUbicacion => ({
  tipo: u?.tipo ?? "Almacenaje", cargaMaximaKg: escrito(u?.cargaMaximaKg), capacidadPales: escrito(u?.capacidadPales), volumenM3: escrito(u?.volumenM3), observaciones: u?.observaciones ?? "",
  codigo: u?.codigo ?? "", nombre: u && u.nombre !== u.codigo ? u.nombre ?? "" : "", zona: u?.zona ?? "", pasillo: u?.pasillo ?? "", estanteria: u?.estanteria ?? "",
  altura: u?.altura ?? "", hueco: u?.hueco ?? "", ordenPicking: escrito(u?.ordenPicking),
});

/** Un número escrito con coma o punto; null si está vacío. */
function numero(t: string, que: string): number | null {
  if (!t.trim()) return null;
  const n = Number(t.trim().replace(",", "."));
  if (!Number.isFinite(n) || n < 0) throw new Error(`${que} no es un número válido.`);
  return n;
}
const cuerpoComunes = (f: ComunesUbicacion) => ({
  tipo: f.tipo, cargaMaximaKg: numero(f.cargaMaximaKg, "La carga máxima"), capacidadPales: numero(f.capacidadPales, "Los palés que caben"),
  volumenM3: numero(f.volumenM3, "El volumen"), observaciones: texto(f.observaciones),
});
function orden(t: string): number | null {
  const n = numero(t, "El orden de recorrido");
  if (n !== null && !Number.isInteger(n)) throw new Error("El orden de recorrido es un número entero.");
  return n;
}

/** Cuerpo de POST/PUT /inventario/ubicaciones. */
export function cuerpoUbicacion(f: FormularioUbicacion) {
  if (!f.codigo.trim()) throw new Error("La ubicación necesita un código.");
  return {
    codigo: f.codigo.trim(), nombre: f.nombre.trim() || f.codigo.trim(), zona: texto(f.zona), pasillo: texto(f.pasillo), estanteria: texto(f.estanteria), altura: texto(f.altura),
    hueco: texto(f.hueco), ordenPicking: orden(f.ordenPicking), ...cuerpoComunes(f),
  };
}

/** Varias ubicaciones de una vez: cada parte es una lista («1-4», «A-F», «01,03»). */
export interface FormularioSerie extends ComunesUbicacion { zona: string; pasillos: string; estanterias: string; alturas: string; huecos: string; separador: string; ordenDesde: string }
export const formularioSerieVacio = (): FormularioSerie => ({ ...COMUNES, zona: "", pasillos: "", estanterias: "", alturas: "", huecos: "", separador: "-", ordenDesde: "" });
/** Respuesta de POST /inventario/almacenes/{id}/ubicaciones/serie. */
export interface SerieUbicaciones { nuevas: string[]; existentes: string[]; aplicada: boolean }

export const serieEscrita = (f: FormularioSerie) => [f.zona, f.pasillos, f.estanterias, f.alturas, f.huecos].some((t) => t.trim());
export const cuerpoSerie = (f: FormularioSerie, previsualizar: boolean) => ({
  patron: { zona: texto(f.zona), pasillos: texto(f.pasillos), estanterias: texto(f.estanterias), alturas: texto(f.alturas), huecos: texto(f.huecos), separador: f.separador },
  comunes: cuerpoComunes(f), ordenDesde: orden(f.ordenDesde), previsualizar,
});

export type AccionUbicaciones = "Bloquear" | "Desbloquear" | "Activar" | "Desactivar" | "Eliminar";
export const cuantasUbicaciones = (n: number) => `${n.toLocaleString("es-ES")} ${n === 1 ? "ubicación" : "ubicaciones"}`;
