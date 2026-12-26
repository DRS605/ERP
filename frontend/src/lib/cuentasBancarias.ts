// Las cuentas bancarias de la empresa: tipos de la API y el formulario de su ficha.
import { normalizarIban } from "./iban";

export const RUTA_CUENTAS = "/tesoreria/cuentas-bancarias";

export type TipoCuenta = "Corriente" | "Credito";
export const TIPOS_CUENTA: { valor: TipoCuenta; nombre: string }[] = [
  { valor: "Corriente", nombre: "Cuenta corriente" },
  { valor: "Credito", nombre: "Póliza de crédito" },
];
export const nombreTipoCuenta = (tipo: TipoCuenta) => TIPOS_CUENTA.find((t) => t.valor === tipo)?.nombre ?? tipo;

/** La versión del fichero de transferencias que admite el banco. */
export type VersionSepa = "V2009" | "V2019";

/** El formato en el que admite el banco las órdenes de confirming. */
export type FormatoConfirming = "Aef" | "Cuaderno68";

/** Condiciones pactadas con la entidad. Null = no pactada. */
export interface CondicionesBancarias {
  gastoRemesa: number | null; gestionPorcentaje: number | null; gestionMinimo: number | null;
  descuentoLimite: number | null; descuentoInteres: number | null; descuentoDiasMinimos: number | null; descuentoPorcentaje: number | null; descuentoMinimo: number | null;
  devolucionPorcentaje: number | null; devolucionMinimo: number | null; transferencia: number | null; ivaComisiones: number | null;
  creditoLimite: number | null; creditoVencimiento: string | null; creditoInteres: number | null; creditoNoDispuesto: number | null;
}

export interface CuentaBancaria {
  id: string; codigo: string; alias: string; tipo: TipoCuenta; iban: string; bic: string | null; banco: string | null; predeterminada: boolean; activa: boolean;
  subcuenta: string | null; identificadorAcreedor: string | null; sufijoOrdenante: string | null; versionSepa?: VersionSepa; formatoConfirming?: FormatoConfirming; contratoConfirming?: string | null; acreedorId: string | null; acreedor: string | null;
  oficina: string | null; gestor: string | null; telefono: string | null; email: string | null; observaciones: string | null;
  condiciones: CondicionesBancarias; saldoInicial: number; fechaSaldoInicial: string | null;
  /** El inicial más lo registrado desde entonces. */
  saldoCalculado?: number;
  /** Último saldo del banco. */
  saldoActual: number; saldoActualizadoEn: string | null;
  /** Null sin contabilidad completa. Solo en la ficha. */
  saldoContable: number | null;
  /** Lo anticipado en remesas al descuento que el banco no ha cobrado. Solo en la ficha. */
  riesgoDescuento?: number;
}

export type CampoCondicion = keyof CondicionesBancarias;
interface Condicion { campo: CampoCondicion; etiqueta: string; id: string; tipo?: "fecha" | "dias" }
export const CONDICIONES: { titulo: string; solo?: TipoCuenta; campos: Condicion[] }[] = [
  {
    titulo: "Póliza de crédito", solo: "Credito",
    campos: [
      { campo: "creditoLimite", etiqueta: "Límite (€)", id: "cb_cr_limite" }, { campo: "creditoVencimiento", etiqueta: "Vencimiento", id: "cb_cr_vence", tipo: "fecha" },
      { campo: "creditoInteres", etiqueta: "Interés anual (%)", id: "cb_cr_interes" }, { campo: "creditoNoDispuesto", etiqueta: "Comisión por no disponibilidad (%)", id: "cb_cr_nodisp" },
    ],
  },
  {
    titulo: "Gestión de cobro",
    campos: [
      { campo: "gestionPorcentaje", etiqueta: "Comisión por efecto (%)", id: "cb_gc_pct" }, { campo: "gestionMinimo", etiqueta: "Mínimo por efecto (€)", id: "cb_gc_min" },
      { campo: "gastoRemesa", etiqueta: "Gasto fijo por remesa (€)", id: "cb_gc_fijo" },
    ],
  },
  {
    titulo: "Descuento de efectos",
    campos: [
      { campo: "descuentoLimite", etiqueta: "Límite de la línea (€)", id: "cb_ds_limite" }, { campo: "descuentoInteres", etiqueta: "Interés anual (%)", id: "cb_ds_interes" },
      { campo: "descuentoDiasMinimos", etiqueta: "Días mínimos", id: "cb_ds_dias", tipo: "dias" }, { campo: "descuentoPorcentaje", etiqueta: "Comisión por efecto (%)", id: "cb_ds_pct" },
      { campo: "descuentoMinimo", etiqueta: "Mínimo por efecto (€)", id: "cb_ds_min" },
    ],
  },
  {
    titulo: "Devoluciones, transferencias e impuestos",
    campos: [
      { campo: "devolucionPorcentaje", etiqueta: "Comisión de devolución (%)", id: "cb_dv_pct" }, { campo: "devolucionMinimo", etiqueta: "Mínimo por devolución (€)", id: "cb_dv_min" },
      { campo: "transferencia", etiqueta: "Comisión por transferencia (€)", id: "cb_tr" }, { campo: "ivaComisiones", etiqueta: "IVA de las comisiones (%)", id: "cb_iva" },
    ],
  },
];
const CAMPOS = CONDICIONES.flatMap((g) => g.campos);

export interface FormularioCuenta {
  codigo: string; alias: string; tipo: TipoCuenta; iban: string; bic: string; banco: string; subcuenta: string; identificadorAcreedor: string; sufijoOrdenante: string; versionSepa: VersionSepa; formatoConfirming: FormatoConfirming; contratoConfirming: string;
  acreedorId: string; acreedor: string; oficina: string; gestor: string; telefono: string; email: string; observaciones: string;
  saldoInicial: string; fechaSaldoInicial: string; condiciones: Record<CampoCondicion, string>;
}

export const formularioCuenta = (c: CuentaBancaria | null): FormularioCuenta => ({
  codigo: c?.codigo ?? "", alias: c?.alias ?? "", tipo: c?.tipo ?? "Corriente", iban: c?.iban ?? "", bic: c?.bic ?? "", banco: c?.banco ?? "", subcuenta: c?.subcuenta ?? "",
  identificadorAcreedor: c?.identificadorAcreedor ?? "", sufijoOrdenante: c?.sufijoOrdenante ?? "", versionSepa: c?.versionSepa ?? "V2009", formatoConfirming: c?.formatoConfirming ?? "Aef", contratoConfirming: c?.contratoConfirming ?? "", acreedorId: c?.acreedorId ?? "", acreedor: c?.acreedor ?? "",
  oficina: c?.oficina ?? "", gestor: c?.gestor ?? "", telefono: c?.telefono ?? "", email: c?.email ?? "", observaciones: c?.observaciones ?? "",
  saldoInicial: c?.saldoInicial ? String(c.saldoInicial) : "", fechaSaldoInicial: c?.fechaSaldoInicial ?? "",
  condiciones: Object.fromEntries(CAMPOS.map(({ campo }) => [campo, String(c?.condiciones?.[campo] ?? "")])) as Record<CampoCondicion, string>,
});

const texto = (v: string) => v.trim() || null;
export const cuerpoCuenta = (f: FormularioCuenta) => ({
  codigo: texto(f.codigo), alias: f.alias.trim(), tipo: f.tipo, iban: normalizarIban(f.iban), bic: texto(f.bic), banco: texto(f.banco), subcuenta: texto(f.subcuenta),
  identificadorAcreedor: texto(f.identificadorAcreedor), sufijoOrdenante: texto(f.sufijoOrdenante), versionSepa: f.versionSepa, formatoConfirming: f.formatoConfirming, contratoConfirming: texto(f.contratoConfirming), acreedorId: f.acreedorId || null,
  oficina: texto(f.oficina), gestor: texto(f.gestor), telefono: texto(f.telefono), email: texto(f.email), observaciones: texto(f.observaciones),
  saldoInicial: Number(f.saldoInicial) || 0, fechaSaldoInicial: f.fechaSaldoInicial || null,
  condiciones: Object.fromEntries(CAMPOS.map(({ campo, tipo }) => {
    const v = f.condiciones[campo].trim();
    return [campo, v === "" ? null : tipo === "fecha" ? v : Number(v)];
  })),
});

/** En qué pestaña se corrige cada error de la API. */
export const pestanaDelError = (codigo?: string) =>
  /porcentaje|importe|dias/.test(codigo ?? "") ? "condiciones" : /acreedor_no|texto_largo|email|contacto|proveedor/.test(codigo ?? "") ? "contacto" : "datos";
