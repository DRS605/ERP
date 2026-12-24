// V4b3: cambiar tickets por una factura y devolver en el mostrador; la ficha y la lista de facturas con unos y otras.
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { CambiarPorFactura } from "../components/CambiarPorFactura";
import { UltimasVentas } from "../components/TicketsMostrador";
import { ApiError } from "../lib/api";
import { numeroDeTicket, valeDe, type TicketCanjeable } from "../lib/canje";
import type { CobroFactura, Factura } from "../lib/facturas";
import { facturaDePrueba, facturaEnLista } from "../lib/facturas.fixture";
import type { VentaReciente } from "../lib/mostrador";
import { ProveedorToast } from "../lib/toast";
import { Facturas } from "./Facturas";

const BAR = { id: "c1", codigo: "1", nombre: "Bar La Plaza SL", nifFiscal: "B12345674" };
const ticket = (n: number, mas: Partial<TicketCanjeable> = {}): TicketCanjeable => ({ id: `t${n}`, numero: `T2026/00000${n}`, fecha: "2026-12-01", clienteId: null, cliente: null, total: 10 * n, ...mas });
const NUEVA = { id: "f9", numeroCompleto: "FA2026/000009", clienteNombre: BAR.nombre, total: 10 };

let respuestas: Record<string, unknown>;
let sinNif: boolean;
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  document.getElementById("rollo-impresion")?.remove();
  permisos.sin = "";
  sinNif = false;
  respuestas = { "/clientes/buscar": { elementos: [BAR] }, "/clientes/c1": BAR };
  get.mockImplementation((r: string) => Promise.resolve(respuestas[r] ?? respuestas[r.split("?")[0]] ?? []));
  post.mockImplementation(async (r: string, c: { ticketIds: string[]; clienteId: string | null }) => {
    if (r === "/tickets/canje/prever") {
      if (sinNif) throw new ApiError("Para hacerle la factura hace falta el NIF de Bar La Plaza SL: ponlo en su ficha.", 400, "canje.sin_nif");
      const tickets = c.ticketIds.map((id) => ({ id, numero: `T2026/00000${id.slice(1)}`, fecha: "2026-12-01", total: 10 * Number(id.slice(1)), esRectificativa: false }));
      const total = tickets.reduce((s, t) => s + t.total, 0);
      return {
        serie: "FA", fecha: "2026-12-24", clienteId: c.clienteId ?? "c1", cliente: BAR.nombre, nif: BAR.nifFiscal, mencionFiscal: null, tickets, pendiente: 0, avisos: ["El ticket se vendió a otro nombre."],
        importes: { base: total / 1.21, iva: total - total / 1.21, recargo: 0, retencion: 0, total }, impuestos: [],
      };
    }
    if (r === "/tickets/canje") return NUEVA;
    if (r === "/tickets/devolucion/prever") return { abono: 6.6, descontado: 2, aDevolver: 4.6, puedeQuedarAFavor: true, avisos: [] };
    if (r === "/tickets/devolucion") return { devolucionId: "d1", devolucion: "DV2026/000001", abonos: [{ id: "r1", numero: "RT2026/000001", importe: -6.6 }], facturas: [{ id: "f8", numero: "FA2026/000008", importe: -6.6 }], abono: 6.6, devuelto: 4.6, aFavor: 0, error: null };
    return {};
  });
  put.mockResolvedValue({ ...BAR, nifFiscal: "B98765431" });
  archivo.mockResolvedValue({ text: () => Promise.resolve('<svg viewBox="0 0 204 300"></svg>') });
});

function montar(que: React.ReactElement, ruta = "/") {
  const router = createMemoryRouter([{ path: "/", element: que }, { path: "/facturas/:id?", element: <Facturas /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const mandados = (ruta: string) => post.mock.calls.filter((c) => c[0] === ruta).map((c) => c[1]);
const boton = (name: string | RegExp) => screen.getByRole("button", { name });
const cuando = async (nombre: string | RegExp) => { await waitFor(() => expect(boton(nombre)).toBeEnabled()); return boton(nombre); };

describe("Lo que se busca", () => {
  it("vale el número escrito y el código QR del ticket", () => {
    expect(numeroDeTicket(" T2026/000005 ")).toBe("T2026/000005");
    expect(numeroDeTicket("https://www2.agenciatributaria.gob.es/wlpl/TIKE-CONT/ValidarQR?nif=B12345674&numserie=T2026%2F000005&fecha=01-12-2026&importe=10.00")).toBe("T2026/000005");
    expect(numeroDeTicket("bar")).toBe("bar");
  });
  it("un ticket vale lo que queda de él", () => {
    expect([valeDe({ total: 10 }), valeDe({ total: 10, corregido: -4 })]).toEqual([10, 6]);
  });
});

describe("Cambiar tickets por una factura", () => {
  const hecha = vi.fn();
  const alEmitir = vi.fn();
  beforeEach(() => { hecha.mockReset(); alEmitir.mockReset(); });
  const abrir = (tickets: TicketCanjeable[]) => montar(<CambiarPorFactura tickets={tickets} alEmitir={alEmitir} onHecha={hecha} onCerrar={() => undefined} />);
  async function aNombreDelBar() {
    fireEvent.change(screen.getByLabelText("A nombre de"), { target: { value: "bar" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Bar La Plaza/ }));
  }

  it("se dice a nombre de quién, se añaden los demás que tenga y se emite", async () => {
    respuestas["/tickets/canjeables?clienteId=c1"] = { hayMas: false, tickets: [ticket(1, { clienteId: "c1" }), ticket(2, { clienteId: "c1" }), ticket(3, { clienteId: "c1", corregido: -5 })] };
    abrir([ticket(1)]);
    expect(boton("Crear factura")).toBeDisabled();
    expect(mandados("/tickets/canje/prever")).toEqual([]);
    await aNombreDelBar();
    expect(await screen.findByText("El ticket se vendió a otro nombre.")).toBeInTheDocument();

    const otros = within(await screen.findByRole("region", { name: "Otros tickets del cliente" }));
    expect(otros.getByText(/tiene otros 2 tickets sin factura/)).toBeInTheDocument();
    expect(otros.getByText("T2026/000003").closest("li")).toHaveTextContent("25,00 €");
    fireEvent.click(otros.getByRole("button", { name: "Añadirlos todos" }));
    expect(screen.queryByRole("region", { name: "Otros tickets del cliente" })).toBeNull();
    fireEvent.click(await screen.findByRole("button", { name: "Quitar T2026/000003" }));

    fireEvent.click(await cuando("Crear factura"));
    expect(await screen.findByRole("dialog", { name: "Factura emitida" })).toHaveTextContent("FA2026/000009 a nombre de Bar La Plaza SL, de 10,00 €.");
    expect(mandados("/tickets/canje")).toEqual([{ ticketIds: ["t1", "t2"], clienteId: "c1" }]);
    expect([hecha.mock.calls.length, alEmitir.mock.calls.length]).toEqual([1, 1]);
    fireEvent.click(boton("Imprimir en rollo"));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/facturas/f9/rollo.svg"));
  });

  it("si le falta el NIF se le pone sin salir", async () => {
    sinNif = true;
    respuestas["/clientes/c1"] = { ...BAR, nifFiscal: null, calle: "Mayor 1" };
    abrir([ticket(1, { clienteId: "c1", cliente: BAR.nombre })]);
    fireEvent.click(await screen.findByRole("button", { name: "Indicar NIF" }));
    const d = within(await screen.findByRole("dialog", { name: "Datos de facturación" }));
    await waitFor(() => expect(d.getByLabelText("Domicilio")).toHaveValue("Mayor 1"));
    fireEvent.change(d.getByLabelText("NIF"), { target: { value: "B98765431" } });
    sinNif = false;
    fireEvent.click(d.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/clientes/c1", expect.objectContaining({ nifFiscal: "B98765431", nombre: BAR.nombre, calle: "Mayor 1", email: null })));
    await cuando("Crear factura");
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("lo que corrige a uno que ya tiene factura va con sus mismos datos", async () => {
    abrir([ticket(1, { id: "t5", total: -4, corrige: ["T2026/000001"] })]);
    await cuando("Crear factura");
    expect(screen.queryByLabelText("A nombre de")).toBeNull();
    expect(mandados("/tickets/canje/prever")).toEqual([{ ticketIds: ["t5"], clienteId: null }]);
  });

  it("se da de alta a quien no era cliente", async () => {
    post.mockImplementation(async (r: string) => (r === "/clientes" ? { ...BAR, id: "c2", nombre: "Ana Ruiz" } : []));
    abrir([ticket(1)]);
    fireEvent.click(boton("Cliente nuevo"));
    const d = within(await screen.findByRole("dialog", { name: "Cliente nuevo" }));
    fireEvent.click(d.getByRole("button", { name: "Dar de alta" }));
    expect(await d.findByText("Indica la razón social o el nombre y apellidos.")).toBeInTheDocument();
    fireEvent.change(d.getByLabelText("Razón social o nombre y apellidos"), { target: { value: "Ana Ruiz" } });
    fireEvent.change(d.getByLabelText("Código postal"), { target: { value: "30001" } });
    expect(d.getByLabelText("Provincia")).toHaveValue("Murcia");
    fireEvent.click(d.getByRole("button", { name: "Dar de alta" }));
    expect(await screen.findByText("Ana Ruiz")).toBeInTheDocument();
    expect(screen.queryByRole("dialog", { name: "Cliente nuevo" })).toBeNull();
  });
});

describe("Devolver en el mostrador", () => {
  const VENTA: VentaReciente = { id: "t1", numero: "T2026/000001", esFactura: false, fecha: "2026-12-01", hora: "10:05:33", cliente: BAR.nombre, clienteId: "c1", total: 10, metodos: "Tarjeta y efectivo", pendiente: 0, anulada: false } as VentaReciente;
  const devolvible = (id: string, descripcion: string, cuanto: number, devuelta = 0) => ({
    albaranId: null, lineaAlbaranId: null, facturaId: "t1", lineaFacturaId: id, numero: "T2026/000001", fecha: "2026-12-01", productoId: id, descripcion, referenciaCliente: null, entregada: cuanto + devuelta, devuelta, devolvible: cuanto,
    porFacturar: 0, precioUnitario: 3.3, porcentajeDescuento: 0, divisa: "EUR", facturas: [], facturarANombre: null,
  });
  const devuelto = vi.fn();
  async function abrir(venta: Partial<VentaReciente> = {}, imprimir = true) {
    devuelto.mockReset();
    Object.assign(respuestas, {
      "/tickets/ultimos": [{ ...VENTA, ...venta }],
      "/devoluciones-venta/devolvible": { lineas: [devolvible("l1", "Agua", 3), devolvible("l2", "Pan", 1, 1)], sinMercancia: ["Papel de regalo"], hayMas: false },
      "/motivos-incidencia": [
        { id: "m1", nombre: "No lo quiere", activo: true, paraDevoluciones: true, destino: "Almacen", pideExplicacion: false },
        { id: "m2", nombre: "Otro", activo: true, paraDevoluciones: true, destino: "Revisar", pideExplicacion: true },
        { id: "m3", nombre: "Reclamación", activo: true, paraDevoluciones: false, destino: "Almacen", pideExplicacion: false },
      ],
    });
    montar(<UltimasVentas metodos={["Efectivo", "Tarjeta"]} cajaId="k1" almacenId="a1" imprimir={imprimir} onDevuelto={devuelto} onCerrar={() => undefined} />);
    fireEvent.click(await screen.findByRole("button", { name: "Devolver" }));
    await screen.findByLabelText("Cantidad a devolver de Agua");
  }

  it("entra lo que trae, se le abona y se le da el dinero como pagó", async () => {
    await abrir();
    expect(boton("Devolver")).toBeDisabled();
    expect(boton("Tarjeta")).toHaveAttribute("aria-pressed", "true");
    fireEvent.click(boton("Sumar 1 de Agua"));
    fireEvent.click(boton("Sumar 1 de Agua"));
    expect(screen.getByText("Indica el motivo de la devolución.")).toBeInTheDocument();
    expect(screen.queryByRole("option", { name: "Reclamación" })).toBeNull();
    expect(screen.getByText(/«Papel de regalo» no es mercancía: se quita/)).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Motivo"), { target: { value: "m1" } });
    fireEvent.click(boton("Efectivo"));
    fireEvent.click(await cuando(/^Devolver 4,60\s€$/));

    expect(await screen.findByRole("status")).toHaveTextContent("Dale 4,60 € en efectivo");
    expect(mandados("/tickets/devolucion")).toEqual([{
      lineas: [{ cantidad: 2, albaranId: null, lineaAlbaranId: null, facturaId: "t1", lineaFacturaId: "l1", destino: null, lote: null, motivoId: null }],
      motivoId: "m1", explicacion: null, metodo: "Efectivo", cajaId: "k1", almacenId: "a1",
    }]);
    expect(devuelto).toHaveBeenCalledTimes(1);
    // El abono y, si el ticket se había cambiado por una factura, la que lo corrige.
    await waitFor(() => expect(archivo.mock.calls.map((c) => c[0])).toEqual(["/facturas/r1/rollo.svg", "/facturas/f8/rollo.svg"]));
  });

  it("no se devuelve más de lo que se llevó, y lo que debía se descuenta", async () => {
    await abrir({}, false);
    fireEvent.change(screen.getByLabelText("Cantidad a devolver de Pan"), { target: { value: "2" } });
    expect(screen.getByRole("alert")).toHaveTextContent("«Pan»: solo se pueden devolver 1.");
    fireEvent.click(boton("Devolver todo"));
    expect([screen.getByLabelText("Cantidad a devolver de Agua"), screen.getByLabelText("Cantidad a devolver de Pan")].map((x) => (x as HTMLInputElement).value)).toEqual(["3", "1"]);
    fireEvent.change(screen.getByLabelText("Motivo"), { target: { value: "m2" } });
    expect(screen.getByText("Indica la explicación.")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Descripción"), { target: { value: "Golpeado" } });
    expect(await screen.findByText(/Se descuenta la deuda de 2,00/)).toBeInTheDocument();
    fireEvent.click(boton("Dejar a favor del cliente"));
    fireEvent.click(await cuando(/^Abonar 6,60\s€$/));
    await screen.findByRole("dialog", { name: "Devolución realizada" });
    expect(mandados("/tickets/devolucion")[0]).toMatchObject({ metodo: null, explicacion: "Golpeado" });
    expect(archivo).not.toHaveBeenCalled();
  });

  it("sin saber quién es no se le puede dejar nada a favor, y hace falta permiso para darle el dinero", async () => {
    permisos.sin = "cobro.registrar";
    post.mockImplementation(async () => ({ abono: 3.3, descontado: 0, aDevolver: 3.3, puedeQuedarAFavor: false, avisos: [] }));
    await abrir({ cliente: null, clienteId: null });
    expect(screen.queryByRole("group", { name: "Forma de devolución" })).toBeNull();
    fireEvent.click(boton("Sumar 1 de Agua"));
    fireEvent.change(screen.getByLabelText("Motivo"), { target: { value: "m1" } });
    expect(await screen.findByText(/Sin permiso para devolver dinero/)).toBeInTheDocument();
    expect(boton(/^Abonar 3,30/)).toBeDisabled();
  });
});

describe("Las últimas ventas", () => {
  it("se busca con el código del ticket y dicen en qué factura están", async () => {
    respuestas["/tickets/ultimos"] = [
      { id: "t1", numero: "T2026/000001", esFactura: false, fecha: "2026-12-01", hora: null, cliente: null, clienteId: null, total: 10, metodos: "Efectivo", pendiente: 0, anulada: false, facturaId: "f9", factura: "FA2026/000009" },
      { id: "t2", numero: "T2026/000002", esFactura: false, fecha: "2026-12-01", hora: null, cliente: null, clienteId: null, total: 10, metodos: "Efectivo", pendiente: 0, anulada: false, corregida: true },
      { id: "t3", numero: "T2026/000003", esFactura: false, fecha: "2026-12-01", hora: null, cliente: null, clienteId: null, total: 10, metodos: "Efectivo", pendiente: 0, anulada: false },
    ];
    montar(<UltimasVentas metodos={["Efectivo"]} imprimir onDevuelto={() => undefined} onCerrar={() => undefined} />);
    const fila = async (n: number) => (await screen.findByText(`T2026/00000${n}`)).closest("li")!;
    expect(await fila(1)).toHaveTextContent("Cambiado por la factura FA2026/000009");
    const botones = async (n: number) => within(await fila(n)).getAllByRole("button").map((b) => b.textContent);
    expect([await botones(1), await botones(2), await botones(3)]).toEqual([
      ["T2026/000001", "FA2026/000009", "Devolver", "Imprimir", "Enviar"], ["T2026/000002", "Imprimir", "Enviar"], ["T2026/000003", "Cambiar por factura", "Devolver", "Imprimir", "Enviar"]]);
    fireEvent.change(screen.getByLabelText("Número del ticket o cliente"), { target: { value: "https://x/ValidarQR?nif=B1&numserie=T2026%2F000003&importe=10" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tickets/ultimos?texto=T2026%2F000003"));
  });
});

describe("En la ficha de la factura", () => {
  const servir = (factura: Factura, cobro: Partial<CobroFactura> = {}) => {
    respuestas["/facturas/f1"] = factura;
    respuestas["/facturas/f1/cobro"] = { total: 121, cobrado: 0, pendiente: 121, situacion: "PorCobrar", vencimientos: [], cobros: [], ...cobro };
    montar(<p />, "/facturas/f1");
  };
  const acciones = () => screen.getAllByRole("button").map((b) => b.textContent);

  it("un ticket se cambia por una factura, y ya cambiado no se anula", async () => {
    servir(facturaDePrueba({ tipo: "Simplificada", numeroCompleto: "T2026/000001" }));
    fireEvent.click(await screen.findByRole("button", { name: "Cambiar por factura" }));
    expect(await screen.findByRole("dialog", { name: "Cambiar por una factura" })).toHaveTextContent("A nombre de ACME SL");
  });

  it("ya cambiado dice en cuál está y pide la factura de lo que se le corrigió después", async () => {
    servir(facturaDePrueba({
      tipo: "Simplificada", numeroCompleto: "T2026/000001", canjeadaEnId: "f9", canjeadaEnNumero: "FA2026/000009",
      correcciones: [{ id: "r1", numero: "RT2026/000001", fecha: "2026-12-05", metodo: "Diferencias", cambia: { base: -10, iva: -2.1, recargo: 0, retencion: 0, total: -12.1 }, facturaId: null, facturaNumero: null }],
    }));
    expect(await screen.findByText(/Canjeado por la factura/)).toHaveTextContent("Canjeado por la factura FA2026/000009, en poder del cliente.");
    expect(acciones()).not.toContain("Cambiar por factura");
    expect(acciones()).not.toContain("Anular…");
    fireEvent.click(boton("Crear factura"));
    await waitFor(() => expect(mandados("/tickets/canje/prever")).toEqual([{ ticketIds: ["r1"], clienteId: null }]));
  });

  it("la que se hizo a cambio de tickets se cobra y se corrige en ellos", async () => {
    const canjeados = [{ id: "t1", numero: "T2026/000001", fecha: "2026-12-01", total: 60.5, esRectificativa: false }, { id: "t2", numero: "T2026/000002", fecha: "2026-12-02", total: 60.5, esRectificativa: false }];
    const linea = facturaDePrueba().lineas[0];
    servir(
      facturaDePrueba({ esCanje: true, canjeados, lineas: canjeados.map((t) => ({ ...linea, descripcion: `Lo del ${t.id}`, base: 50, ticket: t })) }),
      { tickets: [{ id: "t1", numero: "T2026/000001", total: 60.5, cobrado: 60.5, pendiente: 0 }, { id: "t2", numero: "T2026/000002", total: 60.5, cobrado: 0, pendiente: 60.5 }], cobrado: 60.5, pendiente: 60.5 });
    expect(await screen.findByText(/Emitida en canje de 2 tickets/)).toBeInTheDocument();
    for (const no of ["Rectificar", "Copiar", "Devolver", "Reclamación", "Registrar cobro", "Cambiar por factura"]) expect(acciones()).not.toContain(no);
    expect(acciones()).toContain("Anular…");
    fireEvent.click(screen.getByRole("tab", { name: "Cobros" }));
    const tabla = within(await screen.findByRole("table", { name: "Cobro de los tickets" }));
    expect(tabla.getAllByRole("row").map((r) => r.textContent!.replace(/\u00a0/g, " "))).toEqual(["TicketTotalCobradoPendiente", "T2026/00000160,50 €60,50 €", "T2026/00000260,50 €0,00 €60,50 €"]);
    // No tiene vencimientos que cuadrar.
    fireEvent.click(boton("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledTimes(1));
  });
});

describe("En la lista de facturas", () => {
  it("los tickets se cambian juntos y la suya no vuelve a sumar", async () => {
    respuestas["/facturas/lista"] = {
      hayMas: false, facturas: [
        facturaEnLista({ id: "t1", numeroCompleto: "T2026/000001", tipo: "Simplificada", total: 10, canjeadaEn: null }),
        facturaEnLista({ id: "t2", numeroCompleto: "T2026/000002", tipo: "Simplificada", total: 20, clienteId: null, clienteNombre: "Cliente contado" }),
        facturaEnLista({ id: "t3", numeroCompleto: "T2026/000003", tipo: "Simplificada", total: 40, canjeadaEn: "FA2026/000009" }),
        facturaEnLista({ id: "f9", numeroCompleto: "FA2026/000009", total: 40, situacion: "EnTickets", tickets: ["T2026/000003"] }),
      ],
    };
    montar(<p />, "/facturas");
    const fila = async (texto: string) => (await screen.findAllByRole("row")).find((r) => [...r.children].some((c) => c.textContent!.startsWith(texto)))!;
    await screen.findByText("T2026/000001");
    expect(await fila("FA2026/000009")).toHaveTextContent("En canje de T2026/000003");
    expect(await fila("FA2026/000009")).toHaveTextContent("En sus tickets");
    expect(await fila("T2026/000003")).toHaveTextContent("En la factura FA2026/000009");
    expect(document.querySelector("tfoot")!).toHaveTextContent("70,00 €");

    const elegir = (numero: string) => fireEvent.click(screen.getByRole("checkbox", { name: new RegExp(numero) }));
    elegir("T2026/000001");
    expect(boton("Crear factura")).toBeInTheDocument();
    elegir("T2026/000002");
    fireEvent.click(boton("Facturar seleccionados"));
    await waitFor(() => expect(mandados("/tickets/canje/prever")).toEqual([{ ticketIds: ["t2", "t1"], clienteId: "c1" }]));
    fireEvent.click(boton("Cancelar"));
    elegir("T2026/000003");
    expect(screen.queryByRole("button", { name: "Facturar seleccionados" })).toBeNull();
  });
});
