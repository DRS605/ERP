import type { FilaComponente, ReglasComposicion, TipoComposicion } from "./composicion";
import type { CaracteristicaEfectiva } from "./caracteristicas";
import type { ValoresFamilia } from "./familias";
import { traducidos, type EnIdiomas } from "./idiomas";
import type { RegimenAdr } from "./peligrosas";
import type { ClavePlastico, DatosPlastico, RegimenPlastico } from "./plastico";
import type { ProcesoPrecio } from "./tarifas";
import { numeroDeTexto } from "./tabla";
import { mismaUnidad } from "./unidades";
import { limpiarCodigo, type TipoCodigoBarras } from "./codigosBarras";
import type { ReferenciaVendida } from "./referenciasCliente";

// Artículos del catálogo (compartidos por el grupo): tipos de la API, el formulario de la ficha y los cálculos que
// enseña (margen, PVP con IVA). Lo usan la lista de artículos y la ficha, en la interfaz React y en el marco de la clásica.

export type TipoArticulo = "Bien" | "Servicio";
export type ClaseArticulo = "Mercaderia" | "ProductoTerminado" | "Semielaborado" | "MateriaPrima" | "Envase" | "Servicio" | "Otros";
export type SeguimientoArticulo = "Ninguno" | "Lote" | "Serie";
/** Qué lote sale antes cuando no se elige uno. */
export type OrdenSalidaLote = "Caducidad" | "Antiguedad";

export const CLASES_ARTICULO: { valor: ClaseArticulo; nombre: string; ayuda: string }[] = [
  { valor: "Mercaderia", nombre: "Mercadería", ayuda: "Se compra y se vende sin transformar." },
  { valor: "ProductoTerminado", nombre: "Producto terminado", ayuda: "Lo fabrica o confecciona la empresa para venderlo." },
  { valor: "Semielaborado", nombre: "Semielaborado", ayuda: "Producto a medio fabricar, que entra en otro." },
  { valor: "MateriaPrima", nombre: "Materia prima", ayuda: "Se consume en la producción o en el campo (abonos, semillas…)." },
  { valor: "Envase", nombre: "Envase o embalaje", ayuda: "Cajas, palés, envases retornables…" },
  { valor: "Servicio", nombre: "Servicio", ayuda: "Prestación de servicios: no tiene stock ni lleva recargo de equivalencia." },
  { valor: "Otros", nombre: "Otros", ayuda: "Cualquier otro bien." },
];

export const SEGUIMIENTOS: { valor: SeguimientoArticulo; nombre: string }[] = [
  { valor: "Ninguno", nombre: "Sin lote ni serie" },
  { valor: "Lote", nombre: "Por lote" },
  { valor: "Serie", nombre: "Por número de serie" },
];

export const SALIDAS_LOTE: { valor: OrdenSalidaLote; nombre: string }[] = [
  { valor: "Caducidad", nombre: "El que antes caduca (FEFO)" },
  { valor: "Antiguedad", nombre: "El que antes entró (FIFO)" },
];

export const nombreClase = (c: ClaseArticulo) => CLASES_ARTICULO.find((x) => x.valor === c)?.nombre ?? c;

/** La naturaleza fiscal de una clase: solo el servicio es prestación de servicios. */
export const tipoDeClase = (c: ClaseArticulo): TipoArticulo => (c === "Servicio" ? "Servicio" : "Bien");

/** Otra unidad en la que se maneja el artículo: contiene `cantidad` de `enUnidad` (null = la base); `factor`, unidades base. */
export interface UnidadArticulo {
  unidad: string;
  cantidad: number;
  enUnidad: string | null;
  factor: number;
  tara: number | null;
  pesoBruto: number | null;
  /** Lo que ocupa por fuera, en dm³, si se ha escrito; `volumenTotal`, eso o lo que ocupa lo que contiene. */
  volumen?: number | null;
  volumenTotal?: number | null;
}

/** Código de barras del artículo; `unidad` es la que lo lleva (null = la base). */
export interface CodigoBarrasArticulo {
  codigo: string;
  tipo: TipoCodigoBarras;
  unidad: string | null;
  principal: boolean;
  factor: number;
}

export interface Articulo {
  id: string;
  /** Cómo lo llama el cliente para el que se busca, si le da referencia. */
  delCliente?: ReferenciaVendida | null;
  referencia: string;
  nombre: string;
  tipo: TipoArticulo;
  clase: ClaseArticulo;
  precioUnitario: number;
  precioCompra: number;
  codigoIva: string;
  porcentajeIva: number;
  /** IVA con el que se compra, si no es el de venta. */
  codigoIvaCompra?: string | null;
  /** No lleva recargo de equivalencia aunque el cliente esté en ese régimen. */
  sinRecargo?: boolean;
  unidad: string;
  activo: boolean;
  proveedorHabitualId: string | null;
  controlarStock: boolean;
  stock: number;
  unidadCompra: string | null;
  factorCompra: number;
  unidadVenta: string | null;
  factorVenta: number;
  seguimiento: SeguimientoArticulo;
  /** Días que dura desde que se fabrica: con ellos se pone la caducidad que no se indica. */
  vidaUtilDias?: number | null;
  /** Días que le tienen que quedar a un lote para servirlo. */
  diasMinimosVida?: number | null;
  salidaLotes?: OrdenSalidaLote;
  esCompuesto: boolean;
  /** De qué tipo, si es un compuesto. */
  composicion?: TipoComposicion | null;
  productoPadreId: string | null;
  esPlantilla: boolean;
  variante: string;
  /** Lo que distingue a la variante, en su orden. */
  atributos?: { caracteristicaId: string | null; nombre: string; valor: string }[];
  familia: string | null;
  familiaId: string | null;
  actividadNegocioId: string | null;
  /** Las demás actividades que también lo usan. */
  otrasActividades?: string[] | null;
  stockMinimo: number;
  stockMaximo: number;
  pesoNeto: number | null;
  pesoBruto: number | null;
  alto: number | null;
  ancho: number | null;
  fondo: number | null;
  paisOrigen: string | null;
  codigoIntrastat: string | null;
  /** Unidades suplementarias, las que pide su código de mercancía, por unidad del artículo. */
  factorSuplementario?: number | null;
  /** Lo que ocupa una unidad base, en dm³. Null = lo que salga de sus medidas. */
  volumen?: number | null;
  /** Unidad en la que se transporta: una de cada es un bulto. Null = la de venta. */
  unidadBulto?: string | null;
  /** Su entrada en la lista del ADR. Null = no es mercancía peligrosa. */
  mercanciaPeligrosaId?: string | null;
  adrNombreTecnico?: string | null;
  adrRegimen?: RegimenAdr | null;
  /** Litros o kilos de mercancía peligrosa por unidad base. Null = los que se calculen. */
  adrCantidad?: number | null;
  adrContaminante?: boolean;
  /** % que cobra el comercial al venderlo. Null = el de su familia o el general del comercial. */
  comisionVenta?: number | null;
  /** El plástico de una unidad base, para el impuesto de los envases. Null = no lleva. */
  plastico?: DatosPlastico | null;
  codigoBarras: string | null;
  marca: string | null;
  fabricante: string | null;
  plazoEntregaDias: number;
  stockSeguridad: number;
  descripcionCorta: string | null;
  /** Cómo se llama en los documentos en otro idioma, por su código. */
  nombreEnIdiomas?: EnIdiomas | null;
  descripcion: string | null;
  alias: string | null;
  observaciones: string | null;
  seVende: boolean;
  seCompra: boolean;
  tieneImagen: boolean;
  unidades?: UnidadArticulo[] | null;
  codigosBarras?: CodigoBarrasArticulo[] | null;
  creadoEn?: string | null;
  actualizadoEn?: string | null;
}

export interface PaginaArticulos {
  elementos: Articulo[];
  total: number;
  pagina: number;
  tamanoPagina: number;
}

export interface FamiliaArticulo {
  id: string;
  nombre: string;
  rutaCompleta: string;
  /** Lo que recibe un artículo nuevo: lo suyo o lo de la familia de la que cuelga. */
  efectivos?: ValoresFamilia;
  /** Las características que llevan sus artículos, con las que hereda, en su orden. */
  caracteristicasEfectivas?: CaracteristicaEfectiva[];
  activo?: boolean;
}

export interface HistoricoPrecio {
  registradoEn: string;
  precioVenta: number;
  precioCompra: number;
  usuario?: string | null;
  proceso?: ProcesoPrecio;
  detalle?: string | null;
}

export interface MovimientoStock {
  /** Cuándo se registró. */
  fecha: string;
  /** El día del movimiento. */
  dia?: string | null;
  almacen?: string | null;
  ubicacion?: string | null;
  lote?: string | null;
  referencia?: string | null;
  coste?: number | null;
  tipo: string;
  cantidad: number;
  stockResultante: number;
  motivo: string | null;
}

/** Fila editable de una unidad del artículo: contiene `cantidad` de `en` (vacío = la unidad base). */
export interface FilaUnidad {
  clave: string;
  unidad: string;
  cantidad: string;
  en: string;
  tara: string;
  volumen: string;
}

/** Fila editable de un código de barras; `unidad` vacía = la base. `interno`: código propio, sin dígito de control que comprobar. */
export interface FilaCodigo {
  clave: string;
  codigo: string;
  unidad: string;
  principal: boolean;
  interno: boolean;
}

export interface FormularioArticulo {
  referencia: string;
  nombre: string;
  clase: ClaseArticulo;
  familiaId: string;
  descripcionCorta: string;
  nombreEnIdiomas: EnIdiomas;
  descripcion: string;
  alias: string;
  observaciones: string;
  seVende: boolean;
  seCompra: boolean;
  precioUnitario: string;
  precioCompra: string;
  /** Vacío: la de su familia o la general del comercial. */
  comisionVenta: string;
  /** Vacío en un artículo nuevo: el de su familia o el general de la empresa. */
  codigoIva: string;
  /** Vacío: el mismo que el de venta. */
  codigoIvaCompra: string;
  sinRecargo: boolean;
  unidad: string;
  /** Unidad en la que se compra y en la que se vende: una de las del artículo; vacía = la base. */
  unidadCompra: string;
  unidadVenta: string;
  /** Unidad en la que se transporta: la base u otra de las suyas; vacía = la de venta. */
  unidadBulto: string;
  unidades: FilaUnidad[];
  pesoNeto: string;
  pesoBruto: string;
  alto: string;
  ancho: string;
  fondo: string;
  paisOrigen: string;
  codigoIntrastat: string;
  factorSuplementario: string;
  volumen: string;
  mercanciaPeligrosaId: string;
  adrNombreTecnico: string;
  adrRegimen: RegimenAdr;
  adrCantidad: string;
  adrContaminante: boolean;
  /** Vacía = no lleva plástico que declarar. */
  plasticoClave: ClavePlastico | "";
  plasticoKg: string;
  plasticoReciclado: string;
  plasticoCertificado: string;
  plasticoRegimen: RegimenPlastico;
  plasticoFabricado: boolean;
  codigosBarras: FilaCodigo[];
  marca: string;
  fabricante: string;
  controlarStock: boolean;
  seguimiento: SeguimientoArticulo;
  vidaUtilDias: string;
  diasMinimosVida: string;
  salidaLotes: OrdenSalidaLote;
  stockInicial: string;
  loteInicial: string;
  caducidadInicial: string;
  stockMinimo: string;
  stockMaximo: string;
  stockSeguridad: string;
  plazoEntregaDias: string;
  proveedorHabitualId: string;
  actividadNegocioId: string;
  otrasActividades: string[];
  componentes: FilaComponente[];
  /** Qué hace el compuesto con sus componentes; sin ellos, no cuenta. */
  reglas: ReglasComposicion;
}

let claves = 0;
export const nuevaClave = () => `f${++claves}`;

/** Número para un campo de texto: vacío si no hay, con coma decimal. */
const txt = (n: number | null | undefined) => (n === null || n === undefined ? "" : String(n).replace(".", ","));
const txtSinCero = (n: number | null | undefined) => (n ? txt(n) : "");

const SIN_REGLAS: ReglasComposicion = { tipo: "Fabricacion", precioSegun: false, ajuste: "", costeSegun: false, desglosar: false };

export function formularioVacio(): FormularioArticulo {
  return {
    referencia: "", nombre: "", clase: "Mercaderia", familiaId: "", descripcionCorta: "", nombreEnIdiomas: {}, descripcion: "", alias: "", observaciones: "",
    seVende: true, seCompra: true, precioUnitario: "", precioCompra: "", comisionVenta: "", codigoIva: "", codigoIvaCompra: "", sinRecargo: false, unidad: "", unidadCompra: "", unidadVenta: "", unidades: [], pesoNeto: "", pesoBruto: "", alto: "", ancho: "", fondo: "", paisOrigen: "", codigoIntrastat: "", factorSuplementario: "",
    volumen: "", unidadBulto: "", mercanciaPeligrosaId: "", adrNombreTecnico: "", adrRegimen: "Completo", adrCantidad: "", adrContaminante: false,
    plasticoClave: "", plasticoKg: "", plasticoReciclado: "", plasticoCertificado: "", plasticoRegimen: "Sujeto", plasticoFabricado: false,
    codigosBarras: [], marca: "", fabricante: "", controlarStock: false, seguimiento: "Ninguno", vidaUtilDias: "", diasMinimosVida: "", salidaLotes: "Caducidad",
    stockInicial: "", loteInicial: "", caducidadInicial: "", stockMinimo: "", stockMaximo: "",
    stockSeguridad: "", plazoEntregaDias: "", proveedorHabitualId: "", actividadNegocioId: "", otrasActividades: [], componentes: [], reglas: SIN_REGLAS,
  };
}

export function formularioDe(a: Articulo): FormularioArticulo {
  return {
    referencia: a.referencia ?? "", nombre: a.nombre, clase: a.clase, familiaId: a.familiaId ?? "", descripcionCorta: a.descripcionCorta ?? "", nombreEnIdiomas: a.nombreEnIdiomas ?? {},
    descripcion: a.descripcion ?? "", alias: a.alias ?? "", observaciones: a.observaciones ?? "", seVende: a.seVende, seCompra: a.seCompra,
    precioUnitario: txt(a.precioUnitario), precioCompra: txtSinCero(a.precioCompra), comisionVenta: txt(a.comisionVenta), codigoIva: a.codigoIva ?? "", codigoIvaCompra: a.codigoIvaCompra ?? "",
    sinRecargo: !!a.sinRecargo, unidad: a.unidad ?? "ud",
    unidadCompra: a.unidadCompra ?? "", unidadVenta: a.unidadVenta ?? "",
    unidades: (a.unidades ?? []).map((u) => ({ clave: nuevaClave(), unidad: u.unidad, cantidad: txt(u.cantidad), en: u.enUnidad ?? "", tara: txt(u.tara), volumen: txt(u.volumen) })),
    pesoNeto: txt(a.pesoNeto), pesoBruto: txt(a.pesoBruto), alto: txt(a.alto), ancho: txt(a.ancho), fondo: txt(a.fondo),
    paisOrigen: a.paisOrigen ?? "", codigoIntrastat: a.codigoIntrastat ?? "", factorSuplementario: txt(a.factorSuplementario), marca: a.marca ?? "",
    volumen: txt(a.volumen), unidadBulto: a.unidadBulto ?? "", mercanciaPeligrosaId: a.mercanciaPeligrosaId ?? "", adrNombreTecnico: a.adrNombreTecnico ?? "", adrRegimen: a.adrRegimen ?? "Completo",
    adrCantidad: txt(a.adrCantidad), adrContaminante: !!a.adrContaminante,
    plasticoClave: a.plastico?.clave ?? "", plasticoKg: txt(a.plastico?.kg), plasticoReciclado: txtSinCero(a.plastico?.kgReciclado), plasticoCertificado: a.plastico?.certificado ?? "",
    plasticoRegimen: a.plastico?.regimen ?? "Sujeto", plasticoFabricado: !!a.plastico?.fabricado,
    codigosBarras: (a.codigosBarras ?? []).map((c) => ({ clave: nuevaClave(), codigo: c.codigo, unidad: c.unidad ?? "", principal: c.principal, interno: c.tipo === "Interno" })),
    fabricante: a.fabricante ?? "", controlarStock: a.controlarStock, seguimiento: a.seguimiento ?? "Ninguno", vidaUtilDias: txt(a.vidaUtilDias), diasMinimosVida: txt(a.diasMinimosVida),
    salidaLotes: a.salidaLotes ?? "Caducidad", stockInicial: "", loteInicial: "", caducidadInicial: "",
    stockMinimo: txtSinCero(a.stockMinimo), stockMaximo: txtSinCero(a.stockMaximo), stockSeguridad: txtSinCero(a.stockSeguridad),
    plazoEntregaDias: a.plazoEntregaDias ? String(a.plazoEntregaDias) : "", proveedorHabitualId: a.proveedorHabitualId ?? "",
    actividadNegocioId: a.actividadNegocioId ?? "", otrasActividades: a.otrasActividades ?? [],
    // La composición se lee aparte (GET /productos/{id}/composicion) y se añade con formularioComposicion.
    componentes: [], reglas: SIN_REGLAS,
  };
}

/** Formulario de un artículo nuevo copiado de otro: todo menos lo que lo identifica (código y códigos de barras). */
export function formularioCopia(a: Articulo): FormularioArticulo {
  return { ...formularioDe(a), referencia: "", codigosBarras: [], nombre: `${a.nombre} (copia)`.slice(0, 200) };
}

/** Error del formulario que indica la pestaña del campo a corregir. */
export class ErrorArticulo extends Error {
  constructor(message: string, public readonly pestana: string) {
    super(message);
    this.name = "ErrorArticulo";
  }
}

/** En las listas enseña existencias: las suyas o, si es un kit, los que se pueden servir con sus componentes. */
export const llevaStock = (a: Pick<Articulo, "controlarStock" | "composicion">) => a.controlarStock || a.composicion === "Kit";

/** No tiene existencias propias: es un servicio o un kit, que las tiene en sus componentes. */
const sinStock = (f: Pick<FormularioArticulo, "clase" | "componentes" | "reglas">) =>
  f.clase === "Servicio" || (f.reglas.tipo === "Kit" && f.componentes.some((c) => c.componenteId));

/** El artículo se lleva por lote o por número de serie. */
export const conLotes = (f: Pick<FormularioArticulo, "clase" | "controlarStock" | "seguimiento" | "componentes" | "reglas">) => !sinStock(f) && f.controlarStock && f.seguimiento !== "Ninguno";

/** Lee un número del formulario: vacío → null; mal escrito → error en su pestaña. */
export function numero(texto: string, campo: string, pestana: string, opciones: { entero?: boolean; negativo?: boolean } = {}): number | null {
  if (!texto.trim()) return null;
  const n = numeroDeTexto(texto);
  if (n === null || (opciones.entero && !Number.isInteger(n)) || (!opciones.negativo && n < 0)) {
    throw new ErrorArticulo(`${campo}: escribe un número${opciones.entero ? " entero" : ""} válido.`, pestana);
  }
  return n;
}

/**
 * Unidades base que contiene cada unidad del formulario, siguiendo la cadena (palé = 80 cajas de 6 = 480). La que no se
 * puede calcular (sin cantidad, contada en una que no está o en sí misma) vale null.
 */
export function factoresUnidades(f: Pick<FormularioArticulo, "unidad" | "unidades">): Map<string, number | null> {
  const factor = (fila: FilaUnidad, vistas: FilaUnidad[]): number | null => {
    const n = numeroDeTexto(fila.cantidad);
    if (n === null || n <= 0 || vistas.includes(fila)) return null;
    if (!fila.en || mismaUnidad(fila.en, f.unidad)) return n;
    const dentro = f.unidades.find((x) => mismaUnidad(x.unidad, fila.en));
    const suyo = dentro ? factor(dentro, [...vistas, fila]) : null;
    return suyo === null ? null : Math.round(n * suyo * 1e6) / 1e6;
  };
  return new Map(f.unidades.map((u) => [u.clave, factor(u, [])]));
}

/** Lo que mide cada unidad a partir de lo que contiene; `suya` dice lo de la fila con lo que mide su contenido (null = no se sabe). */
function medidasUnidades(f: Pick<FormularioArticulo, "unidad" | "unidades">, base: number | null, suya: (fila: FilaUnidad, contenido: number | null) => number | null): Map<string, number | null> {
  const medida = (fila: FilaUnidad, vistas: FilaUnidad[]): number | null => {
    const n = numeroDeTexto(fila.cantidad);
    if (n === null || n <= 0 || vistas.includes(fila)) return suya(fila, null);
    const dentro = !fila.en || mismaUnidad(fila.en, f.unidad) ? null : f.unidades.find((x) => mismaUnidad(x.unidad, fila.en));
    const una = dentro === undefined ? null : dentro ? medida(dentro, [...vistas, fila]) : base;
    const m = suya(fila, una === null ? null : n * una);
    return m === null ? null : Math.round(m * 1000) / 1000;
  };
  return new Map(f.unidades.map((u) => [u.clave, medida(u, [])]));
}

/** Peso bruto de cada unidad: el de lo que contiene más su tara. Null si falta el peso de la unidad base. */
export const pesosUnidades = (f: Pick<FormularioArticulo, "unidad" | "unidades" | "pesoBruto" | "pesoNeto">) =>
  medidasUnidades(f, numeroDeTexto(f.pesoBruto) ?? numeroDeTexto(f.pesoNeto), (fila, contenido) => (contenido === null ? null : contenido + (numeroDeTexto(fila.tara) ?? 0)));

/** Volumen de una unidad base en dm³ según sus medidas. Null si falta alguna. */
export function volumenDeMedidas(f: Pick<FormularioArticulo, "alto" | "ancho" | "fondo">): number | null {
  const [alto, ancho, fondo] = [f.alto, f.ancho, f.fondo].map(numeroDeTexto);
  return alto && ancho && fondo ? Math.round(alto * ancho * fondo) / 1000 : null;
}

/** Volumen de cada unidad en dm³: el escrito o el de lo que contiene. Null si no se sabe. */
export const volumenesUnidades = (f: Pick<FormularioArticulo, "unidad" | "unidades" | "volumen" | "alto" | "ancho" | "fondo">) =>
  medidasUnidades(f, numeroDeTexto(f.volumen) ?? volumenDeMedidas(f), (fila, contenido) => numeroDeTexto(fila.volumen) ?? contenido);

/** Unidades base que hay en una unidad del formulario (1 si es la base o no se puede calcular). */
export function factorDe(f: Pick<FormularioArticulo, "unidad" | "unidades">, unidad: string): number {
  const fila = unidad && !mismaUnidad(unidad, f.unidad) ? f.unidades.find((u) => mismaUnidad(u.unidad, unidad)) : undefined;
  return (fila && factoresUnidades(f).get(fila.clave)) || 1;
}

/** Cambia la unidad de una fila y, con ella, todo lo que la nombra: lo que se cuenta en ella, la compra, la venta y sus códigos. */
export function cambiarUnidad(f: FormularioArticulo, clave: string, unidad: string): FormularioArticulo {
  const antes = f.unidades.find((u) => u.clave === clave)?.unidad ?? "";
  const otra = (u: string) => (antes && mismaUnidad(u, antes) ? unidad : u);
  return {
    ...f,
    unidades: f.unidades.map((u) => (u.clave === clave ? { ...u, unidad } : { ...u, en: otra(u.en) })),
    unidadCompra: otra(f.unidadCompra),
    unidadVenta: otra(f.unidadVenta),
    unidadBulto: otra(f.unidadBulto),
    codigosBarras: f.codigosBarras.map((c) => ({ ...c, unidad: otra(c.unidad) })),
  };
}

/**
 * Quita una unidad y sus códigos de barras. Las que se contaban en ella siguen conteniendo lo mismo: al quitar la caja
 * de 6, el palé de 80 cajas pasa a ser de 480 unidades. Si se compraba o se vendía en ella, pasa a la base,
 * y si se transportaba, a la de venta.
 */
export function quitarUnidad(f: FormularioArticulo, clave: string): FormularioArticulo {
  const fila = f.unidades.find((u) => u.clave === clave);
  if (!fila) return f;
  const es = (u: string) => !!fila.unidad && mismaUnidad(u, fila.unidad);
  const contiene = numeroDeTexto(fila.cantidad);
  const codigos = f.codigosBarras.filter((c) => !es(c.unidad));
  return {
    ...f,
    unidades: f.unidades.filter((u) => u.clave !== clave).map((u) => {
      if (!es(u.en)) return u;
      const n = numeroDeTexto(u.cantidad);
      return { ...u, en: fila.en, cantidad: n === null || contiene === null ? "" : txt(Math.round(n * contiene * 1e6) / 1e6) };
    }),
    unidadCompra: es(f.unidadCompra) ? "" : f.unidadCompra,
    unidadVenta: es(f.unidadVenta) ? "" : f.unidadVenta,
    unidadBulto: es(f.unidadBulto) ? "" : f.unidadBulto,
    codigosBarras: codigos.some((c) => c.principal) ? codigos : codigos.map((c, i) => ({ ...c, principal: i === 0 })),
  };
}

function cuerpoUnidades(f: FormularioArticulo) {
  const factores = factoresUnidades(f);
  const vistas = new Set<string>();
  return f.unidades.filter((u) => u.unidad.trim() || u.cantidad.trim()).map((u) => {
    const unidad = u.unidad.trim();
    if (!unidad) throw new ErrorArticulo("Elige la unidad en cada fila de envases y otras unidades.", "unidades");
    if (mismaUnidad(unidad, f.unidad)) throw new ErrorArticulo(`«${unidad}» es la unidad base: no puede estar además entre las otras unidades.`, "unidades");
    if (vistas.has(unidad.toLowerCase())) throw new ErrorArticulo(`La unidad «${unidad}» está repetida.`, "unidades");
    vistas.add(unidad.toLowerCase());
    const cantidad = numero(u.cantidad, `Cuánto contiene «${unidad}»`, "unidades") ?? 0;
    if (cantidad <= 0) throw new ErrorArticulo(`Indica cuánto contiene «${unidad}»: tiene que ser mayor que cero.`, "unidades");
    if (factores.get(u.clave) === null) throw new ErrorArticulo(`Revisa en qué se cuenta «${unidad}»: no se puede calcular cuántas unidades base son.`, "unidades");
    return { unidad, cantidad, enUnidad: u.en && !mismaUnidad(u.en, f.unidad) ? u.en : null, tara: numero(u.tara, `Tara de «${unidad}»`, "unidades"), volumen: numero(u.volumen, `Volumen de «${unidad}»`, "unidades") };
  });
}

function cuerpoCodigos(f: FormularioArticulo) {
  const filas = f.codigosBarras.filter((c) => c.codigo.trim());
  const vistos = new Set<string>();
  for (const c of filas) {
    const codigo = limpiarCodigo(c.codigo);
    if (vistos.has(codigo)) throw new ErrorArticulo(`El código de barras ${codigo} está repetido.`, "unidades");
    vistos.add(codigo);
  }
  const existe = (unidad: string) => f.unidades.some((u) => mismaUnidad(u.unidad, unidad));
  return filas.map((c) => ({
    codigo: limpiarCodigo(c.codigo),
    unidad: c.unidad && existe(c.unidad) ? c.unidad : null,
    principal: c.principal,
    tipo: c.interno ? "Interno" : null,
  }));
}

/** Lo que tiene de mercancía peligrosa; un servicio no se transporta. */
function cuerpoAdr(f: FormularioArticulo) {
  const es = f.clase !== "Servicio" && !!f.mercanciaPeligrosaId;
  return {
    mercanciaPeligrosaId: es ? f.mercanciaPeligrosaId : null,
    adrNombreTecnico: es ? f.adrNombreTecnico.trim() || null : null,
    adrRegimen: es ? f.adrRegimen : null,
    adrCantidad: es ? numero(f.adrCantidad, "Cantidad de mercancía peligrosa", "unidades") : null,
    adrContaminante: es && f.adrContaminante,
  };
}

/** El plástico que lleva; un servicio, ninguno. */
function cuerpoPlastico(f: FormularioArticulo): DatosPlastico | null {
  if (f.clase === "Servicio" || !f.plasticoClave) return null;
  return {
    clave: f.plasticoClave,
    kg: numero(f.plasticoKg, "Kilos de plástico", "unidades", { negativo: false }) ?? 0,
    kgReciclado: numero(f.plasticoReciclado, "Plástico reciclado", "unidades", { negativo: false }) ?? 0,
    regimen: f.plasticoRegimen,
    certificado: f.plasticoCertificado.trim() || null,
    fabricado: f.plasticoFabricado,
  };
}

/** La comisión escrita, en %: vacía, la que le toque. */
function comision(texto: string): number | null {
  const n = numero(texto, "Comisión del comercial", "precios", { negativo: false });
  if (n !== null && n > 100) throw new ErrorArticulo("La comisión del comercial va de 0 a 100 %.", "precios");
  return n;
}

/** Cuerpo de alta o modificación de la ficha (lo que va a POST/PUT /productos). */
export function cuerpoArticulo(f: FormularioArticulo) {
  if (!f.nombre.trim()) throw new ErrorArticulo("El nombre del artículo es obligatorio.", "datos");
  const precio = numero(f.precioUnitario, "Precio de venta", "precios");
  const unidades = cuerpoUnidades(f);
  const deLasSuyas = (unidad: string) => unidades.find((u) => mismaUnidad(u.unidad, unidad))?.unidad ?? null;
  return {
    referencia: f.referencia.trim() || null,
    nombre: f.nombre.trim(),
    clase: f.clase,
    tipo: tipoDeClase(f.clase),
    familiaId: f.familiaId || null,
    descripcionCorta: f.descripcionCorta.trim() || null,
    nombreEnIdiomas: traducidos(f.nombreEnIdiomas),
    descripcion: f.descripcion.trim() || null,
    alias: f.alias.trim() || null,
    observaciones: f.observaciones.trim() || null,
    seVende: f.seVende,
    seCompra: f.seCompra,
    precioUnitario: precio ?? 0,
    precioCompra: numero(f.precioCompra, "Precio de compra", "precios") ?? 0,
    comisionVenta: comision(f.comisionVenta),
    codigoIva: f.codigoIva || null,
    codigoIvaCompra: f.codigoIvaCompra || null,
    sinRecargo: f.clase !== "Servicio" && f.sinRecargo,
    unidad: f.unidad.trim() || null,
    // Los factores de compra y de venta los calcula la API con la lista de unidades.
    unidadCompra: deLasSuyas(f.unidadCompra),
    unidadVenta: deLasSuyas(f.unidadVenta),
    unidadBulto: f.unidadBulto && mismaUnidad(f.unidadBulto, f.unidad) ? f.unidad.trim() : deLasSuyas(f.unidadBulto),
    unidades,
    pesoNeto: numero(f.pesoNeto, "Peso neto", "unidades"),
    pesoBruto: numero(f.pesoBruto, "Peso bruto", "unidades"),
    alto: numero(f.alto, "Alto", "unidades"),
    ancho: numero(f.ancho, "Ancho", "unidades"),
    fondo: numero(f.fondo, "Fondo", "unidades"),
    paisOrigen: f.paisOrigen.trim().toUpperCase() || null,
    codigoIntrastat: f.codigoIntrastat.trim() || null,
    factorSuplementario: f.codigoIntrastat.trim() ? numero(f.factorSuplementario, "Unidades suplementarias", "unidades") : null,
    volumen: numero(f.volumen, "Volumen", "unidades"),
    ...cuerpoAdr(f),
    plastico: cuerpoPlastico(f),
    codigosBarras: cuerpoCodigos(f),
    marca: f.marca.trim() || null,
    fabricante: f.fabricante.trim() || null,
    controlarStock: sinStock(f) ? false : f.controlarStock,
    seguimiento: sinStock(f) ? "Ninguno" : f.seguimiento,
    // Sin lote ni número de serie, la API no guarda ninguna de estas reglas.
    vidaUtilDias: conLotes(f) ? numero(f.vidaUtilDias, "Vida útil", "almacen", { negativo: false, entero: true }) : null,
    diasMinimosVida: conLotes(f) ? numero(f.diasMinimosVida, "Días mínimos al servir", "almacen", { negativo: false, entero: true }) : null,
    salidaLotes: conLotes(f) ? f.salidaLotes : "Caducidad",
    proveedorHabitualId: f.proveedorHabitualId || null,
    actividadNegocioId: f.actividadNegocioId || null, otrasActividades: f.actividadNegocioId ? f.otrasActividades : [],
    stockInicial: sinStock(f) ? 0 : numero(f.stockInicial, "Stock inicial", "almacen", { negativo: false }) ?? 0,
    loteInicial: conLotes(f) ? f.loteInicial.trim() || null : null,
    caducidadInicial: conLotes(f) && f.loteInicial.trim() ? f.caducidadInicial || null : null,
  };
}

/** Niveles de reposición (PUT /productos/{id}/niveles-stock). */
export function cuerpoNiveles(f: FormularioArticulo) {
  const minimo = numero(f.stockMinimo, "Stock mínimo", "almacen") ?? 0;
  const maximo = numero(f.stockMaximo, "Stock máximo", "almacen") ?? 0;
  if (maximo > 0 && maximo < minimo) throw new ErrorArticulo("El stock máximo no puede ser menor que el mínimo.", "almacen");
  return {
    minimo,
    maximo,
    stockSeguridad: numero(f.stockSeguridad, "Stock de seguridad", "almacen") ?? 0,
    plazoEntregaDias: numero(f.plazoEntregaDias, "Plazo de entrega", "almacen", { entero: true }) ?? 0,
  };
}

/** ¿Han cambiado los niveles respecto a la ficha leída? (para no llamar a la API sin necesidad). */
export function cambianNiveles(a: Articulo, f: FormularioArticulo): boolean {
  const n = cuerpoNiveles(f);
  return n.minimo !== a.stockMinimo || n.maximo !== a.stockMaximo || n.stockSeguridad !== a.stockSeguridad || n.plazoEntregaDias !== a.plazoEntregaDias;
}

/** Margen sobre el precio de venta, en %: (venta − coste) / venta. Null si no hay venta. */
export function margen(venta: number | null, coste: number | null): number | null {
  if (!venta || venta <= 0 || coste === null) return null;
  return Math.round(((venta - coste) / venta) * 10000) / 100;
}

/** Precio de venta con IVA (PVP) a partir del precio sin IVA y el porcentaje. */
export function conIva(venta: number | null, porcentaje: number): number | null {
  if (venta === null) return null;
  return Math.round(venta * (1 + porcentaje / 100) * 10000) / 10000;
}

/** Precio sin IVA a partir del PVP (para quien piensa en precio de estantería). */
export function sinIva(pvp: number, porcentaje: number): number {
  return Math.round((pvp / (1 + porcentaje / 100)) * 10000) / 10000;
}

/** Pestaña en la que está el error que devuelve la API, por su texto. */
export function pestanaArticulo(mensaje: string): string {
  const m = mensaje.toLowerCase();
  if (/componente|composición|\bkit\b|merma/.test(m)) return "composicion";
  if (/peligrosa|plástico|exento|\bun \d{4}\b/.test(m)) return "unidades";
  if (/stock inicial|vida útil|días mínimos|lote/.test(m)) return "almacen";
  if (/tipo de iva|recargo/.test(m)) return "fiscal";
  if (/código de barras|dígito de control|unidad/.test(m)) return "unidades";
  if (/código|nombre|descripción|alias|clase|familia/.test(m)) return "datos";
  if (/precio|comisión/.test(m)) return "precios";
  if (/\biva\b/.test(m)) return "fiscal";
  if (/unidad|factor|peso|país|intrastat|mercancía|código \d|barras/.test(m)) return "unidades";
  if (/stock|lote|serie/.test(m)) return "almacen";
  if (/proveedor/.test(m)) return "proveedores";
  if (/observaciones/.test(m)) return "notas";
  return "datos";
}

/** Lee un fichero de imagen como Base64 con su prefijo data:. */
export function leerImagen(fichero: File): Promise<string> {
  return new Promise((resolver, rechazar) => {
    const lector = new FileReader();
    lector.onload = () => resolver(String(lector.result));
    lector.onerror = () => rechazar(new Error("No se pudo leer la imagen."));
    lector.readAsDataURL(fichero);
  });
}
