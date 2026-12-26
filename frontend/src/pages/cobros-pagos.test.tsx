// TS2 en React: la cartera, los cobros y los pagos de varios vencimientos, su ficha, los traspasos y el extracto de la cuenta.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn(), permisos: { solo: null as string[] | null } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.solo || permisos.solo.includes(p), token: "t", usuario: null, empresa: { id: "e1" } } }));

import { ExtractoDeCuenta } from "../components/ExtractoDeCuenta";
import { ApiError } from "../lib/api";
import { hoyIso } from "../lib/hoy";
import { cartera, lineaCartera, operacion, operacionEnLista } from "../lib/operaciones.fixture";
import { Cobros } from "./Cobros";
import { MovimientosTesoreria } from "./MovimientosTesoreria";
import { Pagos } from "./Pagos";

const liso = (t: string | null) => (t ?? "").replace(/\u00a0/g, " ");
const BANCOS = [
  { id: "b1", alias: "Banco principal", iban: "ES9121000418450200051332", banco: "CaixaBank", activa: true, predeterminada: true },
  { id: "b2", alias: "Póliza", iban: "ES1720852066623456789011", banco: "Ibercaja", activa: true, predeterminada: false },
];
const CONCEPTOS = [
  { concepto: "ComisionBancaria", nombre: "Comisiones bancarias", cuenta: "626", cargo: true }, { concepto: "InteresesAcreedores", nombre: "Intereses a favor", cuenta: "769", cargo: false },
  { concepto: "Otro", nombre: "Otro", cuenta: null, cargo: true },
];
const F1 = lineaCartera();
const F2 = lineaCartera({ documentoId: "f2", numero: "FA2026/000002", vencimiento: 1, plazos: 2, vence: "2027-01-15", pendiente: 300, importe: 300, diasVencido: 0 });
const F3 = lineaCartera({ documentoId: "f3", numero: "FA2026/000003", terceroId: "c2", tercero: "Beta SA", pendiente: 90, remesa: 4, diasVencido: 0 });
const ABONO = lineaCartera({ documentoId: "r1", numero: "RE2026/000001", pendiente: -60, importe: -60, diasVencido: 0 });

let datos: Record<string, unknown>;
beforeEach(() => {
  [get, post, put, archivo].forEach((f) => f.mockReset());
  permisos.solo = null;
  localStorage.clear();
  datos = {
    "/tesoreria/cartera": cartera(F1, F2, F3, ABONO), "/tesoreria/cuentas-bancarias/opciones": BANCOS, "/tesoreria/operaciones/conceptos": CONCEPTOS, "/tesoreria/operaciones/o1": operacion(),
    "/tesoreria/operaciones": { hayMas: false, operaciones: [operacionEnLista(), operacionEnLista({ id: "o2", numero: "CB2026/000002", estado: "Anulada", importe: 50 })] },
    "/tesoreria/operaciones/o1/asiento": {
      estado: "Contabilizado", motivo: null, asientoId: "a1", numero: 12, fecha: "2026-12-10", concepto: "Cobro CB2026/000001",
      apuntes: [{ cuenta: "57200001", nombre: "Banco principal", debe: 1207, haber: 0 }, { cuenta: "626", nombre: "Servicios bancarios", debe: 3, haber: 0 }, { cuenta: "430", nombre: "Clientes", debe: 0, haber: 1210 }],
    },
    "/divisas/USD/cambio": { divisa: "USD", fecha: hoyIso(), tasaEur: 0.8, porEuro: 1.25 },
  };
  get.mockImplementation((r: string) => {
    const dato = datos[r.split("?")[0]] ?? [];
    return dato instanceof Error ? Promise.reject(dato) : Promise.resolve(dato);
  });
  post.mockResolvedValue(operacion());
  put.mockResolvedValue(operacion());
});
function montar(ruta: string) {
  const router = createMemoryRouter([
    { path: "/cobros/:id?", element: <Cobros /> }, { path: "/pagos/:id?", element: <Pagos /> }, { path: "/movimientos-tesoreria/:id?", element: <MovimientosTesoreria /> },
    { path: "/cuenta", element: <ExtractoDeCuenta cuentaId="b1" activa onCambio={() => undefined} /> }, { path: "*", element: <p>otra pantalla</p> },
  ], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const poner = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const pulsar = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("button", { name: nombre }));
const marcar = async (nombre: string) => fireEvent.click(await screen.findByLabelText(nombre));
const resumen = () => liso((document.querySelector(".totales-documento") as HTMLElement).textContent);

describe("La cartera de cobros", () => {
  it("enseña lo pendiente, lo vencido y lo que hay a favor, y lo de una remesa no se selecciona", async () => {
    montar("/cobros");
    const fila = (await screen.findByText("FA2026/000001")).closest("tr")!;
    expect(liso(fila.textContent)).toContain("Vencido 10 d");
    const texto = liso(document.body.textContent);
    expect(texto).toContain("Pendiente: 1.600,00 €");
    expect(texto).toContain("Vencido: 1.210,00 €");
    expect(texto).toContain("A favor de clientes: 60,00 €");
    expect(screen.queryByLabelText("Seleccionar FA2026/000003")).toBeNull();
    fireEvent.click(screen.getByText("Beta SA"));
    expect(await screen.findByText("FA2026/000003 está en la remesa 4.")).toBeInTheDocument();
    poner("Vencimiento hasta", "2026-12-31");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/cartera?sentido=Cobro&hasta=2026-12-31"));
  });

  it("cobra varios vencimientos juntos, uno en parte y con la comisión del banco", async () => {
    const router = montar("/cobros");
    await marcar("Seleccionar FA2026/000001");
    await marcar("Seleccionar FA2026/000002, plazo 1");
    expect(liso(screen.getByRole("toolbar").textContent)).toContain("2 seleccionados · 1.510,00 €");
    pulsar("Registrar cobro");
    expect(await screen.findByRole("heading", { name: "Nuevo cobro" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/cobros/nuevo");
    expect(screen.getByText("Plazo 1 de 2")).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText("Cuenta bancaria")).toHaveValue("cuenta:b1"));
    poner("Importe de FA2026/000002, plazo 1", "100");
    poner("Referencia", " TR-88 ");
    fireEvent.click(screen.getByRole("tab", { name: "Gastos y ajustes" }));
    pulsar(/Añadir/);
    await screen.findByRole("option", { name: "Comisiones bancarias" });
    poner("Concepto 1", "ComisionBancaria");
    expect(screen.getByLabelText("Cuenta contable 1")).toHaveValue("626");
    poner("Importe del concepto 1", "3.5");
    expect(resumen()).toContain("2 vencimientos1.310,00 €");
    expect(resumen()).toContain("Gastos y ajustes−3,50 €");
    expect(resumen()).toContain("Cobro1.306,50 €");
    pulsar("Registrar cobro");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/operaciones", {
      tipo: "Cobro", fecha: hoyIso(), cuentaBancariaId: "b1", medio: "Transferencia", referencia: "TR-88", notas: null, serie: null,
      partidas: [{ tipo: "Factura", documentoId: "f1", vencimiento: 1, importe: 1210 }, { tipo: "Factura", documentoId: "f2", vencimiento: 1, importe: 100 }],
      conceptos: [{ concepto: "ComisionBancaria", importe: 3.5, cargo: true, descripcion: null, cuenta: null }],
    }));
    // Se queda en la del cobro.
    expect(await screen.findByRole("heading", { name: "Cobro CB2026/000001" })).toBeInTheDocument();
  });

  it("un saldo a favor se descuenta en el mismo cobro, se devuelve o se compensa", async () => {
    datos["/facturas/r1/compensables"] = { aFavor: true, saldo: 60, divisa: "EUR", facturas: [] };
    montar("/cobros");
    await marcar("Seleccionar RE2026/000001");
    expect(screen.getByRole("button", { name: "Registrar devolución" })).toBeInTheDocument();
    pulsar("Compensar con otra factura");
    expect(await screen.findByRole("dialog", { name: "Compensar el saldo de RE2026/000001" })).toBeInTheDocument();
    fireEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: /Cancelar|Cerrar/ }));
    await marcar("Seleccionar FA2026/000001");
    expect(screen.queryByRole("button", { name: "Compensar con otra factura" })).toBeNull();
    pulsar("Registrar cobro");
    await screen.findByRole("heading", { name: "Nuevo cobro" });
    pulsar("Registrar cobro");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/operaciones", expect.objectContaining({
      partidas: [{ tipo: "Factura", documentoId: "f1", vencimiento: 1, importe: 1210 }, { tipo: "Factura", documentoId: "r1", vencimiento: 1, importe: -60 }],
    })));
  });

  it("lo que va en otra moneda se cobra en ella y propone los euros al cambio del día", async () => {
    datos["/tesoreria/cartera"] = cartera(lineaCartera({ numero: "FA2026/000009", documentoId: "f9", divisa: "USD", pendiente: 13.58, pendienteDivisa: 16.3, vencimiento: 2, plazos: 2 }));
    montar("/cobros");
    const fila = (await screen.findByText("FA2026/000009")).closest("tr")!;
    expect(liso(fila.textContent)).toContain("13,58 €16,30 USD");
    fireEvent.click(fila);
    expect(await screen.findByLabelText("Importe de FA2026/000009, plazo 2")).toHaveValue(16.3);
    await waitFor(() => expect(screen.getByLabelText("Euros en banco de FA2026/000009, plazo 2")).toHaveValue(13.04));
    poner("Euros en banco de FA2026/000009, plazo 2", "13.2");
    pulsar("Registrar cobro");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/operaciones", expect.objectContaining({ partidas: [{ tipo: "Factura", documentoId: "f9", vencimiento: 2, importe: 13.2, importeDivisa: 16.3 }] })));
  });

  it("sin cambio para ese día hay que decir los euros; y los errores van a su pestaña", async () => {
    datos["/tesoreria/cartera"] = cartera(lineaCartera({ divisa: "USD", pendienteDivisa: 1500 }));
    datos["/divisas/USD/cambio"] = new ApiError("Sin cambio.", 404, "divisa.sin_tasa");
    montar("/cobros");
    fireEvent.click((await screen.findByText("FA2026/000001")).closest("tr")!);
    await screen.findByRole("heading", { name: "Nuevo cobro" });
    pulsar("Registrar cobro");
    expect(await screen.findByText("Indica el importe en euros de los vencimientos en otra moneda.")).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();
    poner("Euros en banco de FA2026/000001", "1200");
    post.mockRejectedValueOnce(new ApiError("En efectivo por caja no se admiten gastos.", 400, "operacion.gastos_en_caja"));
    pulsar("Registrar cobro");
    expect(await screen.findByText("En efectivo por caja no se admiten gastos.")).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: /^Gastos y ajustes/ })).toHaveAttribute("aria-selected", "true");
  });

  it("se añaden más vencimientos del mismo cliente o de cualquiera, y se quitan", async () => {
    montar("/cobros");
    fireEvent.click((await screen.findByText("FA2026/000001")).closest("tr")!);
    fireEvent.click(await screen.findByRole("button", { name: "+ Añadir vencimientos" }));
    const dialogo = await screen.findByRole("dialog", { name: "Añadir vencimientos" });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/cartera?sentido=Cobro&tercero=c1"));
    expect(await within(dialogo).findByText("FA2026/000002")).toBeInTheDocument();
    expect(within(dialogo).queryByText("FA2026/000001")).toBeNull();
    fireEvent.click(within(dialogo).getByLabelText("Seleccionar FA2026/000002, plazo 1"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir" }));
    expect(await screen.findByLabelText("Importe de FA2026/000002, plazo 1")).toHaveValue(300);
    pulsar("Quitar FA2026/000001");
    expect(screen.queryByLabelText("Importe de FA2026/000001")).toBeNull();
  });

  it("quien solo consulta ve la cartera y los cobros, sin tocarlos", async () => {
    permisos.solo = ["informe.leer"];
    montar("/cobros");
    fireEvent.click((await screen.findByText("ACME SL", { selector: "tr:first-child td" })).closest("tr")!);
    expect(screen.queryByRole("button", { name: "+ Nuevo cobro" })).toBeNull();
    expect(screen.queryByLabelText("Seleccionar FA2026/000001")).toBeNull();
    expect(screen.queryByRole("heading", { name: "Nuevo cobro" })).toBeNull();
    pulsar("Registrados");
    fireEvent.click((await screen.findByText("CB2026/000001")).closest("tr")!);
    await screen.findByRole("heading", { name: "Cobro CB2026/000001" });
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
    expect(screen.queryByLabelText("Referencia")).toBeNull();
    expect(screen.getByText("TR-88")).toBeInTheDocument();
  });
});

describe("Los cobros registrados", () => {
  it("se listan con sus documentos; lo anulado no suma", async () => {
    montar("/cobros?ver=registrados");
    const fila = (await screen.findByText("CB2026/000002")).closest("tr")!;
    expect(fila).toHaveTextContent("Anulada");
    expect(get).toHaveBeenCalledWith(`/tesoreria/operaciones?tipo=Cobro&desde=${hoyIso().slice(0, 8)}01`);
    expect(liso(document.querySelector("tfoot")!.textContent)).toContain("1.207,00 €");
    fireEvent.change(await screen.findByLabelText("Cuenta bancaria"), { target: { value: "b2" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith(expect.stringContaining("cuenta=b2")));
  });

  it("la ficha enseña lo cobrado, el gasto y el asiento, y se corrige y se anula", async () => {
    montar("/cobros/o1");
    expect(await screen.findByRole("heading", { name: "Cobro CB2026/000001" })).toBeInTheDocument();
    expect(liso(screen.getByRole("table", { name: "Documentos" }).textContent)).toContain("FA2026/00000111.210,00 €");
    expect(liso(screen.getByRole("table", { name: "Conceptos" }).textContent)).toContain("Comisiones bancarias6263,00 €");
    await waitFor(() => expect(within(screen.getByLabelText("Cuenta bancaria")).getByRole("option", { name: "Póliza" })).toBeInTheDocument());
    poner("Cuenta bancaria", "b2");
    pulsar("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tesoreria/operaciones/o1", { cuentaBancariaId: "b2", medio: "Transferencia", referencia: "TR-88", notas: null }));
    fireEvent.click(screen.getByRole("tab", { name: "Contabilidad" }));
    expect(liso((await screen.findByRole("table", { name: "Asiento" })).textContent)).toContain("Total1.210,00 €1.210,00 €");
    post.mockResolvedValueOnce(operacion({ estado: "Anulada", motivoAnulacion: "Duplicado", anuladaPor: "Ana", anuladaEn: "2026-12-11T10:00:00Z", noSeAnula: "Ya está anulada." }));
    pulsar("Anular");
    const dialogo = await screen.findByRole("alertdialog").catch(() => screen.getByRole("dialog"));
    fireEvent.change(within(dialogo).getByRole("textbox"), { target: { value: "Duplicado" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Anular" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/operaciones/o1/anular", { motivo: "Duplicado" }));
    await waitFor(() => expect(screen.queryByRole("button", { name: "Anular" })).toBeNull());
  });

  it("si no se puede anular dice por qué, y en una caja la cuenta no se cambia", async () => {
    datos["/tesoreria/operaciones/o1"] = operacion({ caja: { id: "k1", nombre: "Tienda" }, cuenta: null, turnoCajaId: "t1", medio: "Efectivo", noSeAnula: "La caja está cerrada.", conceptos: [] });
    montar("/cobros/o1");
    const boton = await screen.findByRole("button", { name: "Anular" });
    expect(boton).toBeDisabled();
    expect(boton).toHaveAttribute("title", "La caja está cerrada.");
    expect(screen.queryByLabelText("Cuenta bancaria")).toBeNull();
    expect(screen.getByText("Tienda")).toBeInTheDocument();
  });
});

describe("Los pagos", () => {
  it("cada plazo sale en su fila y se paga por la cuenta del proveedor", async () => {
    const luz = lineaCartera({ tipo: "Gasto", documentoId: "g1", numero: "E-55", registro: "FC2026/00001", concepto: "Factura luz", tercero: "Endesa", terceroId: "p1", plazos: 2, pendiente: 60.5, importe: 60.5, cuentaBancariaId: "b2" });
    datos["/tesoreria/cartera"] = cartera(luz, { ...luz, vencimiento: 2, vence: "2026-12-31", diasVencido: 0 });
    post.mockResolvedValue(operacion({ id: "o1", numero: "PG2026/000001", tipo: "Pago" }));
    montar("/pagos");
    expect(await screen.findByText("1/2")).toBeInTheDocument();
    fireEvent.click(screen.getByText("2/2").closest("tr")!);
    expect(await screen.findByRole("heading", { name: "Nuevo pago" })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText("Cuenta bancaria")).toHaveValue("cuenta:b2"));
    pulsar("Registrar pago");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/operaciones", expect.objectContaining({ tipo: "Pago", cuentaBancariaId: "b2", partidas: [{ tipo: "Gasto", documentoId: "g1", vencimiento: 2, importe: 60.5 }] })));
  });
});

describe("Los movimientos de tesorería", () => {
  it("un traspaso entre cuentas, con su comisión", async () => {
    post.mockResolvedValue(operacion({ numero: "MT2026/00001", tipo: "Traspaso", partidas: [], conceptos: [], importe: 503, importeDestino: 500, destinoCuenta: { id: "b2", nombre: "Póliza" } }));
    montar("/movimientos-tesoreria");
    fireEvent.click(await screen.findByRole("button", { name: "+ Traspaso" }));
    const dialogo = await screen.findByRole("dialog", { name: "Nuevo traspaso" });
    await within(dialogo).findAllByRole("option", { name: "Póliza" });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar traspaso" }));
    expect(await within(dialogo).findByText("Indica la cuenta de origen y la de destino.")).toBeInTheDocument();
    poner("Origen", "cuenta:b1");
    poner("Destino", "cuenta:b2");
    poner("Importe (€)", "500");
    fireEvent.click(within(dialogo).getByRole("button", { name: /Añadir/ }));
    poner("Concepto 1", "ComisionBancaria");
    poner("Importe del concepto 1", "3");
    expect(liso(dialogo.textContent)).toContain("Cargo en la cuenta de origen503,00 €");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar traspaso" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/operaciones", expect.objectContaining({
      tipo: "Traspaso", cuentaBancariaId: "b1", destinoCuentaId: "b2", cajaId: null, destinoCajaId: null, importe: 500, conceptos: [{ concepto: "ComisionBancaria", importe: 3, cargo: true, descripcion: null, cuenta: null }],
    })));
  });

  it("un movimiento directo sin documento", async () => {
    montar("/movimientos-tesoreria");
    fireEvent.click(await screen.findByRole("button", { name: "+ Movimiento directo" }));
    const dialogo = await screen.findByRole("dialog", { name: "Nuevo movimiento directo" });
    await within(dialogo).findByRole("option", { name: "Intereses a favor" });
    poner("Concepto 1", "InteresesAcreedores");
    poner("Importe del concepto 1", "12.4");
    expect(liso(dialogo.textContent)).toContain("Abono en la cuenta12,40 €");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar movimiento" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/operaciones", expect.objectContaining({
      tipo: "Apunte", cuentaBancariaId: "b1", conceptos: [{ concepto: "InteresesAcreedores", importe: 12.4, cargo: false, descripcion: null, cuenta: null }],
    })));
  });

  it("el extracto de una cuenta lleva el saldo que deja cada movimiento", async () => {
    datos["/tesoreria/cuentas-bancarias/b1/movimientos"] = {
      desde: "2026-12-01", hasta: "2026-12-31", saldoAnterior: 100, entradas: 1207, salidas: -350, saldoFinal: 957,
      movimientos: [{ operacion: operacionEnLista(), importe: 1207, saldo: 1307 }, { operacion: operacionEnLista({ id: "p1", numero: "PG2026/000001", tipo: "Pago", tercero: "Endesa", documentos: ["E-55"], referencia: null }), importe: -50, saldo: 1257 },
        { operacion: operacionEnLista({ id: "t1", numero: "MT2026/00001", tipo: "Traspaso", tercero: null, documentos: [], cuantosDocumentos: 0, concepto: "Comisión bancaria", referencia: null, cuenta: "Sabadell operativa", destino: "CaixaBank pagos" }), importe: -300, saldo: 957 }],
    };
    montar("/cuenta");
    const texto = liso((await screen.findByRole("table", { name: "Movimientos de la cuenta" })).textContent);
    expect(texto).toContain("Saldo anterior100,00 €");
    expect(texto).toContain("ACME SL · FA2026/000001 · TR-881.207,00 €1.307,00 €");
    expect(texto).toContain("Endesa · E-5550,00 €1.257,00 €");
    expect(texto).toContain("A CaixaBank pagos300,00 €957,00 €");
    expect(texto).toContain("Saldo final1.207,00 €350,00 €957,00 €");
  });
});
