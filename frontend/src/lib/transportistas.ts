// Transportista (agencia, transporte por carretera o medios propios) tal como lo devuelve la API (TransportistaDto) y
// la lógica de su ficha que no depende de la pantalla: formulario ↔ cuerpo de la petición y validaciones previas.

/** Clase de transportista (enum TipoTransportista de la API). */
export type TipoTransportista = "Agencia" | "Carretera" | "Propio";

export const TIPOS_TRANSPORTISTA: { valor: TipoTransportista; nombre: string; ayuda: string }[] = [
  { valor: "Agencia", nombre: "Agencia o paquetería", ayuda: "Recoge y entrega con sus medios; factura los portes por envío." },
  { valor: "Carretera", nombre: "Transporte por carretera", ayuda: "Empresa o autónomo con camión: carga completa o grupaje." },
  { valor: "Propio", nombre: "Medios propios", ayuda: "Camiones de la empresa: nadie factura los portes." },
];

/** Clase de vehículo (enum TipoVehiculo de la API). */
export type TipoVehiculo = "Furgoneta" | "Rigido" | "Tractora" | "Semirremolque" | "Remolque";

export const TIPOS_VEHICULO: { valor: TipoVehiculo; nombre: string }[] = [
  { valor: "Furgoneta", nombre: "Furgoneta" },
  { valor: "Rigido", nombre: "Camión rígido" },
  { valor: "Tractora", nombre: "Cabeza tractora" },
  { valor: "Semirremolque", nombre: "Semirremolque" },
  { valor: "Remolque", nombre: "Remolque" },
];

export const nombreTipoTransportista = (t: TipoTransportista) => TIPOS_TRANSPORTISTA.find((x) => x.valor === t)?.nombre ?? t;
export const nombreTipoVehiculo = (t: TipoVehiculo) => TIPOS_VEHICULO.find((x) => x.valor === t)?.nombre ?? t;

export interface VehiculoTransportista {
  id: string;
  matricula: string;
  tipo: TipoVehiculo;
  marcaModelo: string | null;
  taraKg: number | null;
  mmaKg: number | null;
  cargaUtilKg: number | null;
  refrigerado: boolean;
  /** Paneles naranja, extintores y equipo de emergencia para mercancías peligrosas. */
  equipoAdr: boolean;
  activo: boolean;
}

export interface ConductorTransportista {
  id: string;
  nombre: string;
  documento: string | null;
  telefono: string | null;
  permiso: string | null;
  /** Último día en que vale su certificado ADR; null si no tiene. */
  adrHasta: string | null;
  activo: boolean;
}

export interface Transportista {
  id: string;
  codigo: string | null;
  nombre: string;
  nifFiscal: string | null;
  sujetoId: string | null;
  tipo: TipoTransportista;
  /** Teléfono de tráfico: al que se llama para encargar un transporte. */
  telefono: string | null;
  /** Email de tráfico: al que se envían los encargos y las cartas de porte. */
  email: string | null;
  calle: string | null;
  codigoPostal: string | null;
  poblacion: string | null;
  provincia: string | null;
  pais: string;
  /** Autorización de transporte (tarjeta MDP/MDL o licencia comunitaria). */
  autorizacion: string | null;
  /** Ficha de acreedor que factura sus portes. */
  proveedorId: string | null;
  proveedor: string | null;
  observaciones: string | null;
  activo: boolean;
  fechaBaja: string | null;
  creadoEn: string | null;
  actualizadoEn: string | null;
  vehiculos: VehiculoTransportista[];
  conductores: ConductorTransportista[];
  /** Rutas de reparto que cubre. */
  rutas: number;
  /** Clientes y proveedores que lo tienen como habitual. */
  clientes: number;
  proveedores: number;
}

/** Ruta que cubre (GET /transportistas/{id}/uso). */
export interface RutaDeTransportista {
  id: string;
  codigo: string | null;
  nombre: string;
  diasTexto: string;
  activa: boolean;
}

/** Cliente o proveedor que lo tiene como transportista habitual. */
export interface TerceroDeTransportista {
  id: string;
  codigo: string | null;
  nombre: string;
  poblacion: string | null;
  activo: boolean;
}

export interface UsoTransportista {
  rutas: RutaDeTransportista[];
  clientes: TerceroDeTransportista[];
  proveedores: TerceroDeTransportista[];
}

/** Vehículo en edición (los controles trabajan con texto). */
export interface FilaVehiculo {
  clave: string;
  id: string | null;
  matricula: string;
  tipo: TipoVehiculo;
  marcaModelo: string;
  taraKg: string;
  mmaKg: string;
  refrigerado: boolean;
  equipoAdr: boolean;
  activo: boolean;
}

/** Conductor en edición. */
export interface FilaConductor {
  clave: string;
  id: string | null;
  nombre: string;
  documento: string;
  telefono: string;
  permiso: string;
  adrHasta: string;
  activo: boolean;
}

export interface FormularioTransportista {
  codigo: string;
  nombre: string;
  nifFiscal: string;
  pais: string;
  tipo: TipoTransportista;
  telefono: string;
  email: string;
  calle: string;
  codigoPostal: string;
  poblacion: string;
  provincia: string;
  autorizacion: string;
  proveedorId: string;
  observaciones: string;
  vehiculos: FilaVehiculo[];
  conductores: FilaConductor[];
}

let contador = 0;
export const nuevaClave = () => `t${++contador}`;

export const vehiculoVacio = (tipo: TipoVehiculo = "Rigido"): FilaVehiculo => ({
  clave: nuevaClave(), id: null, matricula: "", tipo, marcaModelo: "", taraKg: "", mmaKg: "", refrigerado: false, equipoAdr: false, activo: true,
});

export const conductorVacio = (): FilaConductor => ({ clave: nuevaClave(), id: null, nombre: "", documento: "", telefono: "", permiso: "", adrHasta: "", activo: true });

export const formularioVacio = (): FormularioTransportista => ({
  codigo: "", nombre: "", nifFiscal: "", pais: "ES", tipo: "Carretera", telefono: "", email: "", calle: "", codigoPostal: "", poblacion: "", provincia: "",
  autorizacion: "", proveedorId: "", observaciones: "", vehiculos: [], conductores: [],
});

const kg = (n: number | null) => (n == null ? "" : String(n));

export function formularioDe(t: Transportista): FormularioTransportista {
  return {
    codigo: t.codigo ?? "",
    nombre: t.nombre,
    nifFiscal: t.nifFiscal ?? "",
    pais: t.pais || "ES",
    tipo: t.tipo ?? "Carretera",
    telefono: t.telefono ?? "",
    email: t.email ?? "",
    calle: t.calle ?? "",
    codigoPostal: t.codigoPostal ?? "",
    poblacion: t.poblacion ?? "",
    provincia: t.provincia ?? "",
    autorizacion: t.autorizacion ?? "",
    proveedorId: t.proveedorId ?? "",
    observaciones: t.observaciones ?? "",
    vehiculos: (t.vehiculos ?? []).map((v) => ({
      clave: v.id, id: v.id, matricula: v.matricula, tipo: v.tipo, marcaModelo: v.marcaModelo ?? "", taraKg: kg(v.taraKg), mmaKg: kg(v.mmaKg),
      refrigerado: v.refrigerado, equipoAdr: v.equipoAdr, activo: v.activo,
    })),
    conductores: (t.conductores ?? []).map((c) => ({
      clave: c.id, id: c.id, nombre: c.nombre, documento: c.documento ?? "", telefono: c.telefono ?? "", permiso: c.permiso ?? "", adrHasta: c.adrHasta ?? "", activo: c.activo,
    })),
  };
}

/** Error de validación de la ficha con la pestaña en la que se corrige. */
export class ErrorTransportista extends Error {
  constructor(message: string, public readonly pestana: string) {
    super(message);
    this.name = "ErrorTransportista";
  }
}

const texto = (v: string) => (v.trim() === "" ? null : v.trim());
const ref = (v: string) => (v === "" ? null : v);

/** Matrícula como la guarda la API: mayúsculas, sin espacios, guiones ni puntos. */
export const normalizarMatricula = (m: string) => m.replace(/[^0-9a-zA-Z]/g, "").toUpperCase();

function peso(v: string, que: string): number | null {
  const limpio = v.trim().replace(/\./g, "");
  if (limpio === "") return null;
  const n = Number(limpio.replace(",", "."));
  if (!Number.isInteger(n) || n < 0 || n > 100000) throw new ErrorTransportista(`${que}: en kg enteros, de 0 a 100.000.`, "vehiculos");
  return n;
}

/**
 * Cuerpo de alta o modificación (DatosTransportista). Lanza ErrorTransportista si algo no es válido: sin nombre, un
 * vehículo sin matrícula o repetido, la MMA por debajo de la tara, o un conductor sin nombre.
 */
export function cuerpoTransportista(f: FormularioTransportista) {
  if (!f.nombre.trim()) throw new ErrorTransportista("Indica la razón social o el nombre del transportista.", "datos");
  const matriculas = new Set<string>();
  const vehiculos = f.vehiculos.map((v, i) => {
    const matricula = normalizarMatricula(v.matricula);
    if (!matricula) throw new ErrorTransportista(`Vehículo ${i + 1}: indica la matrícula.`, "vehiculos");
    if (matriculas.has(matricula)) throw new ErrorTransportista(`Vehículo ${i + 1}: la matrícula ${matricula} ya está en otro vehículo.`, "vehiculos");
    matriculas.add(matricula);
    const taraKg = peso(v.taraKg, `Vehículo ${matricula}, tara`);
    const mmaKg = peso(v.mmaKg, `Vehículo ${matricula}, MMA`);
    if (taraKg != null && mmaKg != null && mmaKg < taraKg) throw new ErrorTransportista(`Vehículo ${matricula}: la MMA no puede ser menor que la tara.`, "vehiculos");
    return { id: v.id, matricula, tipo: v.tipo, marcaModelo: texto(v.marcaModelo), taraKg, mmaKg, refrigerado: v.refrigerado, equipoAdr: v.equipoAdr, activo: v.activo };
  });
  const conductores = f.conductores.map((c, i) => {
    if (!c.nombre.trim()) throw new ErrorTransportista(`Conductor ${i + 1}: indica el nombre y apellidos.`, "conductores");
    return { id: c.id, nombre: c.nombre.trim(), documento: texto(c.documento), telefono: texto(c.telefono), permiso: texto(c.permiso), adrHasta: c.adrHasta || null, activo: c.activo };
  });
  return {
    codigo: texto(f.codigo),
    nombre: f.nombre.trim(),
    nifFiscal: texto(f.nifFiscal),
    pais: texto(f.pais) ?? "ES",
    tipo: f.tipo,
    telefono: texto(f.telefono),
    email: texto(f.email),
    calle: texto(f.calle),
    codigoPostal: texto(f.codigoPostal),
    poblacion: texto(f.poblacion),
    provincia: texto(f.provincia),
    autorizacion: texto(f.autorizacion),
    // Con medios propios nadie factura los portes: no hay ficha de acreedor.
    proveedorId: f.tipo === "Propio" ? null : ref(f.proveedorId),
    observaciones: f.observaciones.trim() === "" ? null : f.observaciones,
    vehiculos,
    conductores,
  };
}

/** Pestaña en la que se corrige un error del servidor. */
export function pestanaTransportista(mensaje: string): string {
  const m = mensaje.toLowerCase();
  if (m.startsWith("vehículo") || m.includes("matrícula") || m.includes("vehículos")) return "vehiculos";
  if (m.startsWith("conductor") || m.includes("conductores")) return "conductores";
  if (m.startsWith("persona de contacto")) return "personas";
  if (m.includes("email") || m.includes("móvil") || m.includes("web") || (m.includes("teléfono") && !m.includes("tráfico"))) return "contacto";
  if (m.includes("observaciones")) return "notas";
  return "datos";
}

/** «12.500 kg» (o «—»). */
export const textoKg = (n: number | null) => (n == null ? "—" : `${n.toLocaleString("es-ES")} kg`);
