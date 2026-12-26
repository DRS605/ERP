import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { LineaCartera } from "../lib/operaciones";
import { lineaDePago, remesaDePagos, vencimientoPagable } from "../lib/remesasPago.fixture";
import { motivoCortoPago, prepararRemesaPago, transferenciasPrevistas } from "../lib/remesasPago";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn(), permisos: new Set<string>() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => permisos.has(p), empresa: "e1", usuario: null, token: "t" } }));

import { Pagos } from "./Pagos";
import { RemesasPago } from "./RemesasPago";

const CUENTAS = [
  { id: "bp1", alias: "CaixaBank", iban: "ES9121000418450200051332", banco: "CaixaBank", predeterminada: true, activa: true },
  { id: "bp2", alias: "Sabadell", iban: "ES8000810216730001234567", banco: "Sabadell", predeterminada: false, activa: true },
];
const MOTIVOS = [{ codigo: "AC04", nombre: "Cuenta cancelada", revisarCuenta: true }, { codigo: "AM04", nombre: "Saldo insuficiente", revisarCuenta: false }];
const RUTA = "/tesoreria/remesas-pago";
let respuestas: Record<string, unknown>;

/** La última pantalla abierta, con su dirección. */
let router: ReturnType<typeof createMemoryRouter>;
function montar(direccion = "/remesas-pago") {
  router = createMemoryRouter([{ path: "/remesas-pago/:id?", element: <RemesasPago /> }, { path: "/pagos/:id?", element: <Pagos /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [direccion] });
  return render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
}
const poner = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const boton = (name: string | RegExp) => screen.getByRole("button", { name });
const total = (etiqueta: string) => screen.getByText(etiqueta).closest("div")!;

beforeEach(() => {
  permisos.clear();
  permisos.add("pago.registrar");
  prepararRemesaPago([]);
  for (const f of [get, post, put, archivo]) f.mockReset();
  respuestas = { "/tesoreria/cuentas-bancarias/opciones": CUENTAS, [`${RUTA}/motivos-rechazo`]: MOTIVOS };
  get.mockImplementation((r: string) => {
    const clave = Object.keys(respuestas).sort((a, b) => b.length - a.length).find((k) => r === k || r.startsWith(`${k}?`));
    const v = clave ? respuestas[clave] : [];
    return typeof v === "function" ? Promise.resolve(v(r)) : v instanceof Error ? Promise.reject(v) : Promise.resolve(v);
  });
  Object.defineProperty(URL, "createObjectURL", { value: vi.fn(() => "blob:x"), configurable: true });
  Object.defineProperty(URL, "revokeObjectURL", { value: vi.fn(), configurable: true });
});

describe("Remesas de pago: lista", () => {
  it("se ve la situación de cada una y se filtra", async () => {
    respuestas[RUTA] = [
      remesaDePagos({ situacion: "PendienteAprobacion" }), remesaDePagos({ id: "r2", numero: 8, formato: "Confirming", situacion: "PagadaEnParte", rechazado: 60.5, total: 363, porPagar: 121, ultimoCargo: "2027-01-15" }),
      remesaDePagos({ id: "r3", numero: 9, situacion: "Anulada" }),
    ];
    montar();
    expect(await screen.findByText("Pendiente de aprobación")).toHaveClass("warn");
    const filas = screen.getAllByRole("row");
    expect(filas[1]).toHaveTextContent(/7.*10\/12\/2026.*CaixaBank.*Transferencia.*Pendiente de aprobación.*2.*423,50\s€/);
    expect(filas[2]).toHaveTextContent(/10\/12\/2026 – 15\/01\/2027.*Confirming.*Pagada en parte.*423,50\s€60,50\s€121,00\s€/);
    // Lo anulado no suma.
    expect(filas.slice(-1)[0]).toHaveTextContent(/847,00\s€.*60,50\s€.*544,50\s€/);
    poner("Cuenta de cargo", "bp2");
    fireEvent.change(screen.getByRole("searchbox", { name: "Buscar remesas de pago" }), { target: { value: "vega" } });
    await waitFor(() => expect(get.mock.calls.some(([r]) => /^\/tesoreria\/remesas-pago\?.*texto=vega/.test(r) && r.includes("cuenta=bp2") && r.includes("desde="))).toBe(true));
  });

  it("sin permiso no se lee, y con el de informes no se cambia ni se descarga", async () => {
    permisos.clear();
    montar();
    expect(screen.getByRole("note")).toHaveTextContent("No tienes permiso");
    permisos.add("informe.leer");
    respuestas[`${RUTA}/r1`] = remesaDePagos();
    act(() => { void router.navigate("/remesas-pago/r1"); });
    expect(await screen.findByRole("table", { name: "Pagos" })).toBeInTheDocument();
    for (const b of ["Registrar pago", "Descargar fichero", "Anular", "Cambiar ejecución"]) expect(screen.queryByRole("button", { name: b })).toBeNull();
    expect(screen.queryByLabelText("Seleccionar todos")).toBeNull();
    expect(boton("Imprimir")).toBeInTheDocument();
  });
});

describe("Remesas de pago: una nueva", () => {
  beforeEach(() => {
    respuestas[`${RUTA}/vencimientos`] = (r: string) => [
      vencimientoPagable("g1", "E-10", { numero: 2, totalPlazos: 3 }), vencimientoPagable("g2", "E-11"), vencimientoPagable("g3", "AB-1", { pendiente: -40, importe: -40 }),
      vencimientoPagable("g4", "V-1", { proveedorId: "p2", proveedorNombre: "Vega", ...(r.includes("cuenta=bp2") ? { admitido: false, motivo: "Se paga desde CaixaBank (ES91 …): inclúyelo en una remesa de esa cuenta." } : {}) }),
      vencimientoPagable("g5", "E-12", { remesaId: "r9", remesaNumero: 9 }),
      vencimientoPagable("g6", "C-1", { admitido: false, motivo: "Se paga por confirming (forma de pago «Confirming 90»), no por transferencia." }),
    ];
    respuestas[`${RUTA}/r1`] = remesaDePagos();
    respuestas[`${RUTA}/r1/fichero`] = { nombreArchivo: "transferencias-00007.xml", contenido: "<Document/>" };
  });

  it("se generan los seleccionados, con el abono descontado, y se descarga el fichero", async () => {
    post.mockResolvedValue({ remesa: remesaDePagos(), omitidos: [] });
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva remesa" }));
    expect(await screen.findByText("E-10")).toBeInTheDocument();
    // Hasta saber la cuenta de cargo no se pide la lista: cambiaría al cargarla.
    expect(get.mock.calls.filter(([r]) => r.startsWith(`${RUTA}/vencimientos`)).map(([r]) => r)).toEqual([`${RUTA}/vencimientos?formato=Transferencia&cuenta=bp1`]);
    expect(screen.queryByText("E-12")).toBeNull();
    fireEvent.click(boton("Ver los no remesables (2)"));
    expect(screen.getByText("En la remesa 9")).toBeInTheDocument();
    expect(screen.getByText("Pago por confirming")).toHaveAttribute("title", expect.stringContaining("Confirming 90"));
    expect(screen.queryByLabelText("Seleccionar C-1")).toBeNull();

    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    expect(total("4 vencimientos")).toHaveTextContent(/300,00\s€/);
    expect(total("Abonos")).toHaveTextContent(/40,00\s€/);
    expect(total("Total de la remesa")).toHaveTextContent(/260,00\s€/);
    expect(screen.getByText("· 2 transferencias")).toBeInTheDocument();
    poner("Fecha de ejecución", "2027-01-15");
    poner("Cargo en cuenta", "cada");
    fireEvent.click(screen.getByLabelText("Transferencias inmediatas"));
    fireEvent.click(boton("Generar remesa"));
    await waitFor(() => expect(post).toHaveBeenCalledWith(RUTA, {
      formato: "Transferencia", vencimientos: [{ tipo: "Gasto", documentoId: "g1", numero: 2 }, { tipo: "Gasto", documentoId: "g2", numero: 1 }, { tipo: "Gasto", documentoId: "g3", numero: 1 }, { tipo: "Gasto", documentoId: "g4", numero: 1 }],
      fecha: "2027-01-15", cuentaBancariaId: "bp1", agrupar: true, cargoUnico: false, inmediata: true, notas: null,
    }));
    await waitFor(() => expect(URL.createObjectURL).toHaveBeenCalled());
    expect(await screen.findByRole("table", { name: "Pagos" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/remesas-pago/r1");
  });

  it("si requiere aprobación no se descarga, y un abono solo no se remesa", async () => {
    post.mockResolvedValue({ remesa: remesaDePagos({ situacion: "PendienteAprobacion" }), omitidos: [] });
    montar("/remesas-pago/nuevo");
    fireEvent.click(await screen.findByLabelText("Seleccionar AB-1"));
    fireEvent.click(boton("Generar remesa"));
    expect(await screen.findByRole("alert")).toHaveTextContent("Selecciona al menos una factura.");
    fireEvent.click(screen.getByLabelText("Seleccionar V-1"));
    fireEvent.click(boton("Generar remesa"));
    expect(await screen.findByText("Remesa generada, pendiente de aprobación.")).toBeInTheDocument();
    expect(URL.createObjectURL).not.toHaveBeenCalled();
  });

  it("al cambiar de cuenta o de formato se vuelve a ver qué entra", async () => {
    montar("/remesas-pago/nuevo");
    fireEvent.click(await screen.findByLabelText("Seleccionar V-1"));
    poner("Cuenta de cargo", "bp2");
    await waitFor(() => expect(screen.queryByLabelText("Seleccionar V-1")).toBeNull());
    expect(total("Total de la remesa")).toHaveTextContent(/0,00\s€/);
    poner("Formato", "Confirming");
    poner("Vencimiento hasta", "2027-01-31");
    await waitFor(() => expect(get.mock.calls.slice(-1)[0][0]).toBe(`${RUTA}/vencimientos?formato=Confirming&hasta=2027-01-31&cuenta=bp2`));
    expect(screen.queryByLabelText("Transferencias inmediatas")).toBeNull();
    expect(screen.getByLabelText("Pago desde")).toBeInTheDocument();
  });

  it("desde los pagos pendientes se abre con los seleccionados, abonos incluidos", async () => {
    const linea = (documentoId: string, numero: string, extra: Partial<LineaCartera> = {}): LineaCartera => ({
      tipo: "Gasto", documentoId, numero, registro: null, concepto: null, terceroId: "p1", tercero: "Envases Levante SL", emision: "2026-12-01", vencimiento: null, plazos: 1, vence: "2027-01-10", importe: 100, pendiente: 100, divisa: "EUR",
      pendienteDivisa: null, diasVencido: 0, formaPago: null, medio: null, cuentaBancariaId: null, remesa: null, ...extra,
    });
    respuestas["/tesoreria/cartera"] = {
      alaFecha: "2026-12-26", pendiente: 300, vencido: 0, aFavor: 40, hayMas: false,
      lineas: [linea("g1", "E-10", { vencimiento: 2, plazos: 3 }), linea("g6", "C-1"), linea("g3", "AB-1", { importe: -40, pendiente: -40 }), linea("g5", "E-12", { remesa: 9, remesaId: "r1" })],
    };
    montar("/pagos");
    fireEvent.click(await screen.findByLabelText("Seleccionar AB-1"));
    // Un abono solo no es un pago.
    expect(screen.queryByRole("button", { name: "Incluir en una remesa" })).toBeNull();
    fireEvent.click(screen.getByLabelText("Seleccionar E-10, plazo 2"));
    fireEvent.click(screen.getByLabelText("Seleccionar C-1"));
    fireEvent.click(boton("Incluir en una remesa"));
    expect(await screen.findByText(/1 de los vencimientos seleccionados no es remesable/)).toBeInTheDocument();
    expect(total("Total de la remesa")).toHaveTextContent(/60,00\s€/);

    act(() => { void router.navigate("/pagos"); });
    fireEvent.click(await screen.findByText("En remesa 9"));
    expect(await screen.findByRole("table", { name: "Pagos" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/remesas-pago/r1");
  });

  it("cada motivo, en corto; y cuántas transferencias salen", () => {
    const de = (motivo: string, extra = {}) => motivoCortoPago(vencimientoPagable("g", "X", { admitido: false, motivo, ...extra }));
    expect(de("Se paga con pagaré, no desde un fichero bancario (forma de pago «Pagaré 60»).")).toBe("Pago con pagaré");
    expect(de("Se paga por recibo domiciliado: lo carga el proveedor en la cuenta, no se le transfiere.")).toBe("Pago por recibo domiciliado");
    expect(de("Se paga desde Sabadell (ES80 …): inclúyelo en una remesa de esa cuenta.")).toBe("Otra cuenta de cargo");
    expect(de("Vega no tiene una cuenta bancaria para pagarle.")).toBe("Sin cuenta bancaria");
    expect(de("Está en USD, y las remesas de pagos van en euros.")).toBe("Otra divisa");
    expect(de("Litigio", { bloqueado: true })).toBe("Pagos bloqueados");
    const [una, otra, abono, ajena] = [vencimientoPagable("1", "a"), vencimientoPagable("2", "b"), vencimientoPagable("3", "c", { pendiente: -10 }), vencimientoPagable("4", "d", { proveedorId: "p2" })];
    expect([transferenciasPrevistas([una, otra, ajena], true), transferenciasPrevistas([una, otra, ajena], false), transferenciasPrevistas([una, otra, abono, ajena], false)]).toEqual([2, 3, 2]);
  });
});

describe("Remesas de pago: su ficha", () => {
  const abrir = async (remesa = remesaDePagos()) => { respuestas[`${RUTA}/r1`] = remesa; montar("/remesas-pago/r1"); return screen.findByRole("table", { name: "Pagos" }); };

  it("se paga con las comisiones propuestas y la factura de la entidad", async () => {
    respuestas[`${RUTA}/r1/propuesta`] = { fecha: "2026-12-26", vencimientos: 3, transferencias: 2, nominal: 423.5, comisiones: 1.6, iva: 0.34 };
    post.mockResolvedValue(remesaDePagos({ situacion: "Pagada", estado: "Pagada", porPagar: 0, liquidaciones: [{ tipo: "Pago", fecha: "2026-12-10", adeudos: 3, nominal: 423.5, comisiones: 0, liquido: 423.5, operacionId: "o1", operacion: "PG2026/000009" }],
      facturas: [{ gastoId: "g1", numero: "LQ-1", fecha: "2026-12-10", total: 1.94, operacionId: "o2" }] }));
    await abrir();
    fireEvent.click(boton("Registrar pago"));
    const dialogo = await screen.findByRole("dialog", { name: "Pago de la remesa 7" });
    await waitFor(() => expect(within(dialogo).getByLabelText("Comisiones (€)")).toHaveValue(1.6));
    expect(within(dialogo).getByText("Cargo en cuenta").closest("div")).toHaveTextContent(/425,44\s€/);
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar pago" }));
    expect(await within(dialogo).findByRole("alert")).toHaveTextContent("número de la factura");
    poner(/^Nº de factura de la entidad/, "LQ-1");
    poner("Fecha de cargo", "unico");
    poner("Día del cargo", "2026-12-11");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar pago" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith(`${RUTA}/r1/pagar`, { fecha: "2026-12-11", hasta: expect.stringMatching(/^\d{4}-/), gastos: { comisiones: 1.6, iva: 0.34, numeroFactura: "LQ-1" } }));
    expect(await screen.findByText("Pago registrado.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Registrar pago" })).toBeNull();
    fireEvent.click(screen.getByRole("tab", { name: "Liquidación" }));
    expect(within(screen.getByRole("table", { name: "Movimientos del banco" })).getByRole("button", { name: "PG2026/000009" })).toBeInTheDocument();
    expect(within(screen.getByRole("table", { name: "Facturas de la entidad" })).getByRole("button", { name: "LQ-1" })).toBeInTheDocument();
  });

  it("el banco rechaza una transferencia entera, con su motivo y sus gastos", async () => {
    const pagada = remesaDePagos({ situacion: "Pagada", estado: "Pagada", porPagar: 0, ivaComisiones: 21, liquidaciones: [{ tipo: "Pago", fecha: "2026-12-10", adeudos: 3, nominal: 423.5, comisiones: 0, liquido: 423.5, operacionId: "o1", operacion: "PG2026/000009" }] });
    pagada.lineas = pagada.lineas!.map((l) => ({ ...l, movimientoId: `m${l.id}` }));
    const tabla = await abrir(pagada);
    expect(within(tabla).getAllByText("Pagado")).toHaveLength(3);
    // De la transferencia de dos facturas, al marcar una van las dos.
    fireEvent.click(screen.getByLabelText("Seleccionar E-11"));
    expect(screen.getByRole("toolbar")).toHaveTextContent(/2 seleccionados · 363,00\s€/);
    fireEvent.click(boton("Registrar rechazo"));
    const dialogo = await screen.findByRole("dialog", { name: "Pagos rechazados de la remesa 7" });
    await within(dialogo).findAllByRole("option", { name: "AC04 · Cuenta cancelada" });
    expect(within(dialogo).getAllByRole("row")).toHaveLength(2);
    poner("Motivo de E-10, E-11", "AC04");
    expect(within(dialogo).getByText("Requiere revisar la cuenta bancaria del proveedor")).toBeInTheDocument();
    poner("Gastos de E-10, E-11", "4.84");
    expect(within(dialogo).getByLabelText("IVA (€)")).toHaveValue(0.84);
    expect(within(dialogo).getByText("Abono en cuenta").closest("div")).toHaveTextContent(/358,16\s€/);
    poner(/^Nº de factura de la entidad/, "LQ-2");
    post.mockResolvedValue([]);
    const rechazada = { estado: "Rechazada" as const, fechaRechazo: "2026-12-14", codigoRechazo: "AC04", motivoRechazo: "Cuenta cancelada", revisarCuenta: true, operacionRechazoId: "o3" };
    respuestas[`${RUTA}/r1`] = { ...pagada, rechazado: 363, total: 60.5, lineas: pagada.lineas.map((l) => (l.transferencia === "RP7-1" ? { ...l, ...rechazada } : l)) };
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar rechazo" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith(`${RUTA}/rechazos`, { pagos: [{ lineaId: "10", codigo: "AC04", motivo: null, gastos: 4.84 }], fecha: expect.any(String), iva: 0.84, numeroFactura: "LQ-2" }));
    const fila = (await screen.findAllByText("Rechazado", { selector: ".pill" }))[0].closest("tr")!;
    expect(fila).toHaveTextContent(/14\/12\/2026 · AC04 · Cuenta cancelada.*Revisar cuenta bancaria/);
    // Ya ha pasado por el banco: se deshace anulando su operación.
    expect(within(fila).queryByRole("button", { name: "Deshacer" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
  });

  it("pendiente de aprobación se firma desde la ficha y su fichero no se descarga", async () => {
    permisos.add("aprobacion.gestionar");
    respuestas["/aprobaciones/documento"] = [{
      id: "s1", tipoDocumento: "RemesaPago", documentoId: "r1", referencia: "Remesa de pagos nº 7", importe: 423.5, estado: "Pendiente", creadoEn: "2026-12-05T10:00:00Z", solicitanteNombre: "Ana", motivo: null, puedoResolver: false,
      pasos: [{ nivel: 1, nombre: "Dirección", estado: "Pendiente", aprobadores: ["Luis"], firma: null, enNombreDe: null, en: null, comentario: null }],
    }];
    await abrir(remesaDePagos({ situacion: "PendienteAprobacion", estado: "PendienteAprobacion" }));
    expect(await screen.findByText(/Requiere aprobación antes de entregarla al banco\..*Dirección: Luis/)).toBeInTheDocument();
    for (const b of ["Registrar pago", "Descargar fichero", "Marcar presentada", "Avisar a proveedores"]) expect(screen.queryByRole("button", { name: b })).toBeNull();
    expect(screen.getByRole("tab", { name: "Aprobación" })).toBeInTheDocument();
    expect(boton("Cambiar ejecución")).toBeInTheDocument();
  });

  it("antes de entregarla se cambia la ejecución y se quitan pagos; después se avisa a los proveedores", async () => {
    await abrir();
    fireEvent.click(boton("Cambiar ejecución"));
    poner("Fecha de ejecución", "2027-01-20");
    put.mockResolvedValue(remesaDePagos({ fechaEjecucion: "2027-01-20" }));
    fireEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith(`${RUTA}/r1`, { fechaEjecucion: "2027-01-20", cargoUnico: true, inmediata: false }));
    expect(await screen.findByText("Fichero actualizado. Descárgalo de nuevo.")).toBeInTheDocument();

    fireEvent.click(screen.getByLabelText("Seleccionar E-20"));
    fireEvent.click(boton("Quitar de la remesa"));
    post.mockResolvedValue(remesaDePagos());
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Quitar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith(`${RUTA}/r1/quitar`, { lineas: ["20"] }));

    await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
    fireEvent.click(boton("Marcar presentada"));
    poner("Fecha de presentación", "2026-12-26");
    post.mockResolvedValue(remesaDePagos({ situacion: "Presentada", fechaPresentacion: "2026-12-26" }));
    fireEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Marcar presentada" }));
    expect(await screen.findByRole("button", { name: "Deshacer presentación" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Cambiar ejecución" })).toBeNull();

    respuestas[`${RUTA}/r1/avisos`] = [
      { transferencia: "RP7-1", proveedor: "Envases Levante SL", documentos: 2, importe: 363, correos: ["cobros@envases.es"], avisadoEn: null, motivo: null },
      { transferencia: "RP7-2", proveedor: "Vega Fitosanitarios SL", documentos: 1, importe: 60.5, correos: [], avisadoEn: null, motivo: null },
    ];
    archivo.mockResolvedValue(new Blob(["%PDF"]));
    fireEvent.click(boton("Avisar a proveedores"));
    const dialogo = await screen.findByRole("dialog", { name: "Avisos de pago de la remesa 7" });
    expect(await within(dialogo).findByLabelText("Correo de Envases Levante SL")).toHaveValue("cobros@envases.es");
    // Sin correo no va marcado.
    expect(within(dialogo).getByLabelText("Seleccionar Vega Fitosanitarios SL")).not.toBeChecked();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Imprimir el aviso de Vega Fitosanitarios SL" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith(`${RUTA}/r1/avisos/pdf?transferencia=RP7-2`));
    fireEvent.click(within(dialogo).getByLabelText("Seleccionar Vega Fitosanitarios SL"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Enviar 2 avisos" }));
    expect(await within(dialogo).findByRole("alert")).toHaveTextContent("Indica el correo de Vega Fitosanitarios SL.");
    poner("Correo de Vega Fitosanitarios SL", "pagos@vega.es");
    post.mockResolvedValue({ enviados: 1, problemas: ["Vega Fitosanitarios SL: no se ha podido enviar el correo."], remesa: remesaDePagos({ situacion: "Presentada", lineas: [lineaDePago("10", 121, { avisadoEn: "2026-12-26T10:00:00Z" })] }) });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Enviar 2 avisos" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith(`${RUTA}/r1/avisos`, { avisos: [{ transferencia: "RP7-1", email: "cobros@envases.es" }, { transferencia: "RP7-2", email: "pagos@vega.es" }] }));
    expect(await screen.findByText("1 aviso enviado.")).toBeInTheDocument();
    expect(screen.getByText(/no se ha podido enviar el correo/)).toBeInTheDocument();
    expect(screen.getByText(/Avisado el 26\/12\/2026/)).toBeInTheDocument();
  });

  it("los rechazos se leen del fichero del banco", async () => {
    respuestas[RUTA] = [remesaDePagos({ situacion: "Pagada" })];
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Importar rechazos" }));
    post.mockResolvedValueOnce({
      fecha: "2026-12-14", ivaComisiones: 21, entidadConFicha: true, rechazos: [
        { remesaNumero: 7, remesaId: "r1", lineaId: "10", documento: "E-10, E-11", proveedor: "Envases Levante SL", importe: 363, codigo: "AC04", motivo: "Cuenta cancelada", revisarCuenta: true, problema: null },
        { remesaNumero: null, remesaId: null, lineaId: null, documento: "X-1", proveedor: "", importe: 12, codigo: "AM04", motivo: null, revisarCuenta: false, problema: "No corresponde a ningún pago de la empresa." },
      ],
    });
    const fichero = Object.assign(new File(["<Document/>"], "rechazos.xml"), { text: () => Promise.resolve("<Document/>") });
    fireEvent.change(screen.getByLabelText("Fichero de rechazos"), { target: { files: [fichero] } });
    await waitFor(() => expect(post).toHaveBeenCalledWith(`${RUTA}/rechazos/leer`, { contenido: "<Document/>" }));
    expect(await screen.findByRole("table", { name: "Rechazos no registrables" })).toHaveTextContent(/X-1.*No corresponde a ningún pago/);
    expect(screen.getByLabelText("Fecha del rechazo")).toHaveValue("2026-12-14");
    post.mockResolvedValueOnce([]);
    fireEvent.click(boton("Registrar 1 rechazo"));
    await waitFor(() => expect(post).toHaveBeenCalledWith(`${RUTA}/rechazos`, { pagos: [{ lineaId: "10", codigo: "AC04", motivo: null, gastos: 0 }], fecha: "2026-12-14", iva: 0, numeroFactura: null }));
    expect(await screen.findByText("1 rechazo registrado.")).toBeInTheDocument();
  });
});
