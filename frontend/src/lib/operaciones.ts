// Los cobros, los pagos, los traspasos y los movimientos directos: tipos de la API, nombres y cálculo del importe.
import { inicioDeMes, hoyIso } from "./hoy";
import { esEuro } from "./moneda";
import { redondear } from "./redondeo";
import { sesion } from "./sesion";

export const RUTA_OPERACIONES = "/tesoreria/operaciones";

export type SentidoCartera = "Cobro" | "Pago";
export type TipoOperacion = SentidoCartera | "Traspaso" | "Apunte";
export type EstadoOperacion = "Registrada" | "Anulada";
export type OrigenOperacion = "Manual" | "Mostrador" | "Remesa" | "RemesaPago" | "Efecto" | "Anterior";
export type TipoDocumentoTesoreria = "Factura" | "Gasto" | "CarteraInicial";

/** Los cobros los gestiona quien puede cobrar; el resto, quien puede pagar. */
export const gestiona = (tipo: TipoOperacion) => sesion.tienePermiso(tipo === "Cobro" ? "cobro.registrar" : "pago.registrar");
export const consulta = (tipo: TipoOperacion) => gestiona(tipo) || sesion.tienePermiso("informe.leer");

/** El pagaré, el cheque o la letra con el que está documentado un vencimiento, o parte de él. */
export interface EfectoDeVencimiento { id: string; clase: "Pagare" | "Cheque" | "Letra"; numero: string; vencimiento: string; importe: number; nombre: string }

/** Un vencimiento pendiente (GET /tesoreria/cartera). En negativo, un saldo a favor del cliente o de la empresa. */
export interface LineaCartera {
  tipo: TipoDocumentoTesoreria; documentoId: string; numero: string; registro: string | null; concepto: string | null; terceroId: string | null; tercero: string; emision: string;
  /** Null si vence de una vez. */
  vencimiento: number | null; plazos: number; vence: string; importe: number; pendiente: number; divisa: string; pendienteDivisa: number | null; diasVencido: number;
  formaPago: string | null; medio: string | null; cuentaBancariaId: string | null;
  /** La remesa en la que está: de adeudos o, si es un pago, de pagos. */
  remesa: number | null; remesaId?: string | null;
  /** El pagaré, el cheque o la letra que lo documenta. */
  efecto?: EfectoDeVencimiento | null;
  /** El banco lo ha anticipado con su remesa. */
  descontado?: boolean;
  /** Cuántas veces lo ha devuelto el banco, la última fecha y su motivo. */
  devoluciones?: number; devuelto?: string | null; motivoDevolucion?: string | null;
}
export interface Cartera { alaFecha: string; pendiente: number; vencido: number; aFavor: number; lineas: LineaCartera[]; hayMas: boolean }

export interface Lugar { id: string; nombre: string }
export interface PartidaOperacion {
  tipo: TipoDocumentoTesoreria; documentoId: string; numero: string; vencimiento: number | null; importe: number; divisa: string | null; importeDivisa: number | null; diferenciaCambio: number; terceroId: string | null;
  tercero: string | null;
}
export interface ConceptoAplicado { concepto: string; descripcion: string; importe: number; cargo: boolean; cuenta: string }
export interface Operacion {
  id: string; numero: string; tipo: TipoOperacion; fecha: string; estado: EstadoOperacion; origen: OrigenOperacion; importe: number; cuenta: Lugar | null; caja: Lugar | null; turnoCajaId: string | null;
  destinoCuenta: Lugar | null; destinoCaja: Lugar | null; importeDestino: number; medio: string | null; referencia: string | null; notas: string | null; terceroId: string | null; tercero: string | null;
  partidas: PartidaOperacion[]; conceptos: ConceptoAplicado[]; registradoPor: string; creadoEn: string; motivoAnulacion: string | null; anuladaPor: string | null; anuladaEn: string | null;
  /** Por qué no se puede anular. Null si se puede. */
  noSeAnula: string | null;
  tieneAsiento: boolean;
}
export interface OperacionEnLista {
  id: string; numero: string; tipo: TipoOperacion; fecha: string; estado: EstadoOperacion; origen: OrigenOperacion; importe: number; cuenta: string | null; destino: string | null; medio: string | null; referencia: string | null;
  terceroId: string | null; tercero: string | null; documentos: string[]; cuantosDocumentos: number; concepto: string | null;
}
export interface ListaOperaciones { operaciones: OperacionEnLista[]; hayMas: boolean }

/** GET /tesoreria/cuentas-bancarias/{id}/movimientos */
export interface ExtractoCuenta { desde: string; hasta: string; saldoAnterior: number; entradas: number; salidas: number; saldoFinal: number; movimientos: { operacion: OperacionEnLista; importe: number; saldo: number }[] }

export const TIPOS_OPERACION: { valor: TipoOperacion; nombre: string }[] = [
  { valor: "Cobro", nombre: "Cobro" }, { valor: "Pago", nombre: "Pago" }, { valor: "Traspaso", nombre: "Traspaso" }, { valor: "Apunte", nombre: "Movimiento directo" },
];
export const nombreTipo = (tipo: TipoOperacion) => TIPOS_OPERACION.find((t) => t.valor === tipo)?.nombre ?? tipo;
const ORIGENES: Record<OrigenOperacion, string> = { Manual: "", Mostrador: "Mostrador", Remesa: "Remesa de adeudos", RemesaPago: "Remesa de pagos", Efecto: "Pagaré o cheque", Anterior: "Anterior a la numeración" };
export const nombreOrigen = (origen: OrigenOperacion) => ORIGENES[origen] ?? "";

const MEDIOS: Record<string, string> = { Domiciliacion: "Domiciliación", Pagare: "Pagaré o cheque" };
export const nombreMedio = (medio: string | null | undefined) => (medio ? MEDIOS[medio] ?? medio : "");

/** Dónde se ve cada una. */
export const rutaDeOperacion = (o: { id: string; tipo: TipoOperacion }) => `/${o.tipo === "Cobro" ? "cobros" : o.tipo === "Pago" ? "pagos" : "movimientos-tesoreria"}/${o.id}`;
export const rutaDeRemesa = (sentido: SentidoCartera, id: string) => `/${sentido === "Pago" ? "remesas-pago" : "remesas"}/${id}`;
/** Undefined si el documento no tiene ficha. */
export const rutaDeDocumento = (d: { tipo: TipoDocumentoTesoreria; documentoId: string }) =>
  d.tipo === "Factura" ? `/facturas/${d.documentoId}` : d.tipo === "Gasto" ? `/facturas-compra/${d.documentoId}` : undefined;

/** Lo que entra (positivo) o sale (negativo) de la cuenta. */
export const enSuCuenta = (o: { tipo: TipoOperacion; importe: number }) => (o.tipo === "Pago" || o.tipo === "Traspaso" ? -o.importe : o.importe);

// ------------------------------------------------------------------------------------------ Lista
export interface FiltrosOperaciones { texto: string; tipo: "" | TipoOperacion; estado: "" | EstadoOperacion; cuenta: string; desde: string; hasta: string }
export const filtrosOperaciones = (): FiltrosOperaciones => ({ texto: "", tipo: "", estado: "", cuenta: "", desde: inicioDeMes(hoyIso()), hasta: "" });

// ------------------------------------------------------------------------------------------ Un cobro o un pago nuevo
/** Lo que documenta cada efecto es otra línea del mismo vencimiento. */
export const claveLinea = (l: { documentoId: string; vencimiento: number | null; efecto?: { id: string } | null }) => `${l.documentoId}-${l.vencimiento ?? 0}${l.efecto ? `-${l.efecto.id}` : ""}`;
/** Se puede cobrar o pagar por otro medio: no está en una remesa ni documentado en un efecto. */
export const estaLibre = (l: LineaCartera) => l.remesa === null && !l.efecto;

/** Un vencimiento que se va a cobrar o pagar. */
export interface PartidaNueva {
  linea: LineaCartera;
  /** En la moneda del documento. */
  importe: string;
  /** Los euros que pasan por el banco, si va en otra. Null: al cambio del día. */
  enBanco: string | null;
}
export const partidaDe = (linea: LineaCartera): PartidaNueva => ({ linea, importe: String(esEuro(linea.divisa) ? linea.pendiente : linea.pendienteDivisa ?? 0), enBanco: null });

/** Un gasto, un ingreso o un ajuste que se añade. */
export interface ConceptoNuevo { concepto: string; importe: string; cargo: boolean; descripcion: string; /** Null: la del concepto. */ cuenta: string | null }
/** GET /tesoreria/operaciones/conceptos */
export interface ConceptoOfrecido { concepto: string; nombre: string; cuenta: string | null; cargo: boolean }

/** Los euros de una partida que pasan por el banco. Null si no se sabe el cambio. */
export function eurosDe(p: PartidaNueva, porEuro: Record<string, number | null | undefined>): number | null {
  if (esEuro(p.linea.divisa)) return redondear(Number(p.importe) || 0);
  if (p.enBanco !== null && p.enBanco !== "") return redondear(Number(p.enBanco) || 0);
  const cambio = porEuro[p.linea.divisa];
  return cambio ? redondear((Number(p.importe) || 0) / cambio) : null;
}

/** Lo que suman los gastos a cargo de la empresa menos los ingresos. */
export const cargosNetos = (conceptos: { importe: string; cargo: boolean }[]) => redondear(conceptos.reduce((t, c) => t + (c.cargo ? 1 : -1) * (Number(c.importe) || 0), 0));

/** Lo que entra en un cobro o sale en un pago: los gastos rebajan lo que se cobra y aumentan lo que se paga. */
export const importeNeto = (sentido: SentidoCartera, partidas: number, cargos: number) => redondear(sentido === "Cobro" ? partidas - cargos : partidas + cargos);

export const cuerpoPartida = (p: PartidaNueva, porEuro: Record<string, number | null | undefined>) => {
  const { tipo, documentoId, vencimiento } = p.linea;
  const base = { tipo, documentoId, vencimiento };
  return esEuro(p.linea.divisa) ? { ...base, importe: Number(p.importe) || 0 } : { ...base, importe: eurosDe(p, porEuro) ?? 0, importeDivisa: Number(p.importe) || 0 };
};
export const cuerpoConceptos = (conceptos: ConceptoNuevo[]) =>
  conceptos.filter((c) => c.concepto && Number(c.importe)).map((c) => ({ concepto: c.concepto, importe: Number(c.importe), cargo: c.cargo, descripcion: c.descripcion.trim() || null, cuenta: c.cuenta?.trim() || null }));
