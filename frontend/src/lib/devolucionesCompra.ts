// Devoluciones a proveedor: sus datos, en qué están, lo que se puede devolver de cada albarán y lo que se escribe para prepararla.
import { useEffect, useState } from "react";
import type { Articulo } from "./articulos";
import { api } from "./cliente";
import { hoyIso } from "./hoy";
import { identificador } from "./identificador";
import { seriesDe } from "./lotes";
import { precioTexto, textoDescuento } from "./pedidosCompra";
import { redondear } from "./redondeo";
import type { CondicionPortes } from "./tipos";
import { lineaDeFactura, lineaDeGuardada, type FacturaCompra, type LineaFacturaForm } from "./facturasCompra";
import { lineaQueRectifica, rectificacionVacia, rectificadaDe, rectificadaSinRegistrar, type CausaRectificacionCompra, type RectificacionEscrita } from "./rectificativasCompra";
import { cantidad } from "./format";

export type EstadoDevolucionCompra = "Preparada" | "PorAbonar" | "PorReponer" | "Abonada" | "Repuesta" | "Descontada" | "Cerrada" | "Anulada";
export const ESTADOS_DEVOLUCION_COMPRA: Record<EstadoDevolucionCompra, { nombre: string; clase: string }> = {
  Preparada: { nombre: "Pendiente de salida", clase: "warn" },
  PorAbonar: { nombre: "Pendiente de abono", clase: "warn" },
  PorReponer: { nombre: "Pendiente de reposición", clase: "warn" },
  Abonada: { nombre: "Abonada", clase: "ok" },
  Repuesta: { nombre: "Repuesta", clase: "ok" },
  Descontada: { nombre: "Sin facturar", clase: "ok" },
  Cerrada: { nombre: "Cerrada sin compensar", clase: "" },
  Anulada: { nombre: "Anulada", clase: "err" },
};

export type CausaDevolucionCompra =
  | "Defectuosa" | "Calidad" | "Deteriorada" | "Caducada" | "ArticuloEquivocado" | "Exceso" | "FueraDePlazo" | "Retirada" | "Acordada" | "Envases" | "Otra";
/** Como salen en el impreso. */
export const CAUSAS_DEVOLUCION_COMPRA: { valor: CausaDevolucionCompra; nombre: string }[] = [
  { valor: "Defectuosa", nombre: "Mercancía defectuosa" }, { valor: "Calidad", nombre: "Calidad no conforme" }, { valor: "Deteriorada", nombre: "Mercancía deteriorada en el transporte" },
  { valor: "Caducada", nombre: "Mercancía caducada o próxima a caducar" }, { valor: "ArticuloEquivocado", nombre: "Artículo distinto del pedido" }, { valor: "Exceso", nombre: "Cantidad superior a la pedida" },
  { valor: "FueraDePlazo", nombre: "Entrega fuera de plazo" }, { valor: "Retirada", nombre: "Retirada solicitada por el proveedor" }, { valor: "Acordada", nombre: "Devolución acordada" },
  { valor: "Envases", nombre: "Devolución de envases" }, { valor: "Otra", nombre: "Otra causa" },
];
export const nombreCausa = (causa: string | null | undefined) => CAUSAS_DEVOLUCION_COMPRA.find((c) => c.valor === causa)?.nombre ?? "";

export type CompensacionDevolucion = "Abono" | "Reposicion";
export const COMPENSACIONES: { valor: CompensacionDevolucion; nombre: string }[] = [{ valor: "Abono", nombre: "Abono" }, { valor: "Reposicion", nombre: "Reposición de la mercancía" }];

export interface LoteDevuelto { codigo: string; /** En la unidad del stock. */ cantidad: number }
export interface LineaDevolucionCompra {
  id: string; productoId: string | null; referenciaProveedor?: string | null; descripcion: string;
  cantidad: number; unidad?: string | null; factorUnidad: number; precioUnitario: number; descuento: number; descuento2: number; importe: number; codigoIva?: string | null;
  sinPrecio?: boolean; lotes: LoteDevuelto[];
  /** Si no es la de la devolución entera. */
  causa?: CausaDevolucionCompra | null;
  albaranId?: string | null; lineaAlbaranId?: string | null; albaranNumero?: string | null; albaranFecha?: string | null; albaranReferencia?: string | null;
  almacenId?: string | null; almacenNombre?: string | null;
  /** Lo que el proveedor no había facturado, lo que ha abonado, lo que ha repuesto y lo que falta. */
  cantidadDescontada: number; cantidadAbonada: number; cantidadRepuesta: number; porCompensar: number;
}
/** Un documento relacionado: el albarán con el que se recibió, la rectificativa que la abona o el albarán que la repone. */
export interface DocumentoDeDevolucion { id: string; numeroCompleto: string; estado?: string | null; /** El número que le da el proveedor. */ referencia?: string | null; fecha?: string | null }
interface DeUnMaestro { id: string | null; nombre: string | null }
export interface DevolucionCompra {
  id: string; numeroCompleto: string; fecha: string; proveedorId: string | null; proveedorTexto: string; estado: EstadoDevolucionCompra; compensacion: CompensacionDevolucion; causa: CausaDevolucionCompra;
  divisa: string; /** Las unidades de su moneda que se dan por un euro. */ cambio: number;
  /** Sin impuestos y en su moneda, igual que lo que falta por compensar. */
  total: number; porCompensar: number; lineas: LineaDevolucionCompra[];
  serie?: string; proveedorNif?: string | null; proveedorDomicilio?: string | null; idioma?: string | null; fechaSalida: string | null; explicacion: string | null;
  /** El número con el que el proveedor la autoriza (RMA). */
  autorizacion: string | null; referencia: string | null;
  almacen: DeUnMaestro; transportista: DeUnMaestro; portes: CondicionPortes; matricula: string | null; bultos: number | null; pesoKg: number | null;
  observaciones: string | null; notasInternas: string | null; motivoCierre: string | null; cerradaEn: string | null;
  albaranes: DocumentoDeDevolucion[]; abonos: DocumentoDeDevolucion[]; reposiciones: DocumentoDeDevolucion[];
}

/** Una fila de la lista (GET /compras/devoluciones). Los importes, en euros y sin impuestos. */
export interface ResumenDevolucionCompra {
  id: string; numeroCompleto: string; fecha: string; fechaSalida: string | null; proveedorId: string | null; proveedorTexto: string; estado: EstadoDevolucionCompra; compensacion: CompensacionDevolucion;
  causa: CausaDevolucionCompra; autorizacion: string | null; referencia: string | null; total: number; porCompensar: number; articulos: string; albaranes: DocumentoDeDevolucion[]; abonos: DocumentoDeDevolucion[];
  divisa: string; totalDivisa: number;
}
export interface ListaDevolucionesCompra { devoluciones: ResumenDevolucionCompra[]; hayMas: boolean }

// ---------------------------------------------------------------------------- Los filtros de la lista

/** Las que están sin acabar, en el estado que sea. */
const PENDIENTES = "Pendientes";
export const ESTADOS_FILTRO_DEVOLUCION: { valor: string; nombre: string }[] = [
  { valor: PENDIENTES, nombre: "Pendientes" }, ...Object.entries(ESTADOS_DEVOLUCION_COMPRA).map(([valor, { nombre }]) => ({ valor, nombre })),
];
export interface FiltrosDevolucionesCompra { texto: string; estado: string; desde: string; hasta: string }
export const filtrosDeDevoluciones = (q: URLSearchParams): FiltrosDevolucionesCompra => {
  const estado = q.get("estado") ?? "";
  return { texto: q.get("texto") ?? "", estado: ESTADOS_FILTRO_DEVOLUCION.some((e) => e.valor === estado) ? estado : "", desde: q.get("desde") ?? "", hasta: q.get("hasta") ?? "" };
};
export const filtrosDevolucionesApi = ({ estado, ...resto }: FiltrosDevolucionesCompra) => ({ ...resto, ...(estado === PENDIENTES ? { pendientes: "true" } : { estado }) });

// ---------------------------------------------------------------------------- Lo que se puede devolver

export interface LotePorDevolver { codigo: string; devolvible: number; /** Las que hay de él en el almacén en el que entró. */ existencias: number; caducidad: string | null }
export interface LineaPorDevolver {
  lineaAlbaranId: string; productoId: string | null; referenciaProveedor: string | null; descripcion: string; unidad: string | null; factorUnidad: number;
  recibida: number; facturada: number; devuelta: number; devolvible: number; precioUnitario: number; descuento: number; descuento2: number; sinPrecio: boolean; codigoIva: string | null; lotes: LotePorDevolver[];
  /** En la unidad del stock. Null: su stock no se lleva. */
  existencias: number | null; unidadStock: string | null;
}
export interface AlbaranPorDevolver { id: string; numeroCompleto: string; fecha: string; referencia: string | null; proveedorId: string | null; proveedorTexto: string; divisa: string; lineas: LineaPorDevolver[] }
/** Los que se leen de una vez. */
export const MAXIMO_ALBARANES = 50;

/** De dónde se devuelve: de unos albaranes, de los que cobra una factura o de todos los de un proveedor. */
export interface FuenteDeDevolucion { albaranes?: string[]; facturaId?: string; proveedorId?: string }

/** Los albaranes con algo que devolver, sin preguntar por cada tecla. `devolucionId`, la que se está cambiando: lo suyo no cuenta como devuelto. */
export function usePorDevolver(fuente: FuenteDeDevolucion | null, texto: string, devolucionId?: string) {
  const [leido, setLeido] = useState<{ albaranes: AlbaranPorDevolver[] | null; error: string }>({ albaranes: null, error: "" });
  const consulta = new URLSearchParams();
  fuente?.albaranes?.forEach((a) => consulta.append("albaran", a));
  if (fuente?.facturaId) consulta.set("facturaId", fuente.facturaId);
  if (fuente?.proveedorId) consulta.set("proveedorId", fuente.proveedorId);
  if (texto.trim()) consulta.set("texto", texto.trim());
  if (devolucionId) consulta.set("devolucionId", devolucionId);
  const ruta = fuente ? `/compras/devoluciones/por-devolver?${consulta}` : "";
  useEffect(() => {
    if (!ruta) {
      setLeido({ albaranes: null, error: "" });
      return;
    }
    let vigente = true;
    const espera = setTimeout(() => {
      api.get<AlbaranPorDevolver[]>(ruta).then((albaranes) => vigente && setLeido({ albaranes: Array.isArray(albaranes) ? albaranes : [], error: "" })).catch((e: Error) => vigente && setLeido({ albaranes: null, error: e.message }));
    }, texto ? 250 : 0);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ruta]);
  return leido;
}

// ---------------------------------------------------------------------------- Lo que se escribe

/** Lo que vuelve de una línea de un albarán. */
export interface ParteDevuelta {
  albaran: Omit<AlbaranPorDevolver, "lineas">; linea: LineaPorDevolver;
  /** En la unidad en que se compró. */
  cantidad: string;
  /** De cada lote, en la unidad del stock. */
  lotes: Record<string, string>;
  /** Vacía: la de la devolución. */
  causa: CausaDevolucionCompra | "";
  /** Vacío: el de la devolución. */
  almacenId: string;
}
/** Un artículo del que no hay albarán. */
export interface ArticuloSuelto {
  clave: string; productoId: string; descripcion: string; unidad: string; factor: number; conLotes: boolean; cantidad: string;
  /** Vacío: el del proveedor. */
  precio: string;
  /** Su lote o sus números de serie. */
  lote: string; causa: CausaDevolucionCompra | ""; almacenId: string;
}
export interface FormularioDevolucionCompra {
  fecha: string; causa: CausaDevolucionCompra | ""; explicacion: string; compensacion: CompensacionDevolucion; autorizacion: string; referencia: string; almacenId: string;
  transportistaId: string; portes: CondicionPortes; matricula: string; bultos: string; pesoKg: string; observaciones: string; notasInternas: string;
  /** La mercancía sale al registrarla. */
  sale: boolean;
  partes: ParteDevuelta[]; sueltos: ArticuloSuelto[];
}
export const devolucionCompraVacia = (): FormularioDevolucionCompra => ({
  fecha: hoyIso(), causa: "", explicacion: "", compensacion: "Abono", autorizacion: "", referencia: "", almacenId: "", transportistaId: "", portes: "NoAplica", matricula: "", bultos: "", pesoKg: "",
  observaciones: "", notasInternas: "", sale: false, partes: [], sueltos: [],
});

const texto = (n: number) => String(redondear(n, 3));
const numero = (t: string) => Number(t.replace(",", ".")) || 0;
export const parteDe = (albaran: AlbaranPorDevolver, linea: LineaPorDevolver): ParteDevuelta => {
  const { lineas: _, ...suyo } = albaran;
  return { albaran: suyo, linea, cantidad: "", lotes: {}, causa: "", almacenId: "" };
};
export const cuanto = (x: { cantidad: string }) => numero(x.cantidad);
export const enStock = (p: ParteDevuelta) => redondear(cuanto(p) * p.linea.factorUnidad, 3);
/** Lo que va por número de serie se marca; lo demás dice cuánto de cada lote. */
export const porSerie = (l: LineaPorDevolver) => l.lotes.length > 0 && l.lotes.every((x) => x.devolvible === 1);

/** Con más de un lote, primero lo que hay en el almacén. */
function repartir(l: LineaPorDevolver, total: number): Record<string, string> {
  let falta = total;
  const puesto = new Map<string, number>();
  for (const tope of [(x: LotePorDevolver) => Math.min(x.devolvible, x.existencias), (x: LotePorDevolver) => x.devolvible]) {
    for (const x of l.lotes) {
      const mas = Math.min(falta, Math.max(0, tope(x) - (puesto.get(x.codigo) ?? 0)));
      if (mas <= 0) continue;
      puesto.set(x.codigo, redondear((puesto.get(x.codigo) ?? 0) + mas, 3));
      falta = redondear(falta - mas, 3);
    }
  }
  return Object.fromEntries([...puesto].map(([codigo, n]) => [codigo, texto(n)]));
}
export const conCantidad = (p: ParteDevuelta, escrita: string): ParteDevuelta => ({ ...p, cantidad: escrita, lotes: repartir(p.linea, redondear(numero(escrita) * p.linea.factorUnidad, 3)) });
/** La cantidad de la línea es la que suman sus lotes. */
export function conLote(p: ParteDevuelta, codigo: string, escrita: string): ParteDevuelta {
  const lotes = { ...p.lotes, [codigo]: escrita };
  const suman = Object.values(lotes).reduce((t, x) => t + numero(x), 0);
  return { ...p, lotes, cantidad: suman > 0 ? texto(suman / (p.linea.factorUnidad || 1)) : "" };
}
/** Todo lo que se puede devolver y está en el almacén. */
export function enteraDe(albaran: AlbaranPorDevolver, linea: LineaPorDevolver): ParteDevuelta {
  const hay = linea.existencias === null ? linea.devolvible : Math.min(linea.devolvible, linea.existencias / (linea.factorUnidad || 1));
  return conCantidad(parteDe(albaran, linea), hay > 0 ? texto(hay) : "");
}
export const sueltoDe = (a: Pick<Articulo, "id" | "nombre" | "unidad" | "unidadCompra" | "factorCompra" | "seguimiento">): ArticuloSuelto => ({
  clave: identificador(), productoId: a.id, descripcion: a.nombre, unidad: a.unidadCompra || a.unidad || "", factor: (a.unidadCompra && a.factorCompra) || 1, conLotes: !!a.seguimiento && a.seguimiento !== "Ninguno",
  cantidad: "1", precio: "", lote: "", causa: "", almacenId: "",
});

const netoDe = (precio: number, descuento: number, descuento2: number) => redondear(precio * (1 - descuento / 100) * (1 - descuento2 / 100), 6);
/** Lo que vale lo que se devuelve, sin impuestos y en la moneda de sus albaranes. */
export const valorDevuelto = (f: Pick<FormularioDevolucionCompra, "partes" | "sueltos">) =>
  redondear(f.partes.reduce((t, p) => t + redondear(cuanto(p) * netoDe(p.linea.precioUnitario, p.linea.descuento, p.linea.descuento2)), 0) + f.sueltos.reduce((t, s) => t + redondear(cuanto(s) * numero(s.precio)), 0));

export function formularioDeDevolucionCompra(d: DevolucionCompra): FormularioDevolucionCompra {
  const partes = new Map<string, ParteDevuelta>();
  for (const l of d.lineas.filter((x) => x.lineaAlbaranId)) {
    const antes = partes.get(l.lineaAlbaranId!);
    const lotes = { ...antes?.lotes };
    for (const x of l.lotes) lotes[x.codigo] = texto(numero(lotes[x.codigo] ?? "") + x.cantidad);
    partes.set(l.lineaAlbaranId!, {
      albaran: { id: l.albaranId ?? "", numeroCompleto: l.albaranNumero ?? "", fecha: l.albaranFecha ?? "", referencia: l.albaranReferencia ?? null, proveedorId: d.proveedorId, proveedorTexto: d.proveedorTexto, divisa: d.divisa },
      // Mientras se lee lo que se puede devolver, lo suyo.
      linea: {
        lineaAlbaranId: l.lineaAlbaranId!, productoId: l.productoId, referenciaProveedor: l.referenciaProveedor ?? null, descripcion: l.descripcion, unidad: l.unidad ?? null, factorUnidad: l.factorUnidad, recibida: l.cantidad,
        facturada: 0, devuelta: 0, devolvible: l.cantidad, precioUnitario: l.precioUnitario, descuento: l.descuento, descuento2: l.descuento2, sinPrecio: !!l.sinPrecio, codigoIva: l.codigoIva ?? null,
        lotes: l.lotes.map((x) => ({ codigo: x.codigo, devolvible: x.cantidad, existencias: x.cantidad, caducidad: null })), existencias: null, unidadStock: null,
      },
      cantidad: texto((antes ? cuanto(antes) : 0) + l.cantidad), lotes, causa: antes?.causa ?? l.causa ?? "", almacenId: antes?.almacenId ?? l.almacenId ?? "",
    });
  }
  return {
    fecha: d.fecha, causa: d.causa, explicacion: d.explicacion ?? "", compensacion: d.compensacion, autorizacion: d.autorizacion ?? "", referencia: d.referencia ?? "", almacenId: d.almacen?.id ?? "",
    transportistaId: d.transportista?.id ?? "", portes: d.portes, matricula: d.matricula ?? "", bultos: d.bultos == null ? "" : String(d.bultos), pesoKg: d.pesoKg == null ? "" : String(d.pesoKg),
    observaciones: d.observaciones ?? "", notasInternas: d.notasInternas ?? "", sale: false, partes: [...partes.values()],
    sueltos: d.lineas.filter((l) => !l.lineaAlbaranId).map((l) => ({
      clave: l.id, productoId: l.productoId ?? "", descripcion: l.descripcion, unidad: l.unidad ?? "", factor: l.factorUnidad || 1, conLotes: l.lotes.length > 0, cantidad: texto(l.cantidad), precio: precioTexto(l.precioUnitario),
      lote: l.lotes.map((x) => x.codigo).join(", "), causa: l.causa ?? "", almacenId: l.almacenId ?? "",
    })),
  };
}

/** Los lotes de un artículo sin albarán: uno para todo o, con varios números de serie, uno de cada. */
function lotesSueltos(s: ArticuloSuelto) {
  const codigos = seriesDe(s.lote);
  return !s.conLotes || codigos.length === 0 ? null : codigos.map((codigo) => ({ codigo, cantidad: codigos.length === 1 ? null : 1 }));
}
const cuerpoLineas = (f: FormularioDevolucionCompra) => [
  ...f.partes.filter((p) => cuanto(p) > 0).map((p) => ({
    lineaAlbaranId: p.linea.lineaAlbaranId, cantidad: cuanto(p), causa: p.causa || null, almacenId: p.almacenId || null,
    lotes: p.linea.lotes.length === 0 ? null : Object.entries(p.lotes).filter(([, n]) => numero(n) > 0).map(([codigo, n]) => ({ codigo, cantidad: numero(n) })),
  })),
  ...f.sueltos.map((s) => ({ productoId: s.productoId, cantidad: cuanto(s), precioUnitario: s.precio.trim() === "" ? null : numero(s.precio), causa: s.causa || null, almacenId: s.almacenId || null, lotes: lotesSueltos(s) })),
];
/** Como la entiende la API. Sin líneas cuando ya ha salido: no cambian. */
export const cuerpoDevolucionCompra = (f: FormularioDevolucionCompra, conLineas = true) => ({
  fecha: f.fecha || null, causa: f.causa || "Otra", explicacion: f.explicacion.trim() || null, compensacion: f.compensacion, autorizacion: f.autorizacion.trim() || null, referencia: f.referencia.trim() || null,
  almacenId: f.almacenId || null, transportistaId: f.transportistaId || null, portes: f.portes, matricula: f.matricula.trim() || null, bultos: f.bultos.trim() === "" ? null : Number(f.bultos), pesoKg: f.pesoKg.trim() === "" ? null : numero(f.pesoKg),
  observaciones: f.observaciones.trim() || null, notasInternas: f.notasInternas.trim() || null, lineas: conLineas ? cuerpoLineas(f) : null,
});

/** Si se devuelve más de lo que se puede, o de lo que hay en el almacén. */
export function problemaDe(p: ParteDevuelta): string {
  if (cuanto(p) > p.linea.devolvible) return `Máximo ${cantidad(p.linea.devolvible)}`;
  return p.linea.existencias !== null && !p.almacenId && enStock(p) > p.linea.existencias ? "Existencias insuficientes" : "";
}

/** Lo que impide registrarla. */
export function faltaEnDevolucionCompra(f: FormularioDevolucionCompra, conLineas = true): string {
  if (!f.causa) return "Indica la causa de la devolución.";
  if (f.causa === "Otra" && !f.explicacion.trim()) return "La causa «Otra» requiere una explicación.";
  if (!conLineas) return "";
  const partes = f.partes.filter((p) => cuanto(p) > 0);
  if (partes.length + f.sueltos.length === 0) return "Indica la cantidad devuelta de alguna línea.";
  const deMas = partes.find((p) => cuanto(p) > p.linea.devolvible);
  if (deMas) return `De «${deMas.linea.descripcion}» se pueden devolver ${cantidad(deMas.linea.devolvible)}.`;
  const sinCantidad = f.sueltos.find((s) => !(cuanto(s) > 0));
  if (sinCantidad) return `Indica la cantidad de «${sinCantidad.descripcion}».`;
  const sinLote = f.sueltos.find((s) => s.conLotes && seriesDe(s.lote).length === 0);
  return sinLote ? `Indica el lote de «${sinLote.descripcion}».` : "";
}

// ---------------------------------------------------------------------------- El abono

/** Lo que falta por abonar de una línea devuelta, con la de la factura en la que se cobró, si se sabe. */
export interface LineaPorAbonarDevuelta {
  lineaDevolucionId: string; facturaId: string | null; lineaFacturaId: string | null; productoId: string | null; referenciaProveedor: string | null; descripcion: string; cantidad: number; unidad: string | null;
  precioUnitario: number; descuento: number; descuento2: number; codigoIva: string | null;
}
/** Con qué se empieza la rectificativa que abona una devolución (GET /compras/devoluciones/{id}/abono). */
export interface AbonoDeDevolucion { devolucionId: string; numeroCompleto: string; proveedorId: string | null; proveedorTexto: string; divisa: string; causa: CausaRectificacionCompra; lineas: LineaPorAbonarDevuelta[] }

/** Las facturas en las que se cobró lo que se abona. */
export const facturasPorAbonar = (abonos: AbonoDeDevolucion[]) => [...new Set(abonos.flatMap((a) => a.lineas.flatMap((l) => l.facturaId ?? [])))];

/** La rectificativa que abona unas devoluciones: por diferencias, con una línea en negativo por cada una devuelta. Si no se sabe en qué factura se cobró ninguna, queda por indicar cuál rectifica. */
export function rectificativaDeDevoluciones(abonos: AbonoDeDevolucion[], facturas: FacturaCompra[]): { rectifica: RectificacionEscrita; lineas: LineaFacturaForm[] } {
  const lineas = abonos.flatMap((a) => a.lineas.map((l): LineaFacturaForm => {
    const devolucion = { id: a.devolucionId, lineaId: l.lineaDevolucionId, numero: a.numeroCompleto };
    const factura = facturas.find((f) => f.id === l.facturaId);
    const suya = factura?.lineas.find((x) => x.id === l.lineaFacturaId);
    if (factura && suya) return { ...lineaQueRectifica(lineaDeGuardada(suya), suya, { facturaId: factura.id, numero: factura.numeroFacturaProveedor ?? factura.numeroCompleto ?? "" }, { cantidad: l.cantidad }), devolucion };
    return {
      ...lineaDeFactura(), productoId: l.productoId ?? "", descripcion: l.descripcion, referencia: l.referenciaProveedor ?? "", cantidad: String(-l.cantidad), unidad: l.unidad ?? "", precioUnitario: precioTexto(l.precioUnitario),
      descuento: textoDescuento(l.descuento, l.descuento2), codigoIva: l.codigoIva ?? "", aMano: { precio: true, unidad: true, referencia: true }, enSuMoneda: true, devolucion,
    };
  }));
  const rectificadas = facturas.length > 0 ? facturas.map(rectificadaDe) : [rectificadaSinRegistrar()];
  return { rectifica: { ...rectificacionVacia(...rectificadas), causa: abonos[0]?.causa ?? "" }, lineas };
}
