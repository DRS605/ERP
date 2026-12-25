// «Conceptos por acreedor»: lo que hay que pagar a cada uno por los conceptos adicionales de las ventas y las compras, para casarlo con sus facturas.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, descargar } = vi.hoisted(() => ({ get: vi.fn(), descargar: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get } }));
vi.mock("../lib/listadoTerceros", () => ({ descargarListado: descargar }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { conceptosApartados } from "../lib/conceptosAcreedor";
import { CargosAcreedor } from "./CargosAcreedor";

const cargo = (mas: object) => ({ origen: "Factura", concepto: "Portes", destino: "Aparte", documentoId: "f1", documento: "FA2026/000001", fecha: "2026-12-03", terceroId: "c1", tercero: "Frutas Pérez", importe: 30, pendiente: 30, facturas: [], ...mas });
const RECEPCION = { origen: "Recepcion", documentoId: "r1", documento: "AC2026/00004", concepto: "Flete", destino: "SoloCoste", terceroId: "v7", tercero: "Papelería Turia", importe: 80, pendiente: 20, facturas: [{ id: "g1", numero: "FC2026/00007" }] };
const INFORME = {
  desde: "2026-12-01", hasta: "2026-12-24", situacion: "Todo", total: 117.5, pendiente: 62.5, acreedores: [
    { acreedorId: "v2", acreedor: "Álamo Seguros", total: 12.5, pendiente: 12.5, cargos: [cargo({ concepto: "Seguro", destino: "EnElPrecio", importe: 12.5, pendiente: 12.5 })] },
    { acreedorId: "v1", acreedor: "Transportes Vega", total: 105, pendiente: 50, cargos: [cargo({}), cargo({ origen: "Albaran", documentoId: "a1", documento: "ALB2026/000004", concepto: "Montaje", destino: "SoloCoste", importe: -5, pendiente: 0, facturas: [{ id: "g1", numero: "FC2026/00007" }] }), cargo(RECEPCION)] },
  ],
};
let informe: object;
let router: ReturnType<typeof createMemoryRouter>;
const abrir = () => render(<ProveedorToast><RouterProvider router={(router = createMemoryRouter([{ path: "/cargos-acreedor", element: <CargosAcreedor /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: ["/cargos-acreedor"] }))} /></ProveedorToast>);
const pedidos = () => get.mock.calls.map(([r]) => r as string).filter((r) => r.startsWith("/informes/"));
const texto = (e: HTMLElement) => e.textContent!.replace(/\u00a0/g, " ");

describe("Conceptos por acreedor", () => {
  beforeEach(() => {
    informe = INFORME;
    descargar.mockReset().mockResolvedValue(undefined);
    get.mockReset().mockImplementation((ruta: string) => Promise.resolve(ruta === "/proveedores" ? [{ id: "v1", nombre: "Transportes Vega", activo: true }] : informe));
  });

  it("junta lo de cada uno, con su total, y lleva a cada documento", async () => {
    abrir();
    const vega = await screen.findByRole("rowgroup", { name: "Transportes Vega" });
    expect(texto(vega)).toContain("Transportes Vega 3 conceptos");
    expect(texto(vega)).toContain("Total de Transportes Vega105,00 €50,00 €");
    expect(within(vega).getByText("Sin facturar")).toBeInTheDocument();
    expect(within(vega).getByText("Sin repercutir")).toBeInTheDocument();
    expect(within(vega).getByText("Coste de la compra")).toBeInTheDocument();
    expect(texto(screen.getByRole("table"))).toMatch(/Total117,50 €62,50 €$/);
  });

  it.each([["FA2026/000001", "Transportes Vega", "/facturas/f1"], ["Albarán ALB2026/000004", "Transportes Vega", "/albaranes/a1"], ["Albarán de compra AC2026/00004", "Transportes Vega", "/albaranes-compra/r1"], ["Papelería Turia", "Transportes Vega", "/proveedores/v7"], ["Álamo Seguros", "Álamo Seguros", "/proveedores/v2"]])("%s lleva a su ficha", async (nombre, de, ruta) => {
    abrir();
    fireEvent.click(within(await screen.findByRole("rowgroup", { name: de })).getByRole("button", { name: nombre }));
    await waitFor(() => expect(router.state.location.pathname).toBe(ruta));
  });

  it("se pide por fechas, acreedor y si está facturado, y se descarga lo que se ve", async () => {
    abrir();
    await screen.findByRole("table");
    fireEvent.change(screen.getByLabelText("Desde"), { target: { value: "2026-11-01" } });
    // El que ya no está entre los proveedores se puede elegir si tiene algo.
    fireEvent.change(screen.getByLabelText("Acreedor"), { target: { value: "v2" } });
    fireEvent.click(screen.getByRole("button", { name: "Ventas sin facturar" }));
    await waitFor(() => expect(pedidos().pop()).toMatch(/desde=2026-11-01&hasta=\d{4}-\d\d-\d\d&acreedor=v2&situacion=SinFacturar&liquidacion=Todos$/));
    fireEvent.click(screen.getByRole("button", { name: "Pendientes" }));
    await waitFor(() => expect(pedidos().pop()).toMatch(/liquidacion=Pendientes$/));
    fireEvent.click(screen.getByRole("button", { name: "Imprimir" }));
    await waitFor(() => expect(descargar.mock.calls[0][0]).toMatch(/^\/informes\/cargos-acreedor\/pdf\?desde=2026-11-01.*SinFacturar&liquidacion=Pendientes$/));
  });

  it("con lo pendiente de un acreedor se abre su factura, no con lo de varios", async () => {
    abrir();
    fireEvent.click(await screen.findByLabelText("Seleccionar lo pendiente de Transportes Vega"));
    expect(screen.queryByLabelText("Seleccionar Montaje de ALB2026/000004")).toBeNull();
    const barra = () => screen.getByRole("toolbar", { name: "Con los conceptos seleccionados" });
    expect(texto(barra())).toContain("2 seleccionados · 50,00 €");
    fireEvent.click(screen.getByLabelText("Seleccionar Seguro de FA2026/000001"));
    expect(within(barra()).queryByRole("button", { name: "Registrar factura" })).toBeNull();
    fireEvent.click(screen.getByLabelText("Seleccionar Seguro de FA2026/000001"));
    fireEvent.click(within(barra()).getByLabelText("Agrupar por concepto"));
    fireEvent.click(within(barra()).getByRole("button", { name: "Registrar factura" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas-compra/nuevo"));
    const suyos = conceptosApartados(new URLSearchParams(router.state.location.search).get("conceptos"))!;
    expect([suyos.proveedorId, suyos.agrupar, suyos.conceptos.map((c) => c.concepto)]).toEqual(["v1", true, ["Portes", "Flete"]]);
    expect(suyos.conceptos[1]).toEqual({ origen: "Recepcion", documentoId: "r1", fecha: "2026-12-03", concepto: "Flete", destino: "SoloCoste" });
  });

  it("sin nada entre esos días lo dice y no hay qué imprimir", async () => {
    informe = { ...INFORME, total: 0, acreedores: [] };
    abrir();
    expect(await screen.findByText(/Sin conceptos con acreedor en esas fechas/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Imprimir" })).toBeDisabled();
  });
});
