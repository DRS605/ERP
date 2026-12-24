// Documentos de almacén: entradas, salidas, regularizaciones, consumos y traspasos con varias líneas, su motivo y su número.
import { useEffect, useState } from "react";
import { nuevaClave, type SeguimientoArticulo } from "./articulos";
import { api } from "./cliente";
import type { ArticuloLeido } from "./codigosBarras";
import { seriesDe } from "./lotes";
import { claveHueco, type Hueco } from "./movimientosStock";

export type TipoDocumento = "Entrada" | "Salida" | "Regularizacion" | "Consumo" | "Traspaso";
/** «Enviado»: un traspaso que ha salido y todavía no ha llegado del todo. */
export type EstadoDocumento = "Borrador" | "Enviado" | "Registrado" | "Anulado";
export type ClaseMotivo = "General" | "Inicial" | "Merma" | "Caducidad" | "Rotura" | "Robo" | "Muestra" | "UsoPropio" | "Inventario";

export interface MotivoAlmacen {
  id: string;
  codigo: string;
  nombre: string;
  clase: ClaseMotivo;
  paraEntradas: boolean;
  paraSalidas: boolean;
  paraRegularizaciones: boolean;
  paraConsumos: boolean;
  paraTraspasos: boolean;
  /** El documento tiene que llevar observaciones. */
  pideExplicacion: boolean;
  activo: boolean;
}

interface DatosTipo {
  valor: TipoDocumento;
  nombre: string;
  plural: string;
  /** Qué se dice al registrarlo. */
  hecho: string;
  /** Quién sale en el papel, según lo que se haga. */
  persona: string;
  /** Las otras tres cosas que cambian de un tipo a otro. */
  cantidad: string;
  uso: "paraEntradas" | "paraSalidas" | "paraRegularizaciones" | "paraConsumos" | "paraTraspasos";
}
export const TIPOS_DOCUMENTO: DatosTipo[] = [
  { valor: "Entrada", nombre: "Entrada", plural: "Entradas", hecho: "Entrada registrada", persona: "Entregado por", cantidad: "Entrada", uso: "paraEntradas" },
  { valor: "Salida", nombre: "Salida", plural: "Salidas", hecho: "Salida registrada", persona: "Recogido por", cantidad: "Salida", uso: "paraSalidas" },
  { valor: "Consumo", nombre: "Consumo interno", plural: "Consumos internos", hecho: "Consumo registrado", persona: "Recogido por", cantidad: "Consumido", uso: "paraConsumos" },
  { valor: "Regularizacion", nombre: "Regularización", plural: "Regularizaciones", hecho: "Regularización registrada", persona: "Contado por", cantidad: "Existencias reales", uso: "paraRegularizaciones" },
  { valor: "Traspaso", nombre: "Traspaso", plural: "Traspasos", hecho: "Traspaso registrado", persona: "Recogido por", cantidad: "Enviado", uso: "paraTraspasos" },
];
/** Los que se hacen en «Entradas y salidas»; los traspasos tienen su propia lista. */
export const TIPOS_SUELTOS = TIPOS_DOCUMENTO.filter((t) => t.valor !== "Traspaso");
export const datosTipo = (t: TipoDocumento) => TIPOS_DOCUMENTO.find((x) => x.valor === t) ?? TIPOS_DOCUMENTO[0];
export const nombreTipoDocumento = (t: string) => TIPOS_DOCUMENTO.find((x) => x.valor === t)?.nombre ?? t;
export const esTipoDocumento = (t: string | null | undefined): t is TipoDocumento => TIPOS_DOCUMENTO.some((x) => x.valor === t);

export const CLASES_MOTIVO: { valor: ClaseMotivo; nombre: string }[] = [
  { valor: "General", nombre: "General" },
  { valor: "Inicial", nombre: "Existencias iniciales" },
  { valor: "Merma", nombre: "Merma" },
  { valor: "Caducidad", nombre: "Caducidad" },
  { valor: "Rotura", nombre: "Rotura" },
  { valor: "Robo", nombre: "Robo o extravío" },
  { valor: "Muestra", nombre: "Muestras y donativos" },
  { valor: "UsoPropio", nombre: "Uso propio" },
  { valor: "Inventario", nombre: "Diferencia de recuento" },
];
export const nombreClaseMotivo = (c: string | null | undefined) => CLASES_MOTIVO.find((x) => x.valor === c)?.nombre ?? "";

export const ESTADOS_DOCUMENTO: Record<EstadoDocumento, { nombre: string; clase: string }> = {
  Borrador: { nombre: "Borrador", clase: "warn" },
  Enviado: { nombre: "En camino", clase: "info" },
  Registrado: { nombre: "Registrado", clase: "ok" },
  Anulado: { nombre: "Anulado", clase: "err" },
};

/** Cómo está; un traspaso registrado ya ha llegado. */
export const estadoDocumento = (d: { tipo: TipoDocumento; estado: EstadoDocumento }) => (d.tipo === "Traspaso" && d.estado === "Registrado" ? { nombre: "Recibido", clase: "ok" } : ESTADOS_DOCUMENTO[d.estado]);

export interface LineaDocumento {
  id: string;
  orden: number;
  productoId: string;
  codigo: string | null;
  articulo: string;
  unidad: string | null;
  cantidad: number;
  /** En una regularización registrada, lo que decía el programa. */
  habia: number | null;
  /** + entra, − sale. */
  variacion: number;
  ubicacionId: string | null;
  ubicacion: string | null;
  lote: string | null;
  loteId: string | null;
  caducidad: string | null;
  fechaFabricacion: string | null;
  loteProveedor: string | null;
  costeUnitario: number | null;
  /** Es lo que valía el artículo; no lo ha dicho nadie. */
  costeEstimado: boolean;
  importe: number;
  centroCosteId: string | null;
  centroCoste: string | null;
  /** Justo de esa ubicación y ese lote. */
  exacta: boolean;
  observaciones: string | null;
  /** En un traspaso, dónde se deja y qué ha sido de lo que se envió. */
  ubicacionDestinoId?: string | null;
  ubicacionDestino?: string | null;
  recibida?: number;
  /** No llegó y se dio de baja. */
  perdida?: number;
  /** Volvió al almacén del que salió. */
  devuelta?: number;
  enCamino?: number;
  /** Kilos de la línea; null si la ficha del artículo no dice lo que pesa. */
  peso?: number | null;
}

/** Una vez que llegó algo de un traspaso. */
export interface RecepcionTraspaso {
  id: string;
  orden: number;
  fecha: string;
  persona: string | null;
  observaciones: string | null;
  /** Por qué se dio de baja lo que no llegó. */
  motivoBaja: string | null;
  creadoEn: string;
  usuario: string | null;
  lineas: { lineaId: string; recibida: number; ubicacionId: string | null; ubicacion: string | null; perdida: number; devuelta: number }[];
}

/** Respuesta de GET /inventario/documentos/{id}. */
export interface DocumentoAlmacen {
  id: string;
  tipo: TipoDocumento;
  estado: EstadoDocumento;
  /** Null hasta que se registra. */
  numero: string | null;
  fecha: string;
  almacenId: string;
  almacen: string;
  motivoId: string;
  motivo: string;
  clase: ClaseMotivo | null;
  proveedorId: string | null;
  proveedor: string | null;
  referencia: string | null;
  persona: string | null;
  centroCosteId: string | null;
  centroCoste: string | null;
  proyectoId: string | null;
  proyecto: string | null;
  observaciones: string | null;
  /** Lo que cambia el valor del almacén, con su signo. */
  importe: number;
  creadoPorNombre: string | null;
  creadoEn: string;
  registradoPorNombre: string | null;
  registradoEn: string | null;
  anuladoPorNombre: string | null;
  anuladoEn: string | null;
  motivoAnulacion: string | null;
  lineas: LineaDocumento[];
  /** En un traspaso, a dónde va y quién lo lleva. */
  almacenDestinoId?: string | null;
  almacenDestino?: string | null;
  /** Se envía ahora y se recibe cuando llega. */
  recepcionAparte?: boolean;
  transportistaId?: string | null;
  transportista?: string | null;
  matricula?: string | null;
  bultos?: number | null;
  peso?: number | null;
  recepciones?: RecepcionTraspaso[];
  /** De una regularización, el recuento del que sale. */
  recuentoId?: string | null;
}

/** Un documento en la lista. */
export interface ResumenDocumento {
  id: string;
  tipo: TipoDocumento;
  estado: EstadoDocumento;
  numero: string | null;
  fecha: string;
  almacenId: string;
  almacen: string;
  motivo: string;
  proveedor: string | null;
  referencia: string | null;
  persona: string | null;
  /** El primero y cuántos más. */
  articulos: string;
  lineas: number;
  importe: number;
  usuario: string | null;
  almacenDestinoId?: string | null;
  almacenDestino?: string | null;
  /** Cuándo llegó lo último de un traspaso. */
  llego?: string | null;
  /** No llegó todo lo que salió. */
  conDiferencias?: boolean;
}
export interface ListaDocumentos { documentos: ResumenDocumento[]; hayMas: boolean }

/** Una línea propuesta para dar de baja lo que hay de un lote en un sitio. */
export interface LineaPropuesta {
  productoId: string;
  codigo: string | null;
  articulo: string;
  unidad: string | null;
  cantidad: number;
  ubicacionId: string | null;
  ubicacion: string | null;
  lote: string | null;
  caducidad: string | null;
}
export interface PropuestaBaja { almacenId: string; almacen: string; lineas: LineaPropuesta[] }

// ---------------------------------------------------------------------------- La lista

export interface FiltrosDocumentos { tipo: "" | TipoDocumento; estado: "" | EstadoDocumento; almacenId: string; motivoId: string; desde: string; hasta: string; texto: string }
export const SIN_FILTROS_DOCUMENTOS: FiltrosDocumentos = { tipo: "", estado: "", almacenId: "", motivoId: "", desde: "", hasta: "", texto: "" };

/** «?clave=valor…» con lo que tenga valor. */
export function consultaDe(filtros: object): string {
  const q = new URLSearchParams();
  for (const [clave, valor] of Object.entries(filtros)) if (typeof valor === "string" && valor.trim()) q.set(clave, valor.trim());
  const texto = q.toString();
  return texto && `?${texto}`;
}

/** La lista en la que está cada tipo. */
export const listaDeTipo = (tipo: TipoDocumento) => (tipo === "Traspaso" ? "/traspasos" : "/documentos-almacen");
/** La dirección de un documento nuevo, con lo que ya se sabe de él. */
export const rutaDocumentoNuevo = (datos: { tipo: TipoDocumento; almacenId?: string; almacenDestinoId?: string; baja?: "caducado"; loteId?: string; productoId?: string; copia?: string }) => `${listaDeTipo(datos.tipo)}/nuevo${consultaDe(datos)}`;

// ---------------------------------------------------------------------------- Lo que se escribe

/** Qué se sabe del artículo de una línea. */
export interface ArticuloLinea { id: string; referencia?: string | null; nombre: string; unidad?: string | null; seguimiento?: SeguimientoArticulo; controlarStock?: boolean }

/** Sacar de donde toque según la ficha del artículo. */
export const DE_DONDE_TOQUE = "";
/** Contar un sitio o un lote que no está en la lista. */
export const OTRO_SITIO = "otro";

export interface LineaEscrita {
  clave: string;
  articulo: ArticuloLinea | null;
  cantidad: string;
  /** De dónde sale o qué se cuenta: un hueco (claveHueco), de donde toque u otro sitio. */
  origen: string;
  /** En una entrada, la ubicación a la que va; en otro sitio, la que se cuenta. */
  ubicacionId: string;
  /** En un traspaso, la ubicación en la que se deja. */
  destinoId: string;
  /** En una entrada, el lote (o los números de serie, uno por línea). */
  lote: string;
  caducidad: string;
  fabricado: string;
  loteProveedor: string;
  coste: string;
  observaciones: string;
}
export const lineaEscrita = (cambio: Partial<LineaEscrita> = {}): LineaEscrita => ({
  clave: nuevaClave(), articulo: null, cantidad: "", origen: DE_DONDE_TOQUE, ubicacionId: "", destinoId: "", lote: "", caducidad: "", fabricado: "", loteProveedor: "", coste: "", observaciones: "", ...cambio,
});

/** De un lote concreto, esté donde esté. */
const DE_LOTE = "lote:";
export const origenDeLote = (lote: string) => DE_LOTE + lote;
export const loteDelOrigen = (origen: string) => (origen.startsWith(DE_LOTE) ? origen.slice(DE_LOTE.length) : null);

const texto = (n: number | null) => (n === null ? "" : String(n));
/** El número de un campo numérico; null si está vacío. */
export const numero = (t: string) => (t.trim() && Number.isFinite(Number(t)) ? Number(t) : null);

/** Las líneas guardadas, para seguir escribiéndolas. */
export const lineasDe = (d: Pick<DocumentoAlmacen, "tipo" | "lineas">): LineaEscrita[] => d.lineas.map((l) => lineaEscrita({
  articulo: { id: l.productoId, referencia: l.codigo, nombre: l.articulo, unidad: l.unidad },
  cantidad: String(l.cantidad),
  origen: d.tipo === "Entrada" ? DE_DONDE_TOQUE : l.exacta || d.tipo === "Regularizacion" ? claveHueco(l) : l.lote ? origenDeLote(l.lote) : DE_DONDE_TOQUE,
  ubicacionId: l.ubicacionId ?? "", destinoId: l.ubicacionDestinoId ?? "", lote: l.lote ?? "", caducidad: l.caducidad ?? "", fabricado: l.fechaFabricacion ?? "", loteProveedor: l.loteProveedor ?? "",
  coste: l.costeEstimado ? "" : texto(l.costeUnitario), observaciones: l.observaciones ?? "",
}));

/** Las de un documento parecido: qué y cuánto, pero ni el sitio ni el lote ni el coste, que son de cada vez. */
export function lineasCopiadas(d: Pick<DocumentoAlmacen, "tipo" | "lineas">): LineaEscrita[] {
  const porArticulo = new Map<string, LineaEscrita>();
  for (const l of d.lineas) {
    const ya = porArticulo.get(l.productoId);
    // Una regularización se vuelve a contar entera.
    const cantidad = d.tipo === "Regularizacion" ? "" : String((ya ? Number(ya.cantidad) : 0) + l.cantidad);
    porArticulo.set(l.productoId, lineaEscrita({ ...ya, articulo: { id: l.productoId, referencia: l.codigo, nombre: l.articulo, unidad: l.unidad }, cantidad }));
  }
  return [...porArticulo.values()];
}

export const lineasPropuestas = (p: PropuestaBaja): LineaEscrita[] => p.lineas.map((l) => lineaEscrita({
  articulo: { id: l.productoId, referencia: l.codigo, nombre: l.articulo, unidad: l.unidad }, cantidad: String(l.cantidad), origen: claveHueco(l), ubicacionId: l.ubicacionId ?? "", lote: l.lote ?? "",
}));

/** Lo leído con el lector: suma a su línea si ya está, o añade una. */
export function conLeidoAlmacen(lineas: LineaEscrita[], l: ArticuloLeido, tipo: TipoDocumento): LineaEscrita[] {
  const lote = (l.producto.seguimiento === "Serie" ? l.serie ?? l.lote : l.lote) ?? "";
  const serie = l.producto.seguimiento === "Serie" && tipo === "Entrada";
  const suya = (x: LineaEscrita) => x.articulo?.id === l.producto.id && (serie || !lote || x.lote === lote || (tipo !== "Entrada" && loteDelOrigen(x.origen) === lote));
  const ya = lineas.find(suya);
  if (ya) {
    return lineas.map((x) => x !== ya ? x : {
      ...x, cantidad: String((numero(x.cantidad) ?? 0) + l.cantidad), ...(serie && lote && { lote: [...seriesDe(x.lote), lote].join("\n") }),
    });
  }
  const nueva = lineaEscrita({
    articulo: l.producto, cantidad: String(l.cantidad), lote, caducidad: tipo === "Entrada" ? l.caducidad ?? "" : "",
    origen: tipo !== "Entrada" && lote ? origenDeLote(lote) : DE_DONDE_TOQUE,
  });
  const vacias = lineas.filter((x) => !x.articulo);
  return [...lineas.filter((x) => x.articulo), nueva, ...vacias.slice(1)];
}

/** El hueco elegido en una línea. */
export const huecoDe = (l: Pick<LineaEscrita, "origen">, huecos: Hueco[]) => huecos.find((h) => claveHueco(h) === l.origen);

export interface CuerpoLinea {
  productoId: string;
  cantidad: number;
  ubicacionId: string | null;
  lote: string | null;
  caducidad?: string | null;
  fechaFabricacion?: string | null;
  loteProveedor?: string | null;
  costeUnitario?: number | null;
  observaciones: string | null;
  exacta?: boolean;
  ubicacionDestinoId?: string | null;
}

/** Una clave de hueco, partida en su ubicación y su lote. */
function partes(origen: string): { ubicacionId: string | null; lote: string | null } {
  const corte = origen.indexOf("|");
  return { ubicacionId: origen.slice(0, corte) || null, lote: origen.slice(corte + 1) || null };
}

/** Lo que se envía de las líneas. Lanza lo que falte, diciendo en cuál; en un borrador se puede quedar una sin artículo. */
export function cuerpoLineas(tipo: TipoDocumento, lineas: LineaEscrita[]): CuerpoLinea[] {
  const cuerpo: CuerpoLinea[] = [];
  lineas.forEach((l, i) => {
    const escrita = l.cantidad.trim() || l.lote.trim() || l.observaciones.trim();
    if (!l.articulo) {
      if (escrita) throw new Error(`Línea ${i + 1}: selecciona el artículo.`);
      return;
    }
    const de = `Línea ${i + 1}, ${l.articulo.nombre}`;
    const cantidad = numero(l.cantidad);
    if (cantidad === null || cantidad < 0 || (cantidad === 0 && tipo !== "Regularizacion")) {
      throw new Error(tipo === "Regularizacion" ? `${de}: indica la cantidad, aunque sea cero.` : `${de}: la cantidad debe ser mayor que cero.`);
    }
    const observaciones = l.observaciones.trim() || null;
    if (tipo === "Entrada") {
      const coste = l.coste.trim() ? numero(l.coste) : null;
      if (l.coste.trim() && (coste === null || coste < 0)) throw new Error(`${de}: el coste no es un número.`);
      const comun = {
        productoId: l.articulo.id, ubicacionId: l.ubicacionId || null, caducidad: l.caducidad || null, fechaFabricacion: l.fabricado || null, loteProveedor: l.loteProveedor.trim() || null,
        costeUnitario: coste, observaciones,
      };
      if (l.articulo.seguimiento !== "Serie") {
        cuerpo.push({ ...comun, cantidad, lote: l.lote.trim() || null });
        return;
      }
      const series = seriesDe(l.lote);
      if (series.length !== cantidad) throw new Error(`${de}: entran ${cantidad} y hay ${series.length} ${series.length === 1 ? "número" : "números"} de serie. Se requiere uno por unidad.`);
      cuerpo.push(...series.map((lote) => ({ ...comun, cantidad: 1, lote })));
      return;
    }
    const lote = loteDelOrigen(l.origen);
    const destino = tipo === "Traspaso" && { ubicacionDestinoId: l.destinoId || null };
    if (l.origen === DE_DONDE_TOQUE && tipo === "Regularizacion") throw new Error(`${de}: indica la ubicación o el lote contado.`);
    if (l.origen === DE_DONDE_TOQUE || lote !== null) cuerpo.push({ productoId: l.articulo.id, cantidad, ubicacionId: null, lote, observaciones, exacta: false, ...destino });
    else if (l.origen === OTRO_SITIO) cuerpo.push({ productoId: l.articulo.id, cantidad, ubicacionId: l.ubicacionId || null, lote: l.lote.trim() || null, caducidad: l.caducidad || null, observaciones, exacta: true });
    else cuerpo.push({ productoId: l.articulo.id, cantidad, ...partes(l.origen), observaciones, exacta: true, ...destino });
  });
  return cuerpo;
}

// ---------------------------------------------------------------------------- Motivos

export const motivoVale = (m: MotivoAlmacen, tipo: TipoDocumento) => m[datosTipo(tipo).uso];

/** Los motivos de la empresa, también los de baja; vacío mientras llegan o si no se pueden leer. */
export function useMotivosAlmacen(): [MotivoAlmacen[], () => void] {
  const [motivos, setMotivos] = useState<MotivoAlmacen[]>([]);
  const [vez, setVez] = useState(0);
  useEffect(() => {
    let vigente = true;
    api.get<MotivoAlmacen[]>("/inventario/motivos").then((l) => vigente && setMotivos(Array.isArray(l) ? l : [])).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [vez]);
  return [motivos, () => setVez((v) => v + 1)];
}

// ---------------------------------------------------------------------------- Todos los movimientos

export interface MovimientoStock {
  id: string;
  fecha: string;
  creadoEn: string;
  tipo: string;
  productoId: string;
  codigo: string | null;
  articulo: string;
  unidad: string | null;
  almacenId: string;
  almacen: string;
  ubicacion: string | null;
  lote: string | null;
  loteId: string | null;
  cantidad: number;
  costeUnitario: number | null;
  importe: number | null;
  costeEstimado: boolean;
  motivo: string | null;
  referencia: string | null;
  usuario: string | null;
  origenTipo: string | null;
  origenId: string | null;
  /** Hay otro movimiento que lo deshace. */
  anulado: boolean;
  /** Deshace otro. */
  anula: boolean;
}
export interface ListaMovimientos { movimientos: MovimientoStock[]; hayMas: boolean }
export interface FiltrosMovimientos { desde: string; hasta: string; almacenId: string; tipo: string; texto: string; productoId?: string }

/** A dónde lleva el documento del que sale un movimiento; null si no tiene ficha propia. */
export const rutaOrigen = (m: Pick<MovimientoStock, "origenTipo" | "origenId">) => (m.origenTipo === "DocumentoAlmacen" && m.origenId ? `/documentos-almacen/${m.origenId}` : null);
