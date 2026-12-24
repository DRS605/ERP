// V3b en React: lo que un cliente tiene a favor se le devuelve o se descuenta de otra factura.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, del, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), del: vi.fn(), permisos: { todos: true } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put: vi.fn(), del, archivo: vi.fn() } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => permisos.todos, token: "t", usuario: null, empresa: null } }));

import { repartirSaldo } from "../components/CompensarFactura";
import type { Compensables } from "../lib/cobros";
import type { CobroFactura } from "../lib/facturas";
import { facturaDePrueba, facturaEnLista } from "../lib/facturas.fixture";
import { hoyIso } from "../lib/hoy";
import { Cobros } from "./Cobros";
import { Facturas } from "./Facturas";

const liso = (t: string | null) => (t ?? "").replace(/\u00a0/g, " ");
const COBRO: CobroFactura = {
  total: 121, cobrado: 181.5, pendiente: -60.5, situacion: "AFavor",
  vencimientos: [{ numero: 1, fecha: "2026-12-31", importe: 121, pendiente: -60.5, vencido: false, remesaId: null, remesaNumero: null, remesaCobrada: false }],
  cobros: [{ id: "m1", fecha: "2026-12-02", importe: 181.5, metodo: "Transferencia", remesaNumero: null }],
};
const OTRAS: Compensables = {
  aFavor: true, saldo: 60.5, divisa: "EUR",
  facturas: [
    { id: "f2", numeroCompleto: "FA2026/000002", tipo: "Ordinaria", fechaEmision: "2026-12-03", vencimiento: "2027-01-02", total: 36.3, saldo: 36.3 },
    { id: "f3", numeroCompleto: "FA2026/000003", tipo: "Ordinaria", fechaEmision: "2026-12-04", vencimiento: "2027-01-03", total: 48.4, saldo: 48.4 },
  ],
};

let datos: Record<string, unknown>;
beforeEach(() => {
  [get, post, del].forEach((f) => f.mockReset());
  permisos.todos = true;
  datos = {
    "/facturas/lista": { hayMas: false, facturas: [facturaEnLista({ situacion: "AFavor", cobrado: 181.5, pendiente: -60.5, proximoVencimiento: null })] },
    "/facturas/f1": facturaDePrueba(), "/facturas/f1/cobro": COBRO, "/facturas/f1/compensables": OTRAS,
    "/informes/cartera-vencimientos": {
      totalPendiente: 0, vencimientos: [], totalAFavor: 60.5,
      aFavor: [{ facturaId: "f1", numeroCompleto: "FA2026/000001", clienteId: "c1", clienteNombre: "ACME SL", fechaEmision: "2026-12-01", importe: 60.5, divisa: "EUR", importeDivisa: null }],
    },
    "/divisas/USD/cambio": { divisa: "USD", fecha: hoyIso(), tasaEur: 0.8, porEuro: 1.25 },
  };
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  post.mockResolvedValue({});
  del.mockResolvedValue({});
});
function montar(ruta: string) {
  const router = createMemoryRouter([{ path: "/facturas/:id?", element: <Facturas /> }, { path: "/cobros", element: <Cobros /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
}
async function cobros() {
  montar("/facturas/f1");
  fireEvent.click(await screen.findByRole("tab", { name: "Vencimientos y cobros" }));
}

describe("Lo que el cliente tiene a favor en una factura", () => {
  it("se dice en la lista, en la ficha y en su vencimiento, y no se ofrece cobrar", async () => {
    montar("/facturas");
    const fila = (await screen.findByText("FA2026/000001")).closest("tr")!;
    expect(liso(fila.textContent)).toContain("A favor del cliente");
    expect(liso(fila.textContent)).toContain("−60,50 €");
    fireEvent.click(fila);
    fireEvent.click(await screen.findByRole("tab", { name: "Vencimientos y cobros" }));
    expect(liso(document.body.textContent)).toContain("A favor del cliente: 60,50 €");
    expect(within(screen.getByRole("table", { name: "Vencimientos de la factura" })).getByText("A favor del cliente")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Registrar cobro" })).toBeNull();
  });

  it("se le devuelve, entero o en parte", async () => {
    await cobros();
    fireEvent.click(await screen.findByRole("button", { name: "Devolver al cliente" }));
    const dialogo = await screen.findByRole("dialog", { name: "Devolver dinero de FA2026/000001" });
    expect(liso(dialogo.textContent)).toContain("ACME SL tiene a favor 60,50 €.");
    expect(within(dialogo).queryByRole("option", { name: "Domiciliación" })).toBeNull();
    expect(screen.getByLabelText("Importe (€)")).toHaveValue(60.5);
    fireEvent.change(screen.getByLabelText("Importe (€)"), { target: { value: "20" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Apuntar la devolución" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/facturas/f1/devolver", { importe: 20, fecha: hoyIso(), metodo: "Transferencia" }));
  });

  it("se descuenta de las que le faltan por pagar, de la primera a la última", async () => {
    await cobros();
    fireEvent.click(await screen.findByRole("button", { name: "Descontar de otra factura" }));
    const dialogo = await screen.findByRole("dialog", { name: "Descontar lo que tiene a favor en FA2026/000001" });
    const de = (n: number) => within(dialogo).getByLabelText(`Lo que se descuenta con FA2026/00000${n}`);
    expect([de(2), de(3)].map((x) => (x as HTMLInputElement).value)).toEqual(["36.3", "24.2"]);
    expect(dialogo).toHaveTextContent("No le queda nada a favor.");

    fireEvent.change(de(3), { target: { value: "30" } });
    expect(within(dialogo).getByRole("alert")).toHaveTextContent("Se descuentan 5,80 € de más.");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Descontar" }));
    expect(post).not.toHaveBeenCalled();
    fireEvent.change(de(3), { target: { value: "" } });
    expect(liso(dialogo.textContent)).toContain("Le quedan a favor 24,20 €.");
    fireEvent.click(await within(dialogo).findByRole("button", { name: "Descontar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/facturas/f1/compensar", { facturas: [{ facturaId: "f2", importe: 36.3 }], fecha: hoyIso() }));
  });

  it("desde una factura por pagar se le descuenta lo que tiene en otra", async () => {
    datos["/facturas/f1/cobro"] = { ...COBRO, cobrado: 0, pendiente: 121, situacion: "PorCobrar", cobros: [], vencimientos: [{ ...COBRO.vencimientos[0], pendiente: 121 }] };
    datos["/facturas/f1/compensables"] = { aFavor: false, saldo: 121, divisa: "EUR", facturas: [{ ...OTRAS.facturas[0], id: "r1", numeroCompleto: "RE2026/000001", vencimiento: null, saldo: 60.5 }] };
    await cobros();
    fireEvent.click(await screen.findByRole("button", { name: "Descontar lo que tiene a favor en otra factura" }));
    const dialogo = await screen.findByRole("dialog", { name: "Descontar de FA2026/000001 lo que tiene a favor" });
    expect(liso(dialogo.textContent)).toContain("Quedan por pagar 60,50 €.");
    expect(screen.queryByRole("button", { name: "Devolver al cliente" })).toBeNull();
  });

  it("si no tiene nada en otras facturas no se ofrece descontarlo, ni sin permiso tocar nada", async () => {
    datos["/facturas/f1/compensables"] = { ...OTRAS, facturas: [] };
    await cobros();
    expect(await screen.findByRole("button", { name: "Devolver al cliente" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Descontar de otra factura" })).toBeNull();
  });

  it("lo descontado y lo devuelto se ven entre los cobros y se deshacen", async () => {
    datos["/facturas/f1/cobro"] = {
      ...COBRO, cobrado: 121, pendiente: 0, situacion: "Cobrada", vencimientos: [{ ...COBRO.vencimientos[0], pendiente: 0 }],
      cobros: [...COBRO.cobros, { id: "m2", fecha: "2026-12-05", importe: -40, metodo: "Pagare", remesaNumero: null },
        { id: "m3", fecha: "2026-12-06", importe: -20.5, metodo: "Compensación", remesaNumero: null, compensadaCon: { id: "f2", numeroCompleto: "FA2026/000002" } }],
    };
    await cobros();
    const tabla = await screen.findByRole("table", { name: "Cobros de la factura" });
    expect(liso(tabla.textContent)).toContain("Devuelto al cliente · Pagaré / cheque−40,00 €");
    expect(liso(tabla.textContent)).toContain("Descontado de FA2026/000002−20,50 €");
    expect(within(tabla).getByRole("button", { name: "FA2026/000002" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Devolver al cliente" })).toBeNull();
    fireEvent.click(within(tabla).getAllByRole("button", { name: "Deshacer" })[2]);
    const aviso = await screen.findByRole("alertdialog", { name: "Deshacer el descuento" });
    expect(liso(aviso.textContent)).toContain("Los 20,50 € del 06/12/2026 dejan de estar descontados: vuelven a estar a favor del cliente aquí y por cobrar en FA2026/000002.");
    fireEvent.click(within(aviso).getByRole("button", { name: "Deshacer" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/tesoreria/movimientos/m3"));
  });

  it("en dólares se dice lo que sale del banco y lo que se pierde", async () => {
    datos["/facturas/f1"] = facturaDePrueba({ divisa: "USD", cambio: 1.2, total: 100, enDivisa: { base: 99.17, iva: 20.83, recargo: 0, retencion: 0, total: 120 } });
    datos["/facturas/f1/cobro"] = { ...COBRO, total: 100, cobrado: 110, pendiente: -10, pendienteDivisa: -12 };
    datos["/facturas/f1/compensables"] = { ...OTRAS, facturas: [] };
    await cobros();
    fireEvent.click(await screen.findByRole("button", { name: "Devolver al cliente" }));
    const dialogo = await screen.findByRole("dialog");
    expect(screen.getByLabelText("Se le devuelven (USD)")).toHaveValue(12);
    await waitFor(() => expect(screen.getByLabelText("Sale del banco (€)")).toHaveValue(9.6));
    expect(liso(dialogo.textContent)).toContain("Diferencia de cambio: +0,40 €.");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Apuntar la devolución" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/facturas/f1/devolver", { importe: 9.6, importeDivisa: 12, fecha: hoyIso(), metodo: "Transferencia" }));
  });
});

describe("La cartera de cobros", () => {
  it("lleva aparte lo que tienen a favor los clientes, y desde ahí se salda", async () => {
    montar("/cobros");
    const seccion = await screen.findByRole("region", { name: "A favor de los clientes" });
    expect(liso(document.body.textContent)).toContain("A favor de clientes: 60,50 €");
    expect(within(seccion).getByRole("button", { name: "FA2026/000001" })).toBeInTheDocument();
    fireEvent.click(within(seccion).getByRole("button", { name: "Descontar de otra factura" }));
    const dialogo = await screen.findByRole("dialog", { name: "Descontar lo que tiene a favor en FA2026/000001" });
    fireEvent.click(await within(dialogo).findByRole("button", { name: "Descontar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/facturas/f1/compensar", { facturas: [{ facturaId: "f2", importe: 36.3 }, { facturaId: "f3", importe: 24.2 }], fecha: hoyIso() }));
    fireEvent.click(await screen.findByRole("button", { name: "Devolver" }));
    expect(await screen.findByRole("dialog", { name: "Devolver dinero de FA2026/000001" })).toBeInTheDocument();
  });

  it("si no hay otra factura por pagar, lo dice; y sin permiso solo se mira", async () => {
    datos["/facturas/f1/compensables"] = { ...OTRAS, facturas: [] };
    montar("/cobros");
    fireEvent.click(await screen.findByRole("button", { name: "Descontar de otra factura" }));
    expect(liso((await screen.findByText(/No tiene otra factura por pagar/)).textContent)).toBe("No tiene otra factura por pagar de la que descontar 60,50 €.");
  });

  it("sin permiso para cobrar no hay botones", async () => {
    permisos.todos = false;
    montar("/cobros");
    expect(await screen.findByRole("region", { name: "A favor de los clientes" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Devolver" })).toBeNull();
  });
});

it("el saldo se reparte entre las facturas sin pasarse de ninguna", () => {
  const f = [{ id: "a", saldo: 10.1 }, { id: "b", saldo: 5 }, { id: "c", saldo: 7 }];
  expect(repartirSaldo(f, 12.3)).toEqual({ a: "10.1", b: "2.2", c: "" });
  expect(repartirSaldo(f, 100)).toEqual({ a: "10.1", b: "5", c: "7" });
});
