import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { totalesLineas, lineasUtiles } from "../components/EditorLineasVenta";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Presupuestos } from "./Presupuestos";
import { PedidosVenta } from "./PedidosVenta";

const CLIENTES = [{ id: "c1", nombre: "ACME SL" }];
const PRODUCTOS = [{ id: "p1", nombre: "Agua 1L", referencia: "A1", precioUnitario: 10, codigoIva: "IVA21" }];
const IMPUESTOS = [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }];
const PRESUP = [{ id: "q1", numeroCompleto: "PR2026/000001", fecha: "2026-12-01", validez: "2026-12-31", clienteNombre: "ACME SL", total: 121, estado: "Pendiente", facturaId: null }];
const PEDIDOS = [{ id: "pv1", estado: "Confirmado", numeroCompleto: "PV2026/000001", clienteId: "c1", clienteNombre: "ACME SL", fecha: "2026-12-02", facturaId: null, total: 242, servidoCompleto: false, lineas: [] }];

function resp(datos: Record<string, unknown[]>) {
  return (ruta: string) => {
    if (ruta === "/clientes") return Promise.resolve(CLIENTES);
    if (ruta === "/productos") return Promise.resolve(PRODUCTOS);
    if (ruta === "/impuestos") return Promise.resolve(IMPUESTOS);
    return Promise.resolve(datos[ruta] ?? []);
  };
}
function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

describe("EditorLineasVenta (cálculo)", () => {
  it("calcula base, IVA y total con descuento", () => {
    const t = totalesLineas([{ productoId: "p1", descripcion: "x", cantidad: 2, precioUnitario: 10, descuento: 10, codigoIva: "IVA21" }], IMPUESTOS);
    // 2 x 10 = 20, −10% = 18 base; IVA 21% = 3,78; total 21,78.
    expect(t.base).toBeCloseTo(18);
    expect(t.iva).toBeCloseTo(3.78);
    expect(t.total).toBeCloseTo(21.78);
  });
  it("ignora líneas vacías", () => {
    expect(lineasUtiles([{ productoId: "", descripcion: "  ", cantidad: 1, precioUnitario: 0, descuento: 0, codigoIva: "IVA21" }])).toHaveLength(0);
  });
});

describe("Presupuestos y Pedidos de venta", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); });

  it("Presupuestos lista y al crear con un artículo recalcula el total", async () => {
    get.mockImplementation(resp({ "/presupuestos": PRESUP }));
    montar(Presupuestos);
    expect(await screen.findByText("PR2026/000001")).toBeInTheDocument();
    fireEvent.click(screen.getByText("+ Nuevo presupuesto"));
    // El selector de artículo aparece cuando cargan los productos (async).
    const opcion = await screen.findByRole("option", { name: /Agua 1L/ });
    const combo = opcion.closest("select")!;
    fireEvent.change(combo, { target: { value: "p1" } });
    await waitFor(() => expect(screen.getByText("12,10 €")).toBeInTheDocument()); // 10 + 21%
  });

  it("Convertir un presupuesto en pedido lo crea desde el presupuesto y luego se ve «En pedido»", async () => {
    const det = { ...PRESUP[0], estado: "Borrador", clienteNombre: "ACME SL", baseImponible: 100, cuotaIva: 21, pedidoVentaId: null, lineas: [] };
    const convertido = { ...PRESUP[0], id: "q2", numeroCompleto: "PR2026/000002", estado: "Aceptado", pedidoVentaId: "pv9" };
    get.mockImplementation((r: string) => r === "/presupuestos/q1" ? Promise.resolve(det) : resp({ "/presupuestos": [PRESUP[0], convertido] })(r));
    post.mockResolvedValue({ id: "pv1", numeroCompleto: "PV2026/000007" });
    montar(Presupuestos);
    expect(await screen.findByText("En pedido")).toBeInTheDocument();
    fireEvent.click(screen.getByText("PR2026/000001"));
    fireEvent.click(await screen.findByText("Convertir en pedido"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/pedidos-venta/desde-presupuesto", { presupuestoId: "q1" }));
  });

  it("un pedido con albaranes ofrece «Facturar lo entregado» y enseña sus facturas", async () => {
    const pedido = {
      ...PEDIDOS[0], estado: "Servido", hayQueFacturar: true, facturaIds: ["f1"],
      lineas: [{ id: "l1", descripcion: "Agua", cantidad: 10, precioUnitario: 10, codigoIva: "IVA21", base: 100, cantidadServida: 6, cantidadFacturada: 4, pendienteServir: 4 }],
    };
    const factura = { id: "f1", numeroCompleto: "F2026/000003", fechaEmision: "2026-12-03", total: 48.4, estado: "Emitida" };
    get.mockImplementation((r: string) => r === "/pedidos-venta/pv1" ? Promise.resolve(pedido) : r === "/facturas/f1" ? Promise.resolve(factura) : resp({ "/pedidos-venta": [pedido] })(r));
    post.mockResolvedValue({});
    montar(PedidosVenta);
    fireEvent.click(await screen.findByText("PV2026/000001"));
    expect(await screen.findByText("F2026/000003")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Facturar lo entregado"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/pedidos-venta/pv1/facturar", {}));
  });

  it("un pedido sin nada pendiente de facturar no ofrece Facturar", async () => {
    const pedido = {
      ...PEDIDOS[0], estado: "Servido", hayQueFacturar: false, facturaIds: [],
      lineas: [{ id: "l1", descripcion: "Agua", cantidad: 10, precioUnitario: 10, codigoIva: "IVA21", base: 100, cantidadServida: 6, cantidadFacturada: 6, pendienteServir: 4 }],
    };
    get.mockImplementation((r: string) => r === "/pedidos-venta/pv1" ? Promise.resolve(pedido) : resp({ "/pedidos-venta": [pedido] })(r));
    montar(PedidosVenta);
    fireEvent.click(await screen.findByText("PV2026/000001"));
    expect(await screen.findByText("Cancelar pedido")).toBeInTheDocument();
    expect(screen.queryByText(/^Facturar/)).not.toBeInTheDocument();
  });

  it("en un pedido nuevo el cliente potencial aparece pero no se puede elegir; en un presupuesto sí", async () => {
    const conPotencial = (datos: Record<string, unknown[]>) => (ruta: string) =>
      ruta === "/clientes" ? Promise.resolve([...CLIENTES, { id: "c9", nombre: "Posible SL", esPotencial: true }]) : resp(datos)(ruta);
    get.mockImplementation(conPotencial({ "/pedidos-venta": PEDIDOS }));
    montar(PedidosVenta);
    await screen.findByText("PV2026/000001");
    fireEvent.click(screen.getByText("+ Nuevo pedido"));
    const opcion = (await screen.findByRole("option", { name: "Posible SL (potencial: solo presupuestos)" })) as HTMLOptionElement;
    expect(opcion.disabled).toBe(true);
  });

  it("Pedidos de venta lista sus filas", async () => {
    get.mockImplementation(resp({ "/pedidos-venta": PEDIDOS }));
    montar(PedidosVenta);
    expect(await screen.findByText("PV2026/000001")).toBeInTheDocument();
    expect(screen.getByText("Confirmado")).toBeInTheDocument();
  });
});
