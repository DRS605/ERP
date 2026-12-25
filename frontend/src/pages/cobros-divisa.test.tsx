// V2d2c en React: cobrar una factura que no va en euros y lo que se gana o se pierde con el cambio.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put: vi.fn(), del, archivo: vi.fn() } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { ApiError } from "../lib/api";
import { conSuSigno, eurosQueSalda } from "../lib/cobros";
import type { CobroFactura } from "../lib/facturas";
import { facturaDePrueba, facturaEnLista } from "../lib/facturas.fixture";
import { anioActual, hoyIso } from "../lib/hoy";
import { Cobros } from "./Cobros";
import { DiferenciasCambio } from "./DiferenciasCambio";
import { Facturas } from "./Facturas";

const liso = (t: string | null) => (t ?? "").replace(/\u00a0/g, " ");
const plazo = (numero: number, fecha: string, pendiente: number, pendienteDivisa: number) =>
  ({ numero, fecha, importe: pendiente, pendiente, pendienteDivisa, vencido: false, remesaId: null, remesaNumero: null, remesaCobrada: false });
const FACTURA = facturaDePrueba({
  total: 30.25, divisa: "USD", cambio: 1.2, cambioPactado: true, enDivisa: { base: 30, iva: 6.3, recargo: 0, retencion: 0, total: 36.3 },
  vencimientos: [{ numero: 1, fecha: "2099-11-30", importe: 16.67, importeDivisa: 20 }, { numero: 2, fecha: "2099-12-31", importe: 13.58, importeDivisa: 16.3 }],
});
const COBRO: CobroFactura = { total: 30.25, cobrado: 0, pendiente: 30.25, pendienteDivisa: 36.3, situacion: "PorCobrar", cobros: [], vencimientos: [plazo(1, "2099-11-30", 16.67, 20), plazo(2, "2099-12-31", 13.58, 16.3)] };
const DIFERENCIAS = {
  ganado: 0.33, perdido: 0.58, neto: -0.25,
  movimientos: [
    { id: "m1", fecha: "2026-12-01", esPago: false, facturaId: "f1", factura: "FA2026/000001", terceroId: "c1", tercero: "Kansas Produce", divisa: "USD", importeDivisa: 20, saldado: 16.67, enBanco: 17, diferencia: 0.33, cuenta: "768" },
    { id: "m2", fecha: "2026-12-02", esPago: false, facturaId: "f1", factura: "FA2026/000001", terceroId: "c1", tercero: "Kansas Produce", divisa: "USD", importeDivisa: 16.3, saldado: 13.58, enBanco: 13, diferencia: -0.58, cuenta: "668" },
  ],
};

let datos: Record<string, unknown>;
beforeEach(() => {
  [get, post, del].forEach((f) => f.mockReset());
  datos = {
    "/facturas/lista": { hayMas: false, facturas: [facturaEnLista()] }, "/facturas/f1": FACTURA, "/facturas/f1/cobro": COBRO, "/divisas/USD/cambio": { divisa: "USD", fecha: hoyIso(), tasaEur: 0.8, porEuro: 1.25 },
    "/tesoreria/diferencias-cambio": DIFERENCIAS,
    "/informes/cartera-vencimientos": { totalPendiente: 13.58, vencimientos: [{ facturaId: "f1", numeroCompleto: "FA2026/000001", clienteNombre: "Kansas Produce", totalPlazos: 2, diasVencido: 0, tramo: "", divisa: "USD", ...plazo(2, "2099-12-31", 13.58, 16.3) }] },
  };
  get.mockImplementation((r: string) => {
    const dato = datos[r.split("?")[0]] ?? [];
    return dato instanceof Error ? Promise.reject(dato) : Promise.resolve(dato);
  });
  post.mockResolvedValue({});
  del.mockResolvedValue({});
});
function montar(ruta: string) {
  const router = createMemoryRouter([
    { path: "/facturas/:id?", element: <Facturas /> }, { path: "/cobros", element: <Cobros /> }, { path: "/diferencias-cambio", element: <DiferenciasCambio /> }, { path: "*", element: <p>otra pantalla</p> },
  ], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
}
const escribir = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
async function cobrar() {
  montar("/facturas/f1");
  fireEvent.click(await screen.findByRole("button", { name: "Registrar cobro" }));
  return screen.findByRole("dialog", { name: "Cobrar FA2026/000001" });
}

describe("Cobrar una factura en dólares", () => {
  it("se escribe lo que ha pagado y lo que ha entrado, y se ve la diferencia", async () => {
    const dialogo = await cobrar();
    // Lo que vence antes, y los euros que serían al cambio de hoy.
    expect(screen.getByLabelText("Importe cobrado (USD)")).toHaveValue(20);
    await waitFor(() => expect(screen.getByLabelText("Entrada en banco (€)")).toHaveValue(16));
    expect(liso(dialogo.textContent)).toContain("importe pendiente 36,30 USD.");
    expect(liso(dialogo.textContent)).toContain("A 1 € = 1,2500 USD.");
    expect(liso(dialogo.textContent)).toContain("Salda 16,67 € de la factura. Diferencia de cambio: −0,67 €.");

    // Los euros siguen a los dólares hasta que se escriben.
    escribir("Importe cobrado (USD)", "36.3");
    expect(screen.getByLabelText("Entrada en banco (€)")).toHaveValue(29.04);
    escribir("Entrada en banco (€)", "31");
    escribir("Importe cobrado (USD)", "36.30");
    expect(screen.getByLabelText("Entrada en banco (€)")).toHaveValue(31);
    expect(liso(dialogo.textContent)).toContain("Salda 30,25 € de la factura. Diferencia de cambio: +0,75 €.");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar cobro" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cobros", { facturaId: "f1", importe: 31, importeDivisa: 36.3, fecha: hoyIso(), metodo: "Transferencia" }));
  });

  it("sin cambio para ese día hay que decir los euros", async () => {
    datos["/divisas/USD/cambio"] = new ApiError("No hay tickets.", 404, "divisa.sin_tasa");
    const dialogo = await cobrar();
    expect(await within(dialogo).findByText("Sin tipo de cambio de USD para esa fecha: indica el importe en euros ingresado.")).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar cobro" }));
    expect(await screen.findByText("Indica el importe en euros entrado en el banco.")).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();
  });

  it("en la factura se ve cada cobro en su moneda, lo que entró y la diferencia", async () => {
    datos["/facturas/f1/cobro"] = {
      ...COBRO, cobrado: 16.67, pendiente: 13.58, pendienteDivisa: 16.3, diferenciaCambio: 0.33, vencimientos: [{ ...COBRO.vencimientos[0], pendiente: 0, pendienteDivisa: 0 }, COBRO.vencimientos[1]],
      cobros: [{ id: "m1", fecha: "2026-12-01", importe: 16.67, metodo: "Transferencia", remesaNumero: null, importeDivisa: 20, diferenciaCambio: 0.33 }],
    };
    montar("/facturas/f1");
    fireEvent.click(await screen.findByRole("tab", { name: "Vencimientos y cobros" }));
    const cobros = await screen.findByRole("table", { name: "Cobros de la factura" });
    expect(within(cobros).getAllByRole("columnheader").map((h) => h.textContent)).toEqual(["Fecha", "Método", "Importe, USD", "En el banco", "Diferencia de cambio", ""]);
    expect(liso(cobros.textContent)).toContain("20,00 USD17,00 €+0,33 €");
    expect(liso(document.body.textContent)).toContain("Pendiente: 16,30 USD");
    fireEvent.click(within(cobros).getByRole("button", { name: "Deshacer" }));
    expect(liso((await screen.findByRole("alertdialog")).textContent)).toContain("Los 20,00 USD del 01/12/2026 vuelven a quedar pendientes de cobro.");
  });

  it("desde la cartera se cobra el vencimiento en su moneda", async () => {
    montar("/cobros");
    const fila = (await screen.findByText("FA2026/000001")).closest("tr")!;
    expect(liso(fila.textContent)).toContain("13,58 €16,30 USD");
    fireEvent.click(fila);
    expect(await screen.findByLabelText("Importe cobrado (USD)")).toHaveValue(16.3);
  });
});

describe("Las diferencias de cambio", () => {
  it("se ven por periodo, con lo ganado, lo perdido y su cuenta", async () => {
    montar("/diferencias-cambio");
    expect((await screen.findAllByText("FA2026/000001"))).toHaveLength(2);
    expect(get).toHaveBeenCalledWith(`/tesoreria/diferencias-cambio?desde=${anioActual()}-01-01&hasta=${hoyIso()}`);
    expect(liso(document.body.textContent)).toContain("Ganado 0,33 € (768) y perdido 0,58 € (668): −0,25 €.");
    const filas = screen.getAllByRole("row").map((f) => liso(f.textContent));
    expect(filas.some((f) => f.includes("16,67 €20,00 USD17,00 €+0,33 €768"))).toBe(true);
    datos["/tesoreria/diferencias-cambio"] = { movimientos: [], ganado: 0, perdido: 0, neto: 0 };
    escribir("Desde", "2026-06-01");
    expect(await screen.findByText("Sin diferencias de cambio en el periodo.")).toBeInTheDocument();
    // Las de los pagos llevan a su factura de compra.
    datos["/tesoreria/diferencias-cambio"] = { ganado: 0, perdido: 0.4, neto: -0.4, movimientos: [{ ...DIFERENCIAS.movimientos[1], esPago: true, facturaId: "g1", factura: "INV-7", tercero: "Chicago Boxes", diferencia: -0.4 }] };
    escribir("Desde", "2026-05-01");
    expect((await screen.findByText("INV-7")).closest("tr")).toHaveTextContent("PagoINV-7Chicago Boxes");
    fireEvent.click(screen.getByText("INV-7"));
    expect(await screen.findByText("otra pantalla")).toBeInTheDocument();
  });

  it("lo que salda un cobro va vencimiento a vencimiento", () => {
    const plazos = [{ pendiente: 16.67, pendienteDivisa: 20 }, { pendiente: 13.58, pendienteDivisa: 16.3 }];
    expect([36.3, 20, 10, 28, 0].map((n) => eurosQueSalda(plazos, n))).toEqual([30.25, 16.67, 8.34, 23.34, 0]);
    expect([0.33, -0.58].map((n) => liso(conSuSigno(n)))).toEqual(["+0,33 €", "−0,58 €"]);
  });
});
