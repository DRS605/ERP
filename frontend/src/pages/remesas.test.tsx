import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { lineaDeRemesa, remesaDePrueba, vencimientoRemesable } from "../lib/remesas.fixture";
import type { LineaCartera } from "../lib/operaciones";
import { prepararRemesa } from "../lib/remesas";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn(), permisos: new Set<string>() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => permisos.has(p), empresa: "e1", usuario: null, token: "t" } }));

import { Cobros } from "./Cobros";
import { Remesas } from "./Remesas";

const CUENTAS = [
  { id: "bp1", alias: "CaixaBank", iban: "ES9121000418450200051332", banco: "CaixaBank", predeterminada: true, activa: true },
  { id: "bp2", alias: "Sabadell", iban: "ES8000810216730001234567", banco: "Sabadell", predeterminada: false, activa: true },
  { id: "bp3", alias: "Cerrada", iban: "ES1200000000000000000000", banco: null, predeterminada: false, activa: false },
];
const MOTIVOS = [{ codigo: "AM04", nombre: "Saldo insuficiente", revisarMandato: false }, { codigo: "MD01", nombre: "Sin mandato válido", revisarMandato: true }];
let respuestas: Record<string, unknown>;

/** La última pantalla abierta, con su dirección. */
let router: ReturnType<typeof createMemoryRouter>;
function montar(direccion = "/remesas") {
  router = createMemoryRouter([{ path: "/remesas/:id?", element: <Remesas /> }, { path: "/cobros/:id?", element: <Cobros /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [direccion] });
  return render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
}
const poner = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const boton = (name: string | RegExp) => screen.getByRole("button", { name });
const total = (etiqueta: string) => screen.getByText(etiqueta).closest("div")!;

beforeEach(() => {
  permisos.clear();
  permisos.add("cobro.registrar");
  prepararRemesa([]);
  for (const f of [get, post, put, archivo]) f.mockReset();
  respuestas = { "/tesoreria/cuentas-bancarias/opciones": CUENTAS, "/tesoreria/remesas/motivos-devolucion": MOTIVOS };
  get.mockImplementation((r: string) => {
    const clave = Object.keys(respuestas).sort((a, b) => b.length - a.length).find((k) => r === k || r.startsWith(`${k}?`));
    const v = clave ? respuestas[clave] : [];
    return typeof v === "function" ? Promise.resolve(v(r)) : v instanceof Error ? Promise.reject(v) : Promise.resolve(v);
  });
  Object.defineProperty(URL, "createObjectURL", { value: vi.fn(() => "blob:x"), configurable: true });
  Object.defineProperty(URL, "revokeObjectURL", { value: vi.fn(), configurable: true });
});

describe("Remesas de adeudos: lista", () => {
  it("se ve la situación de cada una y se filtra", async () => {
    respuestas["/tesoreria/remesas"] = [
      remesaDePrueba(), remesaDePrueba({ id: "r2", numero: 5, situacion: "CobradaEnParte", modalidad: "Descuento", devueltos: 1, devuelto: 121, total: 242, porCobrar: 0 }), remesaDePrueba({ id: "r3", numero: 6, situacion: "Anulada" }),
    ];
    montar();
    expect(await screen.findByText("Cobrada en parte")).toHaveClass("warn");
    const filas = screen.getAllByRole("row");
    expect(filas[1]).toHaveTextContent(/4.*10\/12\/2026.*CaixaBank.*Al cobro.*SEPA CORE.*Preparada.*2.*363,00\s€/);
    expect(filas[2]).toHaveTextContent(/Al descuento.*121,00\s€/);
    // Lo anulado no suma.
    expect(filas.slice(-1)[0]).toHaveTextContent(/726,00\s€/);

    poner("Cuenta de abono", "bp2");
    fireEvent.change(screen.getByRole("searchbox", { name: "Buscar remesas" }), { target: { value: "turia" } });
    await waitFor(() => expect(get.mock.calls.some(([r]) => /^\/tesoreria\/remesas\?.*texto=turia/.test(r) && r.includes("cuenta=bp2") && r.includes("desde="))).toBe(true));
  });

  it("sin permiso no se lee, y con el de informes no se cambia", async () => {
    permisos.clear();
    montar();
    expect(screen.getByRole("note")).toHaveTextContent("No tienes permiso");
    permisos.add("informe.leer");
    respuestas["/tesoreria/remesas/r1"] = remesaDePrueba();
    act(() => { void router.navigate("/remesas/r1"); });
    expect(await screen.findByRole("table", { name: "Adeudos" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Registrar cobro" })).toBeNull();
    expect(screen.queryByLabelText("Seleccionar todos")).toBeNull();
    expect(boton("Descargar fichero")).toBeInTheDocument();
  });

  it("la dirección de antes sigue llevando a la remesa", async () => {
    respuestas["/tesoreria/remesas/r1"] = remesaDePrueba();
    montar("/remesas?remesa=r1");
    expect(await screen.findByRole("table", { name: "Adeudos" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/remesas/r1");
  });
});

describe("Remesas de adeudos: una nueva", () => {
  const enSabadell = { bancoPropioId: "bp1", bancoPropio: "CaixaBank", domiciliable: false, motivo: "se le cobra por CaixaBank: va en una remesa de esa cuenta." };
  beforeEach(() => {
    respuestas["/tesoreria/remesas/vencimientos"] = (r: string) => [
      vencimientoRemesable("f1", "FA2026/000001", { numero: 2, totalPlazos: 3 }), vencimientoRemesable("f2", "FA2026/000002", { esquema: "B2B", secuencia: "RCUR", ...(r.includes("cuenta=bp2") ? enSabadell : {}) }),
      vencimientoRemesable("f3", "FA2026/000003", { remesaId: "r9", remesaNumero: 9 }),
      vencimientoRemesable("f4", "FA2026/000004", { domiciliable: false, motivo: "se cobra por transferencia (forma de pago «Transferencia 30»), no con recibo domiciliado." }),
    ];
    respuestas["/tesoreria/remesas/r1"] = remesaDePrueba();
  });

  it("se generan los seleccionados, al descuento, y se descarga el fichero", async () => {
    post.mockResolvedValue({ remesaId: "r1", numero: 4, ficheroXml: "<Document/>", nombreArchivo: "remesa-0004.xml", numeroAdeudos: 2, total: 200, omitidas: [] });
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva remesa" }));
    expect(await screen.findByText("MND-f1")).toBeInTheDocument();
    // Hasta saber la cuenta de abono no se pide la lista: cambiaría al cargarla.
    expect(get.mock.calls.filter(([r]) => r.startsWith("/tesoreria/remesas/vencimientos")).every(([r]) => r.includes("cuenta=bp1"))).toBe(true);
    expect(Array.from((screen.getByLabelText("Cuenta de abono") as HTMLSelectElement).options).map((o) => o.value)).toEqual(["bp1", "bp2"]);

    // Lo que no se puede remesar solo sale si se pide, con su motivo.
    expect(screen.queryByText("FA2026/000003")).toBeNull();
    fireEvent.click(boton("Ver los no remesables (2)"));
    expect(screen.getByText("En la remesa 9")).toBeInTheDocument();
    expect(screen.getByText("Cobro por transferencia")).toHaveAttribute("title", expect.stringContaining("Transferencia 30"));
    expect(screen.queryByLabelText("Seleccionar FA2026/000003")).toBeNull();

    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    expect(total("Total de la remesa")).toHaveTextContent(/200,00\s€/);
    poner("Modalidad", "Descuento");
    poner("Primer día de cargo", "2027-01-15");
    fireEvent.click(boton("Generar remesa"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesa", {
      vencimientos: [{ tipo: "Factura", documentoId: "f1", numero: 2 }, { tipo: "Factura", documentoId: "f2", numero: 1 }], fechaCobro: "2027-01-15", esquema: null, cuentaBancariaId: "bp1", modalidad: "Descuento",
    }));
    expect(URL.createObjectURL).toHaveBeenCalled();
    expect(await screen.findByRole("table", { name: "Adeudos" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/remesas/r1");
  });

  it("con un esquema o una cuenta solo entran los suyos, y con el Cuaderno 19 no hay esquema", async () => {
    post.mockResolvedValue({ remesaId: "r1", fichero: "5180", nombreArchivo: "remesa-0004.txt", omitidos: ["FA2026/000002: sin cuenta."] });
    montar("/remesas/nuevo");
    await screen.findByText("MND-f1");
    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    poner("Esquema", "B2B");
    expect(screen.queryByText("FA2026/000001")).toBeNull();
    expect(total("Total de la remesa")).toHaveTextContent(/100,00\s€/);
    poner("Esquema", "");
    poner("Cuenta de abono", "bp2");
    await waitFor(() => expect(screen.queryByText("FA2026/000002")).toBeNull());
    expect(total("Total de la remesa")).toHaveTextContent(/100,00\s€/);
    poner("Formato", "Cuaderno19");
    expect(screen.queryByLabelText("Esquema")).toBeNull();
    await waitFor(() => expect(get.mock.calls.slice(-1)[0][0]).toBe("/tesoreria/remesas/vencimientos?formato=Cuaderno19&cuenta=bp2"));
    fireEvent.click(boton("Generar remesa"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/cuaderno19", expect.objectContaining({ cuentaBancariaId: "bp2", vencimientos: [{ tipo: "Factura", documentoId: "f1", numero: 2 }] })));
    expect(await screen.findByText(/Sin incluir: FA2026\/000002: sin cuenta/)).toBeInTheDocument();
  });

  it("desde los cobros pendientes se abre con los seleccionados y avisa de los que no van", async () => {
    const linea = (documentoId: string, numero: string, extra: Partial<LineaCartera> = {}): LineaCartera => ({
      tipo: "Factura", documentoId, numero, registro: null, concepto: null, terceroId: "c1", tercero: "Almacenes Turia SL", emision: "2026-12-01", vencimiento: null, plazos: 1, vence: "2027-01-10", importe: 100, pendiente: 100, divisa: "EUR",
      pendienteDivisa: null, diasVencido: 0, formaPago: null, medio: null, cuentaBancariaId: null, remesa: null, ...extra,
    });
    respuestas["/tesoreria/cartera"] = {
      alaFecha: "2026-12-26", pendiente: 400, vencido: 0, aFavor: 0, hayMas: false, lineas: [
        linea("f1", "FA2026/000001", { vencimiento: 2, plazos: 3, devoluciones: 1, devuelto: "2026-12-20", motivoDevolucion: "AM04 · Saldo insuficiente" }), linea("f4", "FA2026/000004"),
        linea("f3", "FA2026/000003", { remesa: 9, remesaId: "r1", descontado: true }), linea("f5", "FA2026/000005", { divisa: "USD", pendienteDivisa: 110 }),
      ],
    };
    montar("/cobros");
    expect(await screen.findByText("Devuelto")).toHaveClass("err");
    expect(screen.getByText(/20\/12\/2026 · AM04 · Saldo insuficiente/)).toBeInTheDocument();
    expect(screen.getByText("Descontado")).toHaveClass("info");
    expect(screen.getByText("Remesa 9")).toBeInTheDocument();
    // Lo que va en otra moneda no se domicilia.
    fireEvent.click(screen.getByLabelText("Seleccionar FA2026/000005"));
    expect(screen.queryByRole("button", { name: "Incluir en una remesa" })).toBeNull();
    fireEvent.click(screen.getByLabelText("Seleccionar FA2026/000005"));
    fireEvent.click(screen.getByLabelText("Seleccionar FA2026/000001, plazo 2"));
    fireEvent.click(screen.getByLabelText("Seleccionar FA2026/000004"));
    fireEvent.click(boton("Incluir en una remesa"));
    expect(await screen.findByText(/1 de los vencimientos seleccionados no es remesable/)).toBeInTheDocument();
    expect(screen.getByLabelText("Seleccionar FA2026/000001, plazo 2")).toBeChecked();
    expect(total("Total de la remesa")).toHaveTextContent(/100,00\s€/);

    act(() => { void router.navigate("/cobros"); });
    fireEvent.click(await screen.findByText("Descontado"));
    expect(await screen.findByRole("table", { name: "Adeudos" })).toBeInTheDocument();
  });
});

describe("Remesas de adeudos: su ficha", () => {
  const abrir = async (remesa = remesaDePrueba()) => { respuestas["/tesoreria/remesas/r1"] = remesa; montar("/remesas/r1"); return screen.findByRole("table", { name: "Adeudos" }); };

  it("se cobra con las comisiones propuestas y la factura de la entidad", async () => {
    respuestas["/tesoreria/remesas/r1/propuesta"] = { tipo: "Cobro", fecha: "2026-12-26", adeudos: 2, nominal: 363, intereses: 0, comisiones: 4.2, iva: 0.88, aviso: null };
    post.mockResolvedValue(remesaDePrueba({ situacion: "Cobrada", estado: "Cobrada", porCobrar: 0, liquidaciones: [{ tipo: "Cobro", fecha: "2026-12-10", adeudos: 2, nominal: 363, intereses: 0, comisiones: 0, liquido: 363, operacionId: "o1", operacion: "CB2026/000009" }],
      facturas: [{ gastoId: "g1", numero: "LQ-1", fecha: "2026-12-10", total: 5.08, operacionId: "o2" }] }));
    await abrir();
    fireEvent.click(boton("Registrar cobro"));
    const dialogo = await screen.findByRole("dialog", { name: "Cobro de la remesa 4" });
    await waitFor(() => expect(within(dialogo).getByLabelText("Comisiones (€)")).toHaveValue(4.2));
    expect(within(dialogo).getByText("Abono en cuenta").closest("div")).toHaveTextContent(/357,92\s€/);
    expect(within(dialogo).getByRole("note")).toHaveTextContent("su entidad como acreedor");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar cobro" }));
    expect(await within(dialogo).findByRole("alert")).toHaveTextContent("número de la factura");
    poner(/^Nº de factura de la entidad/, "LQ-1");
    poner("Fecha de abono", "unico");
    poner("Día del abono", "2026-12-11");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar cobro" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesas/r1/cobrar", { fecha: "2026-12-11", hasta: expect.stringMatching(/^\d{4}-/), gastos: { comisiones: 4.2, iva: 0.88, numeroFactura: "LQ-1" } }));
    expect(await screen.findByText("Cobro registrado.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Registrar cobro" })).toBeNull();
    fireEvent.click(screen.getByRole("tab", { name: "Liquidación" }));
    expect(within(screen.getByRole("table", { name: "Movimientos del banco" })).getByRole("button", { name: "CB2026/000009" })).toBeInTheDocument();
    expect(within(screen.getByRole("table", { name: "Facturas de la entidad" })).getByRole("button", { name: "LQ-1" })).toBeInTheDocument();
    expect(screen.queryByLabelText("Modalidad")).toBeNull();
  });

  it("al descuento primero se anticipa, con sus intereses y el aviso del límite", async () => {
    respuestas["/tesoreria/remesas/r1/propuesta"] = { tipo: "Anticipo", fecha: "2026-12-26", adeudos: 2, nominal: 363, intereses: 1.82, comisiones: 5, iva: 0, aviso: "Con esta remesa el riesgo es de 363,00 € y el límite de 300,00 €." };
    post.mockResolvedValue(remesaDePrueba({ modalidad: "Descuento", situacion: "Anticipada", fechaAnticipo: "2026-12-26" }));
    await abrir(remesaDePrueba({ modalidad: "Descuento" }));
    fireEvent.click(boton("Registrar anticipo"));
    const dialogo = await screen.findByRole("dialog", { name: "Anticipo de la remesa 4" });
    await waitFor(() => expect(within(dialogo).getByLabelText("Intereses (€)")).toHaveValue(1.82));
    expect(within(dialogo).getByRole("note")).toHaveTextContent("límite de 300,00 €");
    expect(within(dialogo).getByText("Abono en cuenta").closest("div")).toHaveTextContent(/356,18\s€/);
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar anticipo" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesas/r1/anticipar", { fecha: expect.any(String), intereses: 1.82, comisiones: 5 }));
    // Ya anticipada, lo siguiente es el cobro de los adeudos.
    expect(await screen.findByRole("button", { name: "Registrar cobro" })).toBeInTheDocument();
  });

  it("se devuelven los seleccionados, con el motivo y los gastos de cada uno", async () => {
    const cobrada = remesaDePrueba({ situacion: "Cobrada", estado: "Cobrada", porCobrar: 0, ivaComisiones: 21, entidadConFicha: true, lineas: [lineaDeRemesa("1", 121, { movimientoId: "m1", gastosPropuestos: 4.84 }), lineaDeRemesa("2", 242, { movimientoId: "m2" })] });
    const tabla = await abrir(cobrada);
    expect(within(tabla).getAllByText("Cobrado")).toHaveLength(2);
    fireEvent.click(screen.getByLabelText("Seleccionar FA2026/000001"));
    fireEvent.click(boton("Registrar devolución"));
    const dialogo = await screen.findByRole("dialog", { name: "Devolución de adeudos de la remesa 4" });
    await within(dialogo).findAllByRole("option", { name: "MD01 · Sin mandato válido" });
    poner("Motivo de FA2026/000001", "MD01");
    expect(within(dialogo).getByText("Requiere revisar la cuenta o el mandato")).toBeInTheDocument();
    expect(within(dialogo).getByLabelText("IVA (€)")).toHaveValue(0.84);
    expect(within(dialogo).getByText("Cargo en cuenta").closest("div")).toHaveTextContent(/125,84\s€/);
    poner(/^Nº de factura de la entidad/, "LQ-2");
    fireEvent.click(within(dialogo).getByLabelText("Reclamar los gastos al cliente"));
    post.mockResolvedValue([]);
    respuestas["/tesoreria/remesas/r1"] = { ...cobrada, devueltos: 1, devuelto: 121, total: 242, lineas: [
      lineaDeRemesa("1", 121, { estado: "Devuelta", movimientoId: "m1", fechaDevolucion: "2026-12-20", codigoDevolucion: "MD01", motivoDevolucion: "Sin mandato válido", revisarMandato: true, gastosDevolucion: 4.84, gastosRepercutidos: true, operacionDevolucionId: "o3" }),
      lineaDeRemesa("2", 242, { movimientoId: "m2" })] };
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar devolución" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesas/devoluciones", {
      adeudos: [{ lineaId: "1", codigo: "MD01", motivo: null, gastos: 4.84 }], fecha: expect.any(String), iva: 0.84, numeroFactura: "LQ-2", repercutir: true,
    }));
    const fila = (await screen.findByText("Devuelto", { selector: ".pill" })).closest("tr")!;
    expect(fila).toHaveTextContent(/20\/12\/2026 · MD01 · Sin mandato válido · Revisar mandato.*4,84\s€Reclamados/);
    // Ya ha pasado por el banco: no se restituye desde aquí.
    expect(within(fila).queryByRole("button", { name: "Deshacer" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
  });

  it("sin presentar se le quitan adeudos, se presenta y se anula", async () => {
    await abrir();
    fireEvent.click(screen.getByLabelText("Seleccionar FA2026/000001"));
    fireEvent.click(boton("Quitar de la remesa"));
    post.mockResolvedValue(remesaDePrueba({ lineas: [lineaDeRemesa("2", 242)], total: 242, nominal: 242, porCobrar: 242, numeroAdeudos: 1 }));
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Quitar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesas/r1/quitar", { adeudos: ["1"] }));
    expect(await screen.findByText("Fichero actualizado. Descárgalo de nuevo.")).toBeInTheDocument();

    fireEvent.click(boton("Marcar presentada"));
    poner("Fecha de presentación", "2026-12-26");
    post.mockResolvedValue(remesaDePrueba({ situacion: "Presentada", fechaPresentacion: "2026-12-26" }));
    fireEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Marcar presentada" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesas/r1/presentar", { fecha: "2026-12-26" }));
    expect(await screen.findByRole("button", { name: "Deshacer presentación" })).toBeInTheDocument();
    // Presentada ya no se le quitan.
    fireEvent.click(screen.getByLabelText("Seleccionar FA2026/000001"));
    expect(screen.queryByRole("button", { name: "Quitar de la remesa" })).toBeNull();

    fireEvent.click(boton("Anular"));
    const dialogo = await screen.findByRole("alertdialog").catch(() => screen.findByRole("dialog"));
    fireEvent.change(within(dialogo).getByRole("textbox"), { target: { value: "Cuenta equivocada" } });
    post.mockResolvedValue(remesaDePrueba({ situacion: "Anulada", estado: "Anulada", motivoAnulacion: "Cuenta equivocada" }));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Anular" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesas/r1/anular", { motivo: "Cuenta equivocada" }));
    expect(await screen.findByText("Anulada: Cuenta equivocada.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Registrar cobro" })).toBeNull();
  });

  it("la modalidad y las notas se guardan, y un error se ve", async () => {
    await abrir();
    fireEvent.click(screen.getByRole("tab", { name: "Liquidación" }));
    poner("Modalidad", "Descuento");
    poner("Notas", "Campaña de naranja");
    put.mockResolvedValue(remesaDePrueba({ modalidad: "Descuento", notas: "Campaña de naranja" }));
    fireEvent.click(boton("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tesoreria/remesas/r1", { modalidad: "Descuento", notas: "Campaña de naranja" }));
    expect(await screen.findByRole("button", { name: "Registrar anticipo" })).toBeInTheDocument();
    respuestas["/tesoreria/remesas/r1/fichero"] = new Error("La remesa no tiene fichero.");
    fireEvent.click(boton("Descargar fichero"));
    expect(await screen.findByText("La remesa no tiene fichero.")).toBeInTheDocument();
  });
});

describe("Remesas de adeudos: devoluciones del banco", () => {
  const leer = async () => {
    respuestas["/tesoreria/remesas"] = [remesaDePrueba()];
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Importar devoluciones" }));
    fireEvent.change(screen.getByLabelText("Fichero de devoluciones"), { target: { files: [Object.assign(new File(["<Document/>"], "devoluciones.xml"), { text: () => Promise.resolve("<Document/>") })] } });
  };

  it("se registran las que son de la empresa y las demás se enumeran con su incidencia", async () => {
    post.mockResolvedValueOnce({
      fecha: "2026-12-20", ivaComisiones: null, entidadConFicha: false, devoluciones: [
        { remesaNumero: 4, remesaId: "r1", lineaId: "1", documento: "FA2026/000001", cliente: "Almacenes Turia SL", importe: 121, codigo: "AM04", motivo: "Saldo insuficiente", revisarMandato: false, gastosPropuestos: 4, problema: null },
        { remesaNumero: null, remesaId: null, lineaId: null, documento: "OTRO-1", cliente: "", importe: null, codigo: "MD07", motivo: null, revisarMandato: true, gastosPropuestos: 0, problema: "El adeudo no está en la remesa" },
      ],
    });
    await leer();
    expect(within(await screen.findByRole("table", { name: "Devoluciones no registrables" })).getByText("El adeudo no está en la remesa")).toBeInTheDocument();
    expect(screen.getByLabelText("Fecha de la devolución")).toHaveValue("2026-12-20");
    expect(await screen.findByLabelText("Motivo de FA2026/000001")).toHaveValue("AM04");
    expect(screen.getByLabelText("Gastos de FA2026/000001")).toHaveValue(4);
    post.mockResolvedValue([]);
    fireEvent.click(boton("Registrar 1 devolución"));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/tesoreria/remesas/devoluciones", { adeudos: [{ lineaId: "1", codigo: "AM04", motivo: null, gastos: 4 }], fecha: "2026-12-20", iva: 0, numeroFactura: null, repercutir: false }));
    expect(await screen.findByText("1 devolución registrada.")).toBeInTheDocument();
  });

  it("un fichero que no es de devoluciones se rechaza y se puede cambiar por otro", async () => {
    post.mockRejectedValueOnce(new Error("El fichero no es un estado de adeudos SEPA."));
    await leer();
    expect(await screen.findByRole("alert")).toHaveTextContent("no es un estado de adeudos");
    expect(boton("Cambiar de fichero")).toBeInTheDocument();
  });
});
