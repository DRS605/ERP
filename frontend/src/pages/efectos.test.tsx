import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { efectoEscrito, faltaEnEfectos, numeroSiguiente, prepararEfecto, repartir } from "../lib/efectos";
import { efectoDePrueba } from "../lib/efectos.fixture";
import { cartera, lineaCartera } from "../lib/operaciones.fixture";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), permisos: new Set<string>() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo: vi.fn() } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => permisos.has(p), empresa: "e1", usuario: null, token: "t" } }));

import { Cobros } from "./Cobros";
import { Efectos } from "./Efectos";

const CUENTAS = [
  { id: "bp1", alias: "CaixaBank", iban: "ES9121000418450200051332", banco: "CaixaBank", predeterminada: true, activa: true },
  { id: "bp2", alias: "Sabadell", iban: "ES8000810216730001234567", banco: "Sabadell", predeterminada: false, activa: true },
];
const RUTA = "/tesoreria/efectos";
let respuestas: Record<string, unknown>;
let router: ReturnType<typeof createMemoryRouter>;
function montar(direccion = "/efectos") {
  router = createMemoryRouter([{ path: "/efectos/:id?", element: <Efectos /> }, { path: "/cobros/:id?", element: <Cobros /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [direccion] });
  return render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
}
const poner = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const boton = (name: string | RegExp) => screen.getByRole("button", { name });
const dialogo = (name?: string) => within(screen.getByRole("dialog", name ? { name } : undefined));
const total = (en: ReturnType<typeof within> | typeof screen, etiqueta: string) => en.getByText(etiqueta).closest("div")!;
const lista = (...efectos: ReturnType<typeof efectoDePrueba>[]) => ({ efectos, enCartera: 363, vencido: 60.5, hayMas: false });

beforeEach(() => {
  permisos.clear();
  for (const p of ["cobro.registrar", "pago.registrar"]) permisos.add(p);
  prepararEfecto("Cobro", []);
  for (const f of [get, post, put]) f.mockReset();
  respuestas = { "/tesoreria/cuentas-bancarias/opciones": CUENTAS, [RUTA]: lista() };
  get.mockImplementation((r: string) => {
    const clave = Object.keys(respuestas).sort((a, b) => b.length - a.length).find((k) => r === k || r.startsWith(`${k}?`));
    const v = clave ? respuestas[clave] : [];
    return v instanceof Error ? Promise.reject(v) : Promise.resolve(v);
  });
});

describe("Pagarés y cheques: cálculos", () => {
  it("reparte los céntimos, sigue la numeración del talonario y comprueba la suma", () => {
    const tres = [1, 2, 3].map(() => efectoEscrito({ numero: "1", vencimiento: "2027-01-01" }));
    expect(repartir(100, tres).map((e) => e.importe)).toEqual(["33.33", "33.33", "33.34"]);
    expect(numeroSiguiente("A-0099")).toBe("A-0100");
    expect(numeroSiguiente("8.200.123-4")).toBe("8.200.123-5");
    expect(numeroSiguiente("sin cifras")).toBe("");
    expect(faltaEnEfectos(repartir(100, tres), 100)).toBeUndefined();
    expect(faltaEnEfectos(repartir(90, tres), 100)).toMatch(/igual al total/);
    expect(faltaEnEfectos([efectoEscrito({ importe: "5", vencimiento: "2027-01-01" })], 5)).toMatch(/número/);
  });
});

describe("Pagarés y cheques: lista", () => {
  it("enseña los recibidos en cartera, y los emitidos con lo que falta por entregar", async () => {
    respuestas[RUTA] = lista(efectoDePrueba(), efectoDePrueba({ id: "e2", numero: "77", nombre: "Pagaré nº 77", situacion: "Vencido", diasVencido: 8, importe: 60.5 }), efectoDePrueba({ id: "e3", numero: "78", estado: "Anulado", situacion: "Anulado" }));
    montar();
    expect(await screen.findByText("Vencido 8 d")).toHaveClass("warn");
    const filas = screen.getAllByRole("row");
    expect(filas[1]).toHaveTextContent(/01\/02\/2027.*8200123.*Pagaré.*ACME SL.*FA2026\/00001, FA2026\/00002.*Cajamar.*En cartera.*363,00\s€/);
    expect(filas.slice(-1)[0]).toHaveTextContent(/423,50\s€/);
    expect(screen.queryByRole("checkbox", { name: "Seleccionar Pagaré nº 78" })).toBeNull();
    expect(get.mock.calls.map(([r]) => r)).toContain(`${RUTA}?sentido=Cobro&estado=EnCartera`);
    respuestas[RUTA] = lista(efectoDePrueba({ sentido: "Pago", tercero: "Envases SL" }));
    fireEvent.click(boton("Emitidos"));
    expect(await screen.findByText("Sin entregar")).toBeInTheDocument();
    expect(router.state.location.search).toBe("?sentido=Pago");
    expect(screen.getByRole("columnheader", { name: /Proveedor/ })).toBeInTheDocument();
  });

  it("registra juntos el cobro y la devolución de los seleccionados", async () => {
    respuestas[RUTA] = lista(efectoDePrueba({ vencimiento: "2026-01-10" }), efectoDePrueba({ id: "e2", nombre: "Pagaré nº 77", numero: "77", vencimiento: "2026-01-20", terceroId: "c2", importe: 100, gastosPropuestos: 6.05 }));
    montar();
    fireEvent.click(await screen.findByRole("checkbox", { name: "Seleccionar todos" }));
    expect(screen.getByRole("toolbar")).toHaveTextContent(/2 seleccionados · 463,00\s€/);
    // Son de dos clientes: no se renuevan juntos.
    expect(screen.queryByRole("button", { name: "Renovar" })).toBeNull();
    fireEvent.click(boton("Registrar cobro"));
    const cobro = dialogo("Cobro de 2 efectos");
    expect(cobro.getByLabelText("Fecha de cada uno")).toHaveValue("vencimiento");
    poner("Comisiones (€)", "3");
    expect(total(cobro, "Abono en cuenta")).toHaveTextContent(/460,00\s€/);
    post.mockResolvedValueOnce([efectoDePrueba(), efectoDePrueba({ id: "e2" })]);
    fireEvent.click(cobro.getByRole("button", { name: "Registrar cobro" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith(`${RUTA}/liquidar`, { efectos: ["e1", "e2"], fecha: null, cuentaBancariaId: "bp1", gastos: { comisiones: 3, iva: 0, numeroFactura: null } }));
    expect(await screen.findByText("2 cobros registrados.")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("checkbox", { name: "Seleccionar todos" }));
    fireEvent.click(boton("Registrar devolución"));
    const devolucion = dialogo("Devolución de 2 efectos");
    fireEvent.change(devolucion.getByLabelText("Motivo de Pagaré nº 77"), { target: { value: "" } });
    fireEvent.change(devolucion.getByLabelText("Otro motivo de Pagaré nº 77"), { target: { value: "Sin firma" } });
    expect(total(devolucion, "Gastos de devolución")).toHaveTextContent(/18,15\s€/);
    fireEvent.click(devolucion.getByRole("checkbox", { name: "Reclamar los gastos al cliente" }));
    fireEvent.click(devolucion.getByRole("button", { name: "Registrar devolución" }));
    expect(await devolucion.findByRole("alert")).toHaveTextContent("Indica el número de la factura de la entidad.");
    poner(/Nº de factura/, "DEV-1");
    post.mockResolvedValueOnce([efectoDePrueba()]);
    fireEvent.click(devolucion.getByRole("button", { name: "Registrar devolución" }));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith(`${RUTA}/devolver`, expect.objectContaining({
      efectos: [{ id: "e1", motivo: "Falta de fondos", gastos: 12.1 }, { id: "e2", motivo: "Sin firma", gastos: 6.05 }], iva: 3.15, numeroFactura: "DEV-1", repercutir: true,
    })));
  });

  it("sin permiso no se lee, y con el de informes solo se consulta", async () => {
    permisos.clear();
    montar();
    expect(screen.getByRole("note")).toHaveTextContent("No tienes permiso");
    permisos.add("informe.leer");
    respuestas[`${RUTA}/e1`] = efectoDePrueba({ notas: "Recibido por correo" });
    act(() => { void router.navigate("/efectos/e1"); });
    expect(await screen.findByText("Recibido por correo")).toBeInTheDocument();
    for (const b of ["Registrar cobro", "Registrar devolución", "Renovar", "Anular", "Guardar"]) expect(screen.queryByRole("button", { name: b })).toBeNull();
  });
});

describe("Pagarés y cheques: alta", () => {
  it("se registra desde los vencimientos seleccionados en la cartera y se reparte en varios", async () => {
    respuestas["/tesoreria/cartera"] = cartera(lineaCartera(), lineaCartera({ documentoId: "f2", numero: "FA2026/000002", vence: "2099-02-15", pendiente: 90, importe: 90 }),
      lineaCartera({ documentoId: "f3", numero: "FA2026/000003", efecto: { id: "e9", clase: "Pagare", numero: "55", vencimiento: "2027-01-01", importe: 10, nombre: "Pagaré nº 55" } }));
    montar("/cobros");
    fireEvent.click(await screen.findByRole("checkbox", { name: /Seleccionar todos/ }));
    expect(screen.getByText("Documentado")).toBeInTheDocument();
    expect(screen.getByText(/Pagaré nº 55/)).toBeInTheDocument();
    fireEvent.click(boton("Registrar pagaré o cheque"));
    expect(router.state.location.pathname).toBe("/efectos/nuevo");
    expect(await screen.findByLabelText("Vencimiento")).toHaveValue("2099-02-15");
    expect(screen.getByLabelText("Importe")).toHaveValue(1300);
    await waitFor(() => expect(screen.getByLabelText("Cuenta de ingreso")).toHaveValue("bp1"));

    // Su importe sigue al de los vencimientos hasta que se reparte.
    poner("Importe de FA2026/000001", "1000");
    expect(screen.getByLabelText("Importe")).toHaveValue(1090);
    poner("Número", "8200123");
    fireEvent.click(boton("+ Añadir documento"));
    expect(screen.getByLabelText("Número del documento 2")).toHaveValue("8200124");
    expect(screen.getByLabelText("Vencimiento del documento 2")).toHaveValue("2099-03-17");
    poner("Vencimiento del documento 2", "");
    fireEvent.click(boton("Repartir a partes iguales"));
    fireEvent.click(boton("Registrar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("Indica el vencimiento de cada documento.");
    poner("Vencimiento del documento 2", "2099-03-15");
    poner("Entidad", "Cajamar");
    post.mockResolvedValueOnce([efectoDePrueba(), efectoDePrueba({ id: "e2" })]);
    fireEvent.click(boton("Registrar"));
    const comun = { clase: "Pagare", importe: 545, entidad: "Cajamar", iban: null, aLaOrden: true, cruzado: false };
    await waitFor(() => expect(post).toHaveBeenCalledWith(RUTA, expect.objectContaining({
      sentido: "Cobro", cuentaBancariaId: "bp1", vencimientos: [{ tipo: "Factura", documentoId: "f1", numero: 1, importe: 1000 }, { tipo: "Factura", documentoId: "f2", numero: 1, importe: 90 }],
      efectos: [{ ...comun, numero: "8200123", vencimiento: "2099-02-15" }, { ...comun, numero: "8200124", vencimiento: "2099-03-15" }],
    })));
    expect(await screen.findByText("2 documentos registrados.")).toBeInTheDocument();
  });
});

describe("Pagarés y cheques: ficha", () => {
  it("se corrige en cartera, se cobra y se devuelve", async () => {
    respuestas[`${RUTA}/e1`] = efectoDePrueba();
    montar("/efectos/e1");
    const partidas = within(await screen.findByRole("table", { name: "Vencimientos" }));
    expect(partidas.getAllByRole("row")[2]).toHaveTextContent(/FA2026\/00002.*Plazo 2 de 3.*242,00\s€/);
    poner("Vencimiento", "2027-02-15");
    put.mockResolvedValueOnce(efectoDePrueba({ vencimiento: "2027-02-15" }));
    fireEvent.click(boton("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith(`${RUTA}/e1`, expect.objectContaining({ numero: "8200123", vencimiento: "2027-02-15", entidad: "Cajamar", cuentaBancariaId: "bp1", notas: null })));

    fireEvent.click(boton("Registrar cobro"));
    const cobrado = efectoDePrueba({ estado: "Liquidado", situacion: "Cobrado", fechaLiquidacion: "2026-12-10", operacion: { id: "o1", numero: "CB2026/000004" } });
    post.mockResolvedValueOnce([cobrado]);
    fireEvent.click(dialogo("Cobro del pagaré nº 8200123").getByRole("button", { name: "Registrar cobro" }));
    expect(await screen.findByText("Cobro registrado.")).toBeInTheDocument();
    expect(boton("CB2026/000004")).toBeInTheDocument();
    expect(screen.queryByLabelText("Número")).toBeNull();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();

    fireEvent.click(boton("Registrar devolución"));
    expect(total(dialogo(), "Cargo en cuenta")).toHaveTextContent(/375,10\s€/);
    fireEvent.click(dialogo().getByRole("button", { name: "Cancelar" }));
  });

  it("se renueva por otros con intereses y se abre el nuevo", async () => {
    respuestas[`${RUTA}/e1`] = efectoDePrueba({ estado: "Devuelto", situacion: "Devuelto", fechaDevolucion: "2026-12-09", motivoDevolucion: "Falta de fondos" });
    respuestas[`${RUTA}/n1`] = efectoDePrueba({ id: "n1", numero: "9001", renueva: [{ id: "e1", nombre: "Pagaré nº 8200123", vencimiento: "2027-02-01", importe: 363 }] });
    montar("/efectos/e1");
    fireEvent.click(await screen.findByRole("button", { name: "Renovar" }));
    const d = dialogo("Renovación del pagaré nº 8200123");
    poner("Intereses (€)", "7");
    expect(d.getByLabelText("Importe")).toHaveValue(370);
    fireEvent.change(d.getByLabelText("Número"), { target: { value: "9001" } });
    post.mockResolvedValueOnce([efectoDePrueba({ id: "n1", numero: "9001", nombre: "Pagaré nº 9001" })]);
    fireEvent.click(d.getByRole("button", { name: "Renovar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith(`${RUTA}/renovar`, expect.objectContaining({ efectos: ["e1"], intereses: 7, nuevos: [expect.objectContaining({ numero: "9001", importe: 370, entidad: "Cajamar" })] })));
    expect(await screen.findByRole("button", { name: "Pagaré nº 8200123" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/efectos/n1");
  });

  it("uno emitido se entrega y se anula con su motivo", async () => {
    respuestas[`${RUTA}/e1`] = efectoDePrueba({ sentido: "Pago", tercero: "Envases SL", iban: null, entidad: null });
    montar("/efectos/e1");
    fireEvent.click(await screen.findByRole("button", { name: "Registrar entrega" }));
    post.mockResolvedValueOnce(efectoDePrueba({ sentido: "Pago", fechaEntrega: "2026-12-10" }));
    fireEvent.click(dialogo().getByRole("button", { name: "Registrar entrega" }));
    expect(await screen.findByRole("button", { name: "Quitar la entrega" })).toBeInTheDocument();
    expect(screen.queryByLabelText("IBAN del librador")).toBeNull();
    fireEvent.click(boton("Anular"));
    fireEvent.change(screen.getByLabelText(/Motivo/), { target: { value: "Extraviado" } });
    post.mockResolvedValueOnce(efectoDePrueba({ sentido: "Pago", estado: "Anulado", situacion: "Anulado", motivoAnulacion: "Extraviado" }));
    fireEvent.click(within(screen.getByLabelText(/Motivo/).closest("[role]")!).getByRole("button", { name: "Anular" }));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith(`${RUTA}/e1/anular`, { motivo: "Extraviado" }));
    expect(await screen.findByText("Anulado: Extraviado.")).toBeInTheDocument();
  });
});
