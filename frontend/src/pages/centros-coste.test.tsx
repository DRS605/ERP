// A3c2b: el centro de coste por defecto de artículos y familias, el de una factura o un gasto (o su reparto) y los consumos en
// el análisis por centro.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn() } }));
const permisos = vi.hoisted(() => ({ contabilidad: true }));
vi.mock("../lib/sesion", () => ({
  sesion: { tienePermiso: (p: string) => p !== "contabilidad.leer" || permisos.contabilidad, token: "t", usuario: null, empresa: { id: "e1", razonSocial: "Huerta del Sur" } },
}));

import { Analisis } from "./Analisis";
import { Facturas } from "./Facturas";
import { Familias } from "./Familias";
import { Gastos } from "./Gastos";
import { centroHeredadoDe } from "../lib/cuentasContables";
import { familiaDePrueba } from "../lib/familias.fixture";

const CENTROS = [{ id: "c1", codigo: "CC01", nombre: "Taller", activo: true }, { id: "c2", codigo: "CC02", nombre: "Campo", activo: true }];
const TALLER = { id: "c1", texto: "CC01 · Taller", activo: true };
const VIEJO = { id: "c9", texto: "CC09 · Vivero", activo: false };
const FAMILIAS = [
  familiaDePrueba({ id: "1", nombre: "Bebidas" }),
  familiaDePrueba({ id: "2", nombre: "Refrescos", rutaCompleta: "Bebidas > Refrescos", nivel: 1, padreId: "1" }),
  familiaDePrueba({ id: "3", nombre: "Limpieza" }),
];
const FACTURA = {
  id: "f1", numeroCompleto: "FA2026/000001", clienteNombre: "ACME SL", clienteNif: "B1", clienteCalle: "", clienteCodigoPostal: "", clientePoblacion: "", clienteProvincia: "", clientePais: "ES",
  fechaEmision: "2026-12-01", fechaOperacion: "2026-12-01", estado: "Emitida", total: 484, baseImponible: 400, cuotaIva: 84, retencionIrpf: 0, porcentajeIrpf: 0, recargoTotal: 0, tipo: "Ordinaria",
  lineas: [{ codigoIva: "IVA21", descripcion: "Abono", cantidad: 1, precioUnitario: 400, porcentajeDescuento: 0, porcentajeIva: 21, base: 400 }],
  centrosCoste: [{ centroCosteId: "c1", centroCoste: "CC01 · Taller", base: 300 }, { centroCosteId: null, centroCoste: null, base: 100 }],
};
const GASTO = {
  id: "g1", proveedorId: null, proveedorTexto: "Ferretería", concepto: "Tornillos", fecha: "2026-03-01", baseImponible: 50, codigoIva: "IVA21", porcentajeIva: 21, cuotaIva: 10.5,
  porcentajeIrpf: 0, retencionIrpf: 0, total: 60.5, estado: "Registrado", numeroFacturaProveedor: "A-1", proveedorNif: null, claveRetencion: null,
  centrosCoste: [{ centroCosteId: "c1", centroCoste: null, base: 50 }],
};

const RESPUESTAS: Record<string, unknown> = {
  "/centros-coste?soloActivos=true": CENTROS,
  "/familias": FAMILIAS,
  "/familias/1/cuentas": { cuentas: [], heredadas: [], centroCosteId: "c1", centroCoste: TALLER, centroHeredado: null },
  "/familias/2/cuentas": { cuentas: [], heredadas: [], centroCosteId: null, centroCoste: null, centroHeredado: { ...TALLER, origen: "Bebidas" } },
  "/familias/3/cuentas": { cuentas: [], heredadas: [], centroCosteId: "c9", centroCoste: VIEJO, centroHeredado: null },
  "/clientes/cl1": { id: "cl1", codigo: "1", nombre: "ACME SL" },
  "/facturas/nueva?clienteId=cl1": { propuesta: { comercialId: null, transportistaId: null, incoterm: null, portes: "NoAplica", observaciones: null }, documentos: [], facturas: "TodoJunto", porcentajeIrpf: 0, descuentoProntoPago: 0, recargoEquivalencia: false },
  "/facturas/lista": { hayMas: false, facturas: [{ ...FACTURA, situacion: "PorCobrar", cobrado: 0, pendiente: 484 }] },
  "/facturas/f1": FACTURA,
  "/gastos": [GASTO],
  "/gastos/g1": { ...GASTO, centrosCoste: [{ centroCosteId: "c1", centroCoste: "CC01 · Taller", base: 50 }] },
};
const montar = (C: () => React.JSX.Element) => render(<ProveedorToast><C /></ProveedorToast>);
const elegida = (e: HTMLElement) => (e as HTMLSelectElement).selectedOptions[0].text;
const limpio = (e: HTMLElement) => (e.textContent ?? "").replace(/\u00a0/g, " ").replace(/\u2212/g, "-");

beforeEach(() => {
  get.mockReset();
  post.mockReset();
  put.mockReset();
  permisos.contabilidad = true;
  get.mockImplementation((ruta: string) => Promise.resolve(RESPUESTAS[ruta] ?? []));
  post.mockResolvedValue({});
});

async function abrirContabilidad(familia: string) {
  montar(Familias);
  fireEvent.click(await screen.findByText(familia));
  fireEvent.click(await screen.findByRole("tab", { name: "Contabilidad" }));
}

describe("Centro de coste por defecto de una familia", () => {
  beforeEach(() => {
    put.mockImplementation((ruta: string, cuerpo: Record<string, unknown>) => Promise.resolve(ruta.endsWith("/cuentas") ? { cuentas: [], heredadas: [], ...cuerpo } : { ...FAMILIAS[0], ...cuerpo }));
  });

  it("se cambia sin mandar las cuentas, que no se han tocado", async () => {
    await abrirContabilidad("Bebidas");
    const centro = await screen.findByLabelText("Centro por defecto");
    expect(elegida(centro)).toBe("CC01 · Taller");
    fireEvent.change(centro, { target: { value: "c2" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/familias/1/cuentas", { centroCosteId: "c2" }));
  });

  it("una subfamilia dice cuál hereda y, al cambiar de familia padre, el de la nueva", async () => {
    await abrirContabilidad("Refrescos");
    const centro = await screen.findByLabelText("Centro por defecto");
    expect(elegida(centro)).toBe("El de Bebidas (CC01 · Taller)");
    fireEvent.click(screen.getByRole("tab", { name: "Datos" }));
    fireEvent.change(screen.getByLabelText("Cuelga de"), { target: { value: "" } });
    fireEvent.click(screen.getByRole("tab", { name: "Contabilidad" }));
    await waitFor(() => expect(elegida(screen.getByLabelText("Centro por defecto"))).toBe("Ninguno"));
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalled());
    expect(put.mock.calls.map((c) => c[0])).toEqual(["/familias/2"]);
  });

  it("enseña el que tiene aunque ya no esté activo, y uno inactivo no se hereda", async () => {
    await abrirContabilidad("Limpieza");
    expect(elegida(await screen.findByLabelText("Centro por defecto"))).toBe("CC09 · Vivero (inactivo)");
    expect(centroHeredadoDe("Limpieza", { cuentas: [], heredadas: [], centroCosteId: "c9", centroCoste: VIEJO, centroHeredado: null })).toBeNull();
    expect(centroHeredadoDe("Bebidas", { cuentas: [], heredadas: [], centroCosteId: "c1", centroCoste: TALLER })).toEqual({ ...TALLER, origen: "Bebidas" });
  });

  it("no sale si la empresa no tiene centros", async () => {
    get.mockImplementation((ruta: string) => Promise.resolve(ruta === "/familias" ? FAMILIAS : ruta.endsWith("/cuentas") ? { cuentas: [], heredadas: [] } : []));
    await abrirContabilidad("Bebidas");
    expect(await screen.findByRole("table", { name: "Cuentas en Huerta del Sur" })).toBeInTheDocument();
    expect(screen.queryByLabelText("Centro por defecto")).toBeNull();
  });
});

describe("Centro de coste en facturas y gastos", () => {
  async function nuevaFactura() {
    post.mockImplementation((ruta: string) => Promise.resolve(ruta === "/facturas" ? FACTURA : {}));
    render(<ProveedorToast><RouterProvider router={createMemoryRouter([{ path: "/facturas/:id?", element: <Facturas /> }], { initialEntries: ["/facturas/nuevo?cliente=cl1"] })} /></ProveedorToast>);
    await screen.findByLabelText("Fecha de la factura");
  }

  it("la factura enseña cuánto va a cada centro", async () => {
    montar(Facturas);
    fireEvent.click(await screen.findByText("FA2026/000001"));
    const reparto = await screen.findByRole("table", { name: "Centros de coste" });
    expect(within(reparto).getAllByRole("row").map(limpio)).toEqual(["CC01 · Taller300,00 €", "Sin centro100,00 €"]);
  });

  it("una factura nueva va según sus artículos o al centro que se elija", async () => {
    await nuevaFactura();
    const centro = await screen.findByLabelText("Centro de coste");
    expect(elegida(centro)).toBe("El de cada artículo");
    fireEvent.click(screen.getByRole("button", { name: "Línea sin artículo" }));
    fireEvent.change(screen.getByLabelText("Descripción de la línea 1"), { target: { value: "Reparación" } });
    fireEvent.change(screen.getByLabelText("Precio de Reparación"), { target: { value: "50" } });
    fireEvent.change(centro, { target: { value: "c2" } });
    fireEvent.click(screen.getByText("Emitir factura"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/facturas", expect.objectContaining({ centroCosteId: "c2" }), undefined));
  });

  it("el gasto se registra con su centro y lo enseña con su nombre", async () => {
    montar(Gastos);
    fireEvent.click(await screen.findByText("Tornillos"));
    expect(limpio((await screen.findByText(/^Centro de coste:/)) as HTMLElement)).toBe("Centro de coste: CC01 · Taller");
    fireEvent.click(screen.getByRole("button", { name: "Cerrar" }));

    fireEvent.click(screen.getByText("+ Nuevo gasto"));
    fireEvent.change(await screen.findByLabelText("Centro de coste"), { target: { value: "c1" } });
    fireEvent.change(screen.getByLabelText("Concepto"), { target: { value: "Clavos" } });
    fireEvent.click(screen.getByText("Registrar gasto"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/gastos", expect.objectContaining({ concepto: "Clavos", centroCosteId: "c1" })));
  });

  it("quien no puede ver los centros factura sin elegirlo", async () => {
    permisos.contabilidad = false;
    await nuevaFactura();
    expect(screen.queryByLabelText("Centro de coste")).toBeNull();
    expect(get).not.toHaveBeenCalledWith("/centros-coste?soloActivos=true");
  });
});

describe("Consumos en el análisis por centro", () => {
  const fila = (nombre: string, gastos: number, consumos: number) => ({ centroCosteId: nombre, codigo: nombre, nombre: "Centro", ingresos: 0, gastos, consumos, resultado: -gastos - consumos });
  const presupuesto = (consumos: number) => ({
    ejercicio: 2026, totalPresupuesto: 500, totalReal: 400, totalDesviacion: -100,
    filas: [{ centroCosteId: "c1", codigo: "CC01", nombre: "Taller", presupuesto: 500, real: 400, consumos, desviacion: -100, desviacionPct: -20 }],
  });
  const responder = (consumos: number) => get.mockImplementation((ruta: string) => Promise.resolve(
    ruta === "/analitica/resultado-por-centro" ? { desde: null, hasta: null, totalIngresos: 0, totalGastos: 400, totalResultado: -400, filas: [fila("CC01", 400, -consumos), fila("CC02", 0, consumos)] }
      : ruta.startsWith("/analitica/presupuesto-vs-real") ? presupuesto(-consumos) : []));

  it("salen en su columna, con lo que significan", async () => {
    responder(30);
    montar(Analisis);
    expect(await screen.findByRole("columnheader", { name: "Consumos" })).toBeInTheDocument();
    expect(screen.getAllByRole("row").slice(1).map(limpio)).toEqual(["CC01 · Centro0,00 €400,00 €-30,00 €-370,00 €", "CC02 · Centro0,00 €0,00 €30,00 €-30,00 €"]);
    expect(screen.getByText(/No cambia el total de la empresa/)).toBeInTheDocument();
    fireEvent.click(screen.getByText("Presupuesto vs real"));
    expect(limpio((await screen.findAllByRole("row"))[1])).toBe("CC01 · Taller500,00 €-30,00 €400,00 €-100,00 €-20.0 %");
  });

  it("sin consumos no hay columna, y gastar menos de lo presupuestado no sale en rojo", async () => {
    responder(0);
    montar(Analisis);
    await screen.findByRole("columnheader", { name: "Gastos" });
    expect(screen.queryByRole("columnheader", { name: "Consumos" })).toBeNull();
    fireEvent.click(screen.getByText("Presupuesto vs real"));
    const desviacion = (await screen.findAllByText("Desviación"))[0].nextElementSibling as HTMLElement;
    expect(desviacion.getAttribute("style")).not.toContain("--neg");
  });
});
