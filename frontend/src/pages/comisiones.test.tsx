import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { sesion } from "../lib/sesion";

const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));

import { Comisiones } from "./Comisiones";
import { PestanaLiquidaciones } from "../components/LiquidacionesComisiones";
import { clavePeriodo, cuerpoLiquidar, periodo, type LiquidacionComisiones, type PendienteComisiones } from "../lib/comisiones";
import { cuerpoComercial, formularioDe, formularioVacio, type Comercial } from "../lib/comerciales";

// T7b2: liquidaciones de comisiones (pendiente, liquidar con la factura del agente, detalle, anular, pantalla Comisiones).

function token(permisos: string[]) {
  const carga = btoa(JSON.stringify({ sub: "u1", permiso: permisos })).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
  return `cabecera.${carga}.firma`;
}
function entrarCon(permisos: string[]) {
  sesion.guardar({
    token: token(permisos),
    usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never,
    empresa: { id: "e1", razonSocial: "Empresa SL" } as never,
  });
}

const Q2 = { desde: "2026-04-01", hasta: "2026-06-30" };

const PENDIENTE_AGENTE: PendienteComisiones = {
  comercialId: "a1", comercial: "Agencia Sur", codigo: "3", tipo: "Agente", devengo: "AlCobrar", comisionPorcentaje: 10, activo: true, facturaAgente: true,
  ...Q2, numFacturas: 2, baseVenta: 1500, importe: 75,
  lineas: [
    { facturaId: "f1", factura: "FA2026/000004", fecha: "2026-04-10", cliente: "Talleres Ebro SA", baseVenta: 1000, comision: 100, porcentajeDevengado: 50, yaLiquidado: 0, importe: 50 },
    { facturaId: "f2", factura: "FA2026/000001", fecha: "2026-01-15", cliente: "Bar Central", baseVenta: 500, comision: 50, porcentajeDevengado: 100, yaLiquidado: 25, importe: 25 },
  ],
};

const LIQ: LiquidacionComisiones = {
  id: "l1", numero: "LC-2026-00001", comercialId: "a1", comercial: "Agencia Sur", comercialCodigo: "3", agente: true, devengo: "AlCobrar",
  fecha: "2026-07-02", desde: "2026-01-01", hasta: "2026-03-31", estado: "Emitida", numFacturas: 1, baseVenta: 500, importe: 25,
  gastoId: "g1", numeroFacturaAgente: "AS-7", observaciones: null, motivoAnulacion: null, anuladaEn: null,
  lineas: [{ facturaId: "f2", factura: "FA2026/000001", fecha: "2026-01-15", cliente: "Bar Central", baseVenta: 500, comision: 50, porcentajeDevengado: 50, yaLiquidado: 0, importe: 25 }],
  facturaAgente: { gastoId: "g1", numero: "AS-7", fecha: "2026-07-02", baseImponible: 25, codigoIva: "IVA21", cuotaIva: 5.25, porcentajeIrpf: 15, retencionIrpf: 3.75, total: 26.5, estado: "Registrado" },
};

const AGENTE: Comercial = {
  id: "a1", codigo: "3", nombre: "Agencia Sur", nifFiscal: null, sujetoId: null, tipo: "Agente", email: null, calle: null, codigoPostal: null, poblacion: null,
  provincia: null, pais: "ES", comisionPorcentaje: 10, devengo: "AlCobrar", responsableId: null, responsable: null, proveedorId: "p1", proveedor: "Agencia Sur SL",
  observaciones: null, activo: true, fechaBaja: null, creadoEn: null, actualizadoEn: null, numClientes: 1, comisiones: [],
};

function respuesta(ruta: string) {
  if (ruta.startsWith("/comisiones/pendiente?comercialId=a1")) return Promise.resolve(PENDIENTE_AGENTE);
  if (ruta.startsWith("/comisiones/pendiente?")) return Promise.resolve({ ...Q2, importe: 75, comerciales: [{ ...PENDIENTE_AGENTE, lineas: [] }] });
  if (ruta.startsWith("/comisiones/liquidaciones?comercialId=a1") || ruta === "/comisiones/liquidaciones") return Promise.resolve([{ ...LIQ, lineas: [] }]);
  const detalle = /^\/comisiones\/liquidaciones\/(l\d)$/.exec(ruta);
  if (detalle) return Promise.resolve({ ...LIQ, id: detalle[1] });
  if (ruta === "/comerciales/a1") return Promise.resolve(AGENTE);
  if (ruta === "/comerciales/a1/clientes") return Promise.resolve([]);
  if (ruta.startsWith("/sujetos/identificar")) return Promise.resolve(null);
  return Promise.resolve([]);
}

beforeEach(() => {
  entrarCon(["gasto.gestionar", "informe.leer", "empresa.ajustes"]);
  get.mockImplementation(respuesta);
});
afterEach(() => {
  vi.clearAllMocks();
  sesion.limpiar();
});

describe("Comisiones: lógica", () => {
  it("los periodos habituales son el mes y el trimestre ya cerrados y el año en curso", () => {
    const hoy = new Date(2026, 11, 20);
    expect(periodo("mes", hoy)).toEqual({ desde: "2026-11-01", hasta: "2026-11-30" });
    expect(periodo("trimestre", hoy)).toEqual({ desde: "2026-07-01", hasta: "2026-09-30" });
    expect(periodo("anio", hoy)).toEqual({ desde: "2026-01-01", hasta: "2026-12-31" });
    expect(periodo("trimestre", new Date(2027, 0, 5))).toEqual({ desde: "2026-10-01", hasta: "2026-12-31" });
    expect(periodo("mes", new Date(2027, 0, 5))).toEqual({ desde: "2026-12-01", hasta: "2026-12-31" });
    expect(clavePeriodo({ desde: "2026-07-01", hasta: "2026-09-30" }, hoy)).toBe("trimestre");
    expect(clavePeriodo({ desde: "2026-07-01", hasta: "2026-08-31" }, hoy)).toBeNull();
  });

  it("el cuerpo de liquidar lleva la factura del agente solo si se pide, y valida periodo y fecha", () => {
    const f = { fecha: "2026-07-02", observaciones: " Q2 ", registrarFactura: true, numeroFactura: " AS-8 ", fechaFactura: "2026-07-01" };
    expect(cuerpoLiquidar("a1", Q2, f)).toEqual({
      comercialId: "a1", desde: "2026-04-01", hasta: "2026-06-30", fecha: "2026-07-02", observaciones: "Q2",
      registrarFacturaAgente: true, numeroFacturaAgente: "AS-8", fechaFacturaAgente: "2026-07-01",
    });
    expect(cuerpoLiquidar("a1", Q2, { ...f, registrarFactura: false })).toMatchObject({ registrarFacturaAgente: false, numeroFacturaAgente: null, fechaFacturaAgente: null });
    expect(() => cuerpoLiquidar("a1", { desde: "2026-06-30", hasta: "2026-04-01" }, f)).toThrow(/al revés/);
    expect(() => cuerpoLiquidar("a1", Q2, { ...f, fecha: "2026-03-31" })).toThrow(/anterior al periodo/);
  });

  it("la ficha del comercial envía cuándo gana la comisión", () => {
    expect(formularioVacio().devengo).toBe("AlFacturar");
    expect(formularioDe(AGENTE).devengo).toBe("AlCobrar");
    expect(cuerpoComercial({ ...formularioDe(AGENTE), devengo: "AlFacturar" }).devengo).toBe("AlFacturar");
  });
});

describe("Pestaña Liquidaciones del comercial", () => {
  const montar = () => render(<ProveedorToast><PestanaLiquidaciones comercialId="a1" periodoInicial={Q2} /></ProveedorToast>);

  it("muestra lo pendiente con la parte cobrada y liquida con su factura de agente marcada", async () => {
    post.mockResolvedValue({ ...LIQ, id: "l2", numero: "LC-2026-00002", importe: 75 });
    montar();
    const tabla = await screen.findByRole("table", { name: "Comisiones pendientes" });
    expect(within(tabla).getByText("Cobrado")).toBeTruthy();
    expect(within(tabla).getByText("50 %")).toBeTruthy();
    expect(within(tabla).getByText("Talleres Ebro SA")).toBeTruthy();
    expect(screen.getByText(/Gana la comisión al cobrar/)).toBeTruthy();

    const casilla = screen.getByRole("checkbox", { name: /Registrar su factura de comisiones/ }) as HTMLInputElement;
    await waitFor(() => expect(casilla.checked).toBe(true));
    fireEvent.change(screen.getByLabelText("Número de su factura"), { target: { value: "AS-8" } });
    fireEvent.click(screen.getByRole("button", { name: /^Liquidar 75,00/ }));

    await waitFor(() => expect(post).toHaveBeenCalledWith("/comisiones/liquidaciones", expect.objectContaining({
      comercialId: "a1", desde: "2026-04-01", hasta: "2026-06-30", registrarFacturaAgente: true, numeroFacturaAgente: "AS-8",
    })));
    expect(await screen.findByText(/Liquidación LC-2026-00002 emitida/)).toBeTruthy();
  });

  it("sin permiso de gestión solo se consulta: no hay formulario ni botón de liquidar", async () => {
    entrarCon(["informe.leer"]);
    montar();
    await screen.findByRole("table", { name: "Comisiones pendientes" });
    expect(screen.queryByRole("button", { name: /^Liquidar/ })).toBeNull();
    expect(screen.queryByLabelText("Fecha de la liquidación")).toBeNull();
  });

  it("abre una liquidación con su factura del agente y la anula pidiendo el motivo", async () => {
    post.mockResolvedValue({ ...LIQ, estado: "Anulada", motivoAnulacion: "Periodo equivocado", facturaAgente: { ...LIQ.facturaAgente!, estado: "Anulado" } });
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "LC-2026-00001" }));
    const detalle = await screen.findByRole("region", { name: "Liquidación LC-2026-00001" });
    expect(within(detalle).getByText(/Factura del agente/)).toBeTruthy();
    expect(within(detalle).getByText(/total 26,50/)).toBeTruthy();

    fireEvent.click(within(detalle).getByRole("button", { name: "Anular" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(within(dialogo).getByText(/la factura del agente se anula en gastos/)).toBeTruthy();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Anular" }));
    expect(await within(dialogo).findByText("Indica por qué se anula la liquidación.")).toBeTruthy();
    expect(post).not.toHaveBeenCalled();

    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "Periodo equivocado" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Anular" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/comisiones/liquidaciones/l1/anular", { motivo: "Periodo equivocado" }));
    expect(await screen.findByText(/Liquidación anulada: sus facturas vuelven a estar pendientes/)).toBeTruthy();
  });

  it("descarga el impreso de la liquidación", async () => {
    archivo.mockResolvedValue(new Blob(["%PDF"], { type: "application/pdf" }));
    const crear = vi.fn(() => "blob:x");
    Object.assign(URL, { createObjectURL: crear, revokeObjectURL: vi.fn() });
    const pulsar = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => undefined);
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "LC-2026-00001" }));
    fireEvent.click(await screen.findByRole("button", { name: "Imprimir" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/comisiones/liquidaciones/l1/pdf"));
    expect(crear).toHaveBeenCalled();
    expect(pulsar).toHaveBeenCalled();
    pulsar.mockRestore();
  });
});

describe("Pantalla Comisiones", () => {
  it("lista lo pendiente por comercial y «Liquidar» abre su ficha en la pestaña Liquidaciones", async () => {
    render(<ProveedorToast><Comisiones /></ProveedorToast>);
    const tabla = await screen.findByRole("table", { name: "Pendiente por comercial" });
    expect(within(tabla).getByText("Agencia Sur")).toBeTruthy();
    expect(within(tabla).getByText("Al cobrar")).toBeTruthy();
    expect(screen.getByRole("table", { name: "Liquidaciones de comisiones" })).toBeTruthy();

    fireEvent.click(within(tabla).getByRole("button", { name: "Liquidar a Agencia Sur" }));
    const ficha = await screen.findByRole("region");
    await waitFor(() => expect(within(ficha).getByRole("tab", { name: "Liquidaciones" }).getAttribute("aria-selected")).toBe("true"));
    expect(await within(ficha).findByRole("table", { name: "Comisiones pendientes" })).toBeTruthy();
  });
});
