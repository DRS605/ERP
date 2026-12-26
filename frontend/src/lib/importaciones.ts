// Importaciones: las declaraciones aduaneras (DUA) con su IVA, sus aranceles y la factura del representante aduanero. Se registran con las facturas de compra.
import type { RepartoCargo } from "./cargosVenta";
import type { DocumentoDeFactura, FacturaCompra, FacturaCompraEnLista, ImputacionCoste } from "./facturasCompra";
import { hoyIso } from "./hoy";
import { redondear } from "./redondeo";

export type ClaseDua = "Importacion" | "Complementaria" | "Rectificacion";
export type PagoDua = "Representante" | "Aduana";
export type SituacionDua = "PendienteAprobacion" | "PorLiquidar" | "Liquidado" | "PorPagar" | "Pagado" | "AFavor" | "SinPago" | "Anulado";

export const CLASES_DUA: Record<ClaseDua, { nombre: string; titulo: string }> = {
  Importacion: { nombre: "Declaración de importación", titulo: "DUA" },
  Complementaria: { nombre: "Liquidación complementaria", titulo: "Liquidación complementaria" },
  Rectificacion: { nombre: "Rectificación de la declaración", titulo: "DUA rectificado" },
};
export const PAGOS_DUA: Record<PagoDua, string> = { Representante: "Representante aduanero", Aduana: "Directo a la aduana" };
export const SITUACIONES_DUA: Record<SituacionDua, { nombre: string; clase: string }> = {
  PendienteAprobacion: { nombre: "Pendiente de aprobación", clase: "warn" },
  PorLiquidar: { nombre: "Pendiente de liquidar", clase: "warn" },
  Liquidado: { nombre: "Liquidado", clase: "ok" },
  PorPagar: { nombre: "Pendiente de pago", clase: "warn" },
  Pagado: { nombre: "Pagado", clase: "ok" },
  AFavor: { nombre: "A favor", clase: "info" },
  SinPago: { nombre: "Sin importe a pagar", clase: "ok" },
  Anulado: { nombre: "Anulado", clase: "err" },
};

/** Los conceptos de una declaración que no son IVA, con su código. */
export const GRAVAMENES = [
  { codigo: "A00", nombre: "Derechos de importación" },
  { codigo: "A20", nombre: "Derechos adicionales" },
  { codigo: "A30", nombre: "Derechos antidumping definitivos" },
  { codigo: "A35", nombre: "Derechos antidumping provisionales" },
  { codigo: "A40", nombre: "Derechos compensatorios definitivos" },
  { codigo: "A45", nombre: "Derechos compensatorios provisionales" },
];

export interface FacturaImportada { facturaId: string; numero: string; numeroProveedor: string | null; proveedor: string | null; fecha: string; /** En euros. */ total: number }
/** Los datos aduaneros de una factura de compra que es una declaración. */
export interface DatosDua {
  clase: ClaseDua; aduana: string | null; valorEnAduana: number | null; pago: PagoDua; diferido: boolean; facturas: FacturaImportada[];
  /** La declaración que rectifica o complementa. */
  anterior?: { duaId: string | null; numero: string; fecha: string | null } | null;
  /** Lo que se paga en la aduana. */
  liquidado: number;
}
export interface DuaDeFactura { id: string; numero: string; mrn: string; clase: ClaseDua; fechaAdmision: string; estado: string }
export interface FacturaQueLiquida { id: string; numero: string }

/** Una fila de la lista (GET /compras/importaciones). Los importes, en euros. */
export interface DuaEnLista {
  id: string; numero: string; mrn: string; clase: ClaseDua; fecha: string; fechaAdmision: string; aduana: string | null; pago: PagoDua; representanteId: string | null; representante: string | null; facturas: FacturaImportada[];
  valorEnAduana: number | null; base: number; cuota: number; diferido: boolean; aranceles: number; liquidado: number; situacion: SituacionDua; liquidaciones: FacturaQueLiquida[]; adjuntos: number;
}
export interface ListaDuas { declaraciones: DuaEnLista[]; hayMas: boolean }

/** Con qué se empieza una declaración (GET /compras/importaciones/nueva). */
export interface InicioDua {
  pendientes: FacturaCompraEnLista[]; facturas: FacturaImportada[]; albaranes: DocumentoDeFactura[]; valorEnAduana: number; impuestos: { codigoIva: string; base: number }[];
  representante: { id: string | null; nombre: string | null }; aduana: string | null; pago: PagoDua; diferido: boolean;
}

export interface FiltrosDuas { texto: string; situacion: string; proveedorId: string; desde: string; hasta: string }
export function filtrosDeDuas(q: URLSearchParams): FiltrosDuas {
  const de = (clave: string) => q.get(clave) ?? "";
  return { texto: de("texto"), situacion: de("situacion") in SITUACIONES_DUA ? de("situacion") : "", proveedorId: de("proveedorId"), desde: de("desde"), hasta: de("hasta") };
}

// ---------------------------------------------------------------------------- Lo que se escribe

export interface GravamenEscrito { clave: number; id?: string; codigo: string; descripcion: string; importe: string; cuenta: string }
/** El IVA de un tipo. Vacío: el que sale del valor en aduana, los aranceles y la base. */
export interface TipoEscrito { codigoIva: string; /** Lo que vale su mercancía: con ello se reparten los aranceles entre los tipos. */ mercancia: number; base: string; cuota: string; recargo: string; deducible: string }
export interface FormularioDua {
  clase: ClaseDua; numero: string; fechaAdmision: string; fecha: string; aduana: string; valorEnAduana: string; pago: PagoDua; diferido: boolean;
  representante: { id: string; nombre: string } | null; formaPagoId: string; centroCosteId: string;
  /** La declaración que rectifica o complementa. Sin id, una que no está registrada. */
  anteriorId: string; anteriorNumero: string; anteriorFecha: string;
  facturas: FacturaImportada[]; gravamenes: GravamenEscrito[]; impuestos: TipoEscrito[];
  /** Los albaranes a cuyo coste van los aranceles y lo que no se deduce. */
  imputa: ImputacionCoste | null; notasInternas: string;
}

/** La cuenta de compras: los derechos de importación forman parte del precio de adquisición. */
export const CUENTA_DE_ARANCELES = "600";
let clave = 0;
export const gravamenVacio = (codigo = "A00"): GravamenEscrito => ({ clave: ++clave, codigo, descripcion: GRAVAMENES.find((g) => g.codigo === codigo)?.nombre ?? "", importe: "", cuenta: CUENTA_DE_ARANCELES });
export const tipoVacio = (codigoIva: string, mercancia = 0): TipoEscrito => ({ codigoIva, mercancia, base: "", cuota: "", recargo: "", deducible: "" });

export const duaVacio = (clase: ClaseDua = "Importacion"): FormularioDua => ({
  clase, numero: "", fechaAdmision: hoyIso(), fecha: hoyIso(), aduana: "", valorEnAduana: "", pago: "Representante", diferido: false, representante: null, formaPagoId: "", centroCosteId: "",
  anteriorId: "", anteriorNumero: "", anteriorFecha: "", facturas: [], gravamenes: [gravamenVacio()], impuestos: [], imputa: null, notasInternas: "",
});

const num = (v: string) => (v.trim() === "" ? null : Number(v));
export const sumaGravamenes = (f: Pick<FormularioDua, "gravamenes">) => redondear(f.gravamenes.reduce((t, g) => t + (num(g.importe) ?? 0), 0));

/** Las bases calculadas: el valor en aduana y los aranceles, repartidos según lo que vale la mercancía de cada tipo. */
export function basesCalculadas(f: Pick<FormularioDua, "impuestos" | "valorEnAduana" | "gravamenes">): number[] {
  const total = redondear((num(f.valorEnAduana) ?? 0) + sumaGravamenes(f));
  const pesos = f.impuestos.map((i) => i.mercancia);
  const suma = pesos.reduce((a, b) => a + b, 0);
  let puesto = 0;
  return f.impuestos.map((_, n) => {
    if (n === f.impuestos.length - 1) return redondear(total - puesto);
    const suya = suma > 0 ? redondear((total * pesos[n]) / suma) : n === 0 ? total : 0;
    puesto = redondear(puesto + suya);
    return suya;
  });
}

const comoImputacion = (albaranes: DocumentoDeFactura[]): ImputacionCoste | null =>
  albaranes.length === 0 ? null : { reparto: "PorImporte" as RepartoCargo, albaranes: albaranes.map((a) => ({ id: a.id, numero: a.numeroCompleto, fecha: a.fecha })) };
const mismos = (a: ImputacionCoste | null, b: ImputacionCoste | null) => (a?.albaranes.map((x) => x.id).join() ?? "") === (b?.albaranes.map((x) => x.id).join() ?? "");

/** Con otras facturas cambia lo que salía de ellas, y se queda lo que se ha escrito. */
export function conFacturas(f: FormularioDua, antes: InicioDua | null, ahora: InicioDua, general: string): FormularioDua {
  const valor = antes && antes.facturas.length > 0 ? String(antes.valorEnAduana) : "";
  const escritos = new Map(f.impuestos.map((i) => [i.codigoIva, i]));
  const tipos = ahora.impuestos.map((i) => ({ ...(escritos.get(i.codigoIva) ?? tipoVacio(i.codigoIva)), mercancia: i.base }));
  const propios = f.impuestos.filter((i) => (i.base !== "" || i.cuota !== "") && !ahora.impuestos.some((x) => x.codigoIva === i.codigoIva)).map((i) => ({ ...i, mercancia: 0 }));
  const impuestos = [...tipos, ...propios];
  return {
    ...f, facturas: ahora.facturas, valorEnAduana: f.valorEnAduana === valor || f.valorEnAduana === "" ? (ahora.facturas.length > 0 ? String(ahora.valorEnAduana) : "") : f.valorEnAduana,
    impuestos: impuestos.length > 0 ? impuestos : [tipoVacio(general)], imputa: mismos(f.imputa, comoImputacion(antes?.albaranes ?? [])) ? comoImputacion(ahora.albaranes) : f.imputa,
  };
}
/** Lo habitual en las anteriores. */
export const conLoHabitual = (f: FormularioDua, inicio: InicioDua): FormularioDua => ({
  ...f, aduana: f.aduana || (inicio.aduana ?? ""), pago: inicio.pago, diferido: inicio.diferido,
  representante: inicio.representante.id ? { id: inicio.representante.id, nombre: inicio.representante.nombre ?? "" } : f.representante,
});

/** Lo que la rectificación o la liquidación complementaria toma de su declaración: lo demás son diferencias. */
export const deAnterior = (f: FormularioDua, a: FacturaCompra, general: string): FormularioDua => ({
  ...f, anteriorId: a.id, anteriorNumero: a.numeroFacturaProveedor ?? "", anteriorFecha: a.fechaFactura ?? "", numero: f.clase === "Rectificacion" ? a.numeroFacturaProveedor ?? "" : f.numero, aduana: a.dua?.aduana ?? "", pago: a.dua?.pago ?? "Representante",
  diferido: !!a.dua?.diferido, representante: a.proveedorId ? { id: a.proveedorId, nombre: a.proveedorTexto ?? "" } : null, facturas: a.dua?.facturas ?? [], valorEnAduana: "",
  impuestos: a.desglose.length > 0 ? a.desglose.map((d) => tipoVacio(d.codigoIva, d.base)) : [tipoVacio(general)], imputa: a.lineas.find((l) => l.imputa?.albaranes.length)?.imputa ?? null,
});

const cuotaCalculada = (base: number, porcentaje: number) => redondear((base * porcentaje) / 100);
/** Una declaración registrada, para corregirla. */
export function formularioDeDua(f: FacturaCompra): FormularioDua {
  const d = f.dua!;
  const valorEnAduana = d.valorEnAduana === null ? "" : String(d.valorEnAduana);
  const gravamenes = f.lineas.length === 0 ? [gravamenVacio()]
    : f.lineas.map((l, n) => ({ clave: -1 - n, id: l.id, codigo: l.referenciaProveedor ?? "", descripcion: l.descripcion, importe: l.importe === 0 ? "" : String(l.importe), cuenta: l.cuenta ?? "" }));
  // Si las bases son las que salen del valor en aduana y los aranceles, siguen saliendo de ellos al corregirlos.
  const calculadas = basesCalculadas({ valorEnAduana, gravamenes, impuestos: f.desglose.map((x) => tipoVacio(x.codigoIva, x.base)) });
  const propias = f.desglose.some((x, n) => x.base !== calculadas[n]);
  return {
    clase: d.clase, numero: f.numeroFacturaProveedor ?? "", fechaAdmision: f.fechaFactura ?? f.fecha, fecha: f.fecha, aduana: d.aduana ?? "", valorEnAduana, pago: d.pago,
    diferido: d.diferido, representante: d.pago === "Representante" && f.proveedorId ? { id: f.proveedorId, nombre: f.proveedorTexto ?? "" } : null, formaPagoId: f.formaPagoId ?? "",
    centroCosteId: f.lineas.find((l) => l.centroCosteId)?.centroCosteId ?? "", anteriorId: d.anterior?.duaId ?? "", anteriorNumero: d.anterior?.numero ?? "",
    anteriorFecha: d.anterior?.fecha ?? "", facturas: d.facturas,
    gravamenes,
    impuestos: f.desglose.map((x) => ({
      codigoIva: x.codigoIva, mercancia: x.base, base: propias ? String(x.base) : "", cuota: x.cuota === cuotaCalculada(x.base, x.porcentajeIva) ? "" : String(x.cuota), recargo: x.recargo === cuotaCalculada(x.base, x.porcentajeRecargo) ? "" : String(x.recargo),
      deducible: x.porcentajeDeducible === 100 ? "" : String(x.porcentajeDeducible),
    })),
    imputa: f.lineas.find((l) => l.imputa?.albaranes.length)?.imputa ?? null, notasInternas: f.notasInternas ?? "",
  };
}

/** Como la recibe la API. */
export function cuerpoDua(f: FormularioDua) {
  const bases = basesCalculadas(f);
  const imputa = { reparto: f.imputa?.reparto ?? "PorImporte", albaranes: f.imputa?.albaranes.map((a) => a.id) ?? [] };
  const aduana = f.pago === "Aduana";
  return {
    proveedorId: aduana ? null : f.representante?.id ?? null, numeroFacturaProveedor: f.numero.trim() || null, fechaFactura: f.fechaAdmision || null, fecha: f.fecha || null, formaPagoId: aduana ? f.formaPagoId || null : null,
    notasInternas: f.notasInternas.trim() || null,
    lineas: f.gravamenes.map((g) => ({
      id: g.id ?? null, descripcion: g.descripcion.trim() || null, cantidad: 1, precioUnitario: num(g.importe) ?? 0, referenciaProveedor: g.codigo || null, cuenta: g.cuenta.trim() || null, centroCosteId: f.centroCosteId || null, imputa,
    })),
    dua: {
      clase: f.clase, pago: f.pago, diferido: f.diferido, aduana: f.aduana.trim() || null, valorEnAduana: num(f.valorEnAduana), facturas: f.facturas.map((x) => x.facturaId),
      anteriorId: f.anteriorId || null, anteriorNumero: f.anteriorId ? null : f.anteriorNumero.trim() || null, anteriorFecha: f.anteriorId ? null : f.anteriorFecha || null,
      impuestos: f.impuestos.map((i, n) => ({ codigoIva: i.codigoIva, base: num(i.base) ?? bases[n], cuota: num(i.cuota), recargo: num(i.recargo), porcentajeDeducible: num(i.deducible) })),
    },
  };
}
/** Lo que falta para registrarla. */
export function faltaEnDua(f: FormularioDua): string | null {
  if (!f.numero.trim()) return f.clase === "Complementaria" ? "Indica el número de la liquidación." : "Indica el número de referencia (MRN) de la declaración.";
  if (f.pago === "Representante" && !f.representante) return "Selecciona el representante aduanero.";
  if (f.clase === "Complementaria" && !f.anteriorId && !f.anteriorNumero.trim()) return "Indica la declaración a la que corresponde.";
  return null;
}
const NUMEROS: Record<ClaseDua, { valido: RegExp; ejemplo: string }> = {
  Importacion: { valido: /^[0-9]{2}[A-Z]{2}[A-Z0-9]{14}$/, ejemplo: "00ES00000000000000" }, Rectificacion: { valido: /^[0-9]{2}[A-Z]{2}[A-Z0-9]{14}$/, ejemplo: "00ES00000000000000" },
  Complementaria: { valido: /^(LC|QZC|QRC|QCL|Q7C|A01|A02)[A-Z0-9]{3,40}$/, ejemplo: "LC000" },
};
/** Para calcularla mientras se escribe: el número, el representante y la declaración anterior no cambian los importes y aún pueden faltar. Null si no hay nada que calcular. */
export function duaPorCalcular(f: FormularioDua, facturaId?: string) {
  if (sumaGravamenes(f) === 0 && f.impuestos.every((i, n) => (num(i.base) ?? basesCalculadas(f)[n]) === 0)) return null;
  const { valido, ejemplo } = NUMEROS[f.clase];
  const cuerpo = cuerpoDua(f);
  const numero = f.numero.trim().toUpperCase().replace(/[\s.-]/g, "");
  return {
    facturaId: facturaId ?? null,
    factura: {
      ...cuerpo, numeroFacturaProveedor: valido.test(numero) ? numero : ejemplo,
      dua: { ...cuerpo.dua, pago: cuerpo.proveedorId ? f.pago : ("Aduana" as PagoDua), ...(f.clase !== "Importacion" && !f.anteriorId && !f.anteriorNumero.trim() && { anteriorNumero: "00ES00000000000000" }) },
    },
  };
}

/** En qué está una declaración: si su representante ya la ha facturado o, si la paga la empresa, si se ha pagado. */
export function situacionDeDua(f: FacturaCompra, liquidaciones: FacturaQueLiquida[], pendiente: number | null): SituacionDua | null {
  if (f.estado === "Anulado") return "Anulado";
  if (f.estado === "PendienteAprobacion") return "PendienteAprobacion";
  const liquidado = f.dua?.liquidado ?? 0;
  if (liquidado === 0) return "SinPago";
  if (f.dua?.pago === "Representante") return liquidaciones.length > 0 ? "Liquidado" : "PorLiquidar";
  return pendiente === null ? null : pendiente === 0 ? "Pagado" : pendiente < 0 ? "AFavor" : "PorPagar";
}
