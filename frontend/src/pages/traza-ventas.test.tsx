// V1b5 en React: la cadena de documentos de una venta, el número de pedido del cliente y lo que de ello lleva la factura.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { TrazaDocumento } from "../components/TrazaDocumento";
import { pasosDeTraza, type DocumentoDeTraza, type TipoDocumentoVenta } from "../lib/trazaVenta";
import { Facturas } from "./Facturas";
import { PedidosVenta } from "./PedidosVenta";

const doc = (tipo: TipoDocumentoVenta, id: string, estado: string, origenes: string[] = [], mas: Partial<DocumentoDeTraza> = {}): DocumentoDeTraza =>
  ({ tipo, id, numero: id.toUpperCase(), fecha: "2026-12-04", estado, base: 100, referencia: null, origenes, ...mas });
const TRAZA = [
  doc("Presupuesto", "q1", "EnPedido"), doc("Pedido", "p1", "ServidoParcial", ["q1"], { referencia: "PO-77" }), doc("Pedido", "p2", "Servido"),
  doc("Albaran", "a1", "Facturado", ["p1", "p2"]), doc("CartaPorte", "c1", "Emitida", ["a1"], { base: null }),
  doc("Factura", "f1", "Anulada", ["a1"]), doc("Factura", "f2", "Rectificada", ["a1"]), doc("Rectificativa", "r1", "Emitida", ["f2"], { base: -20 }),
];

let respuestas: Record<string, unknown> = {};
function montar(elemento: React.JSX.Element, ruta = "/") {
  const router = createMemoryRouter([{ path: "/", element: elemento }, { path: "/facturas/:id?", element: <Facturas /> }, { path: "/pedidos-venta/:id?", element: <PedidosVenta /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}

beforeEach(() => {
  [get, post, put, archivo].forEach((f) => f.mockReset());
  permisos.sin = "";
  respuestas = { "/ventas/traza": TRAZA };
  get.mockImplementation((r: string) => Promise.resolve(respuestas[r.split("?")[0]] ?? []));
});

describe("Documentos relacionados", () => {
  it("van por pasos, y de dónde sale cada uno se dice solo cuando hay varios de los que podría salir", () => {
    const de = Object.fromEntries(pasosDeTraza(TRAZA).flatMap((p) => p.documentos.map((d) => [d.id, d.de])));
    expect(pasosDeTraza(TRAZA).map((p) => p.tipo)).toEqual(["Presupuesto", "Pedido", "Albaran", "CartaPorte", "Factura", "Rectificativa"]);
    expect(de).toEqual({ q1: [], p1: [], p2: [], a1: ["P1", "P2"], c1: [], f1: [], f2: [], r1: ["F2"] });
  });

  it("se ve la cadena entera, con un enlace a cada documento menos al que se está mirando", async () => {
    const router = montar(<TrazaDocumento tipo="Albaran" id="a1" />);
    const seccion = await screen.findByRole("region", { name: "Documentos relacionados" });
    await within(seccion).findByText("Presupuesto");
    expect(get).toHaveBeenCalledWith("/ventas/traza?tipo=Albaran&id=a1");
    ["Pedidos", "En pedido", "Servido en parte", "Albarán", "Carta de porte", "Facturas", "Rectificativa", "Su ref. PO-77", "De P1, P2", "De F2"].forEach((t) => expect(within(seccion).getByText(t)).toBeInTheDocument());
    // El albarán que se mira va marcado y sin enlace; la factura anulada, tachada pero a mano.
    expect(within(seccion).getByText("A1").closest("[aria-current]")).not.toBeNull();
    expect(within(seccion).queryByRole("button", { name: "A1" })).toBeNull();
    expect(within(seccion).getByRole("button", { name: "F1" }).querySelector("s")).not.toBeNull();
    fireEvent.click(within(seccion).getByRole("button", { name: "C1" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/cartas-porte/c1"));
  });

  it("con muchos enseña los primeros y siempre el que se mira", async () => {
    respuestas["/ventas/traza"] = [doc("Pedido", "p1", "Servido"), ...Array.from({ length: 12 }, (_, i) => doc("Albaran", `a${i + 1}`, "Facturado", ["p1"]))];
    montar(<TrazaDocumento tipo="Albaran" id="a8" />);
    expect(await screen.findByText("A8")).toBeInTheDocument();
    expect(screen.queryByText("A9")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Ver los 12" }));
    expect(screen.getByText("A12")).toBeInTheDocument();
  });

  it("si está solo lo dice, y si no se puede leer también", async () => {
    respuestas["/ventas/traza"] = [doc("Factura", "f1", "Emitida")];
    montar(<TrazaDocumento tipo="Factura" id="f1" />);
    expect(await screen.findByText(/Todavía no sale de ningún otro documento/)).toBeInTheDocument();
    get.mockRejectedValue(new Error("Sin conexión."));
    montar(<TrazaDocumento tipo="Factura" id="f2" />);
    expect(await screen.findByRole("alert")).toHaveTextContent("Sin conexión.");
  });
});

describe("El número de pedido del cliente", () => {
  const PEDIDO = { id: "p1", numeroCompleto: "PV2026/000001", estado: "Confirmado", clienteId: "c1", clienteNombre: "ACME SL", fecha: "2026-12-02", total: 121, referencia: "PO-77", servidoCompleto: false, hayQueFacturar: false, facturaIds: [], lineas: [] };

  it("se ve en la lista, se cambia en el pedido y, si el servidor no lo admite, vuelve el que había", async () => {
    Object.assign(respuestas, { "/pedidos-venta": [PEDIDO], "/pedidos-venta/p1": PEDIDO });
    put.mockImplementation((_: string, c: { referencia: string | null }) => Promise.resolve({ ...PEDIDO, referencia: c.referencia }));
    montar(<p />, "/pedidos-venta");
    expect(await screen.findByText("PO-77")).toBeInTheDocument();
    fireEvent.click(screen.getByText("PV2026/000001"));
    const campo = await screen.findByLabelText("Su número de pedido");
    expect(campo).toHaveValue("PO-77");
    fireEvent.blur(campo);
    expect(put).not.toHaveBeenCalled();
    fireEvent.change(campo, { target: { value: " PO-78 " } });
    fireEvent.blur(campo);
    await waitFor(() => expect(put).toHaveBeenCalledWith("/pedidos-venta/p1/referencia", { referencia: "PO-78" }));
    expect(await screen.findByText("Su pedido es el PO-78.")).toBeInTheDocument();
    put.mockRejectedValue(new Error("El pedido ya está facturado."));
    fireEvent.change(campo, { target: { value: "otro" } });
    fireEvent.blur(campo);
    expect(await screen.findByText("El pedido ya está facturado.")).toBeInTheDocument();
    expect(campo).toHaveValue("PO-78");
  });

  it("quien no puede cambiarlo lo ve escrito", async () => {
    permisos.sin = "factura.emitir";
    Object.assign(respuestas, { "/pedidos-venta": [PEDIDO], "/pedidos-venta/p1": PEDIDO });
    montar(<p />, "/pedidos-venta");
    fireEvent.click(await screen.findByText("PV2026/000001"));
    expect(await screen.findByText("Su pedido PO-77")).toBeInTheDocument();
    expect(screen.queryByLabelText("Su número de pedido")).toBeNull();
  });
});

describe("La factura dice qué se pidió y con qué se entregó", () => {
  const base = { clienteNombre: "ACME SL", clienteNif: "B1", fechaEmision: "2026-12-10", estado: "Emitida", total: 242, baseImponible: 200, cuotaIva: 42, retencionIrpf: 0, tipo: "Ordinaria" };
  const linea = (descripcion: string, mas: object) => ({ descripcion, cantidad: 1, precioUnitario: 50, porcentajeDescuento: 0, base: 50, codigoIva: "IVA21", porcentajeIva: 21, cuotaIva: 10.5, ...mas });
  const deUno = { albaranId: "a1", albaranNumero: "ALB/1", albaranFecha: "2026-12-04", pedidoId: "p1", pedidoNumero: "PV/1", suReferencia: "PO-77" };
  const FACTURA = { ...base, id: "f1", numeroCompleto: "FA2026/000001", referencia: "PO-77", lineas: [linea("Zumo", deUno), linea("Agua", deUno), linea("Papel", { pedidoId: "p2", pedidoNumero: "PV/2" }), linea("Portes", {})] };

  it("en la lista, con sus pedidos y albaranes; sin ellos, esas columnas no salen", async () => {
    respuestas["/facturas"] = [{ ...base, id: "f1", numeroCompleto: "FA2026/000001", referencia: "PO-77", pedidos: ["PV/1", "PV/2"], albaranes: ["ALB/1"] }];
    montar(<p />, "/facturas");
    const fila = (await screen.findByText("FA2026/000001")).closest("tr")!;
    expect(fila).toHaveTextContent("PV/1");
    expect(fila).toHaveTextContent("Su ref. PO-77");
    expect(fila).toHaveTextContent("ALB/1");
  });

  it("la que entrega sin albarán tiene su carta de porte; la que lo factura, no", async () => {
    const linea = { descripcion: "Naranja", cantidad: 1, precioUnitario: 1, porcentajeDescuento: 0, codigoIva: "IVA21", porcentajeIva: 21, base: 1 };
    const factura = (lineas: object[]) => ({ id: "f7", numeroCompleto: "FV2026/00012", clienteNombre: "Bar Sol", clienteNif: null, fechaEmision: "2026-12-21", fechaOperacion: "2026-12-21", estado: "Emitida", tipo: "Ordinaria", total: 1.21, baseImponible: 1, cuotaIva: 0.21, retencionIrpf: 0, porcentajeIrpf: 0, recargoTotal: 0, lineas });
    respuestas["/facturas/f7"] = factura([{ ...linea, productoId: "p1" }]);
    const router = montar(<p />, "/facturas/f7");
    fireEvent.click(await screen.findByRole("button", { name: "Carta de porte" }));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/cartas-porte/nuevo?factura=f7"));

    respuestas["/facturas/f7"] = factura([{ ...linea, productoId: "p1", albaranId: "a1", albaranNumero: "A1" }, { ...linea, productoId: null, descripcion: "Portes" }]);
    montar(<p />, "/facturas/f7");
    await screen.findByRole("dialog", { name: "Factura FV2026/00012" });
    expect(screen.queryByRole("button", { name: "Carta de porte" })).toBeNull();
  });

  it("en el detalle, cada grupo de líneas con su albarán, su pedido y la referencia; se imprime y se baja la electrónica con la sesión", async () => {
    Object.assign(respuestas, { "/facturas": [{ ...base, id: "f1", numeroCompleto: "FA2026/000001" }], "/facturas/f1": FACTURA, "/ventas/traza": [] });
    archivo.mockRejectedValue(new Error("FA2026/000001 se hizo sin el NIF."));
    const router = montar(<p />, "/facturas/f1");
    const enlace = await screen.findByRole("button", { name: "ALB/1" });
    expect(screen.getAllByRole("button", { name: "ALB/1" })).toHaveLength(1);
    expect(enlace.parentElement).toHaveTextContent("Albarán ALB/1 del 04/12/2026 · Pedido PV/1 · Su ref. PO-77");
    expect(screen.getByRole("button", { name: "PV/2" }).parentElement).toHaveTextContent(/^Pedido PV\/2$/);
    fireEvent.click(screen.getByRole("button", { name: "Imprimir" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/facturas/f1/pdf"));
    fireEvent.click(screen.getByRole("button", { name: "Factura electrónica" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/facturas/f1/facturae.xml"));
    expect((await screen.findAllByText("FA2026/000001 se hizo sin el NIF.")).length).toBeGreaterThan(0);
    fireEvent.click(enlace);
    await waitFor(() => expect(router.state.location.pathname).toBe("/albaranes/a1"));
  });
});
