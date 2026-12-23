import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { totalesLineas, lineasUtiles, codigoIvaEfectivo } from "../components/EditorLineasVenta";
import { ivaDelRegimen } from "../lib/regimenIva";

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
  it("redondea línea a línea, como el servidor al guardar", () => {
    const linea = { productoId: "", descripcion: "x", cantidad: 1, precioUnitario: 0.16, descuento: 4, codigoIva: "IVA21" };
    // 0,1536 son 0,15 de base y 0,03 de IVA cada una: 0,18, no 0,19.
    expect(totalesLineas([linea], IMPUESTOS)).toMatchObject({ base: 0.15, iva: 0.03, total: 0.18 });
    expect(totalesLineas([linea, linea, linea], IMPUESTOS)).toMatchObject({ base: 0.45, iva: 0.09, total: 0.54 });
    // 1,005 no es exacto en binario: aun así, la mitad va hacia arriba.
    expect(totalesLineas([{ ...linea, precioUnitario: 1.005, descuento: 0, cantidad: 1 }], IMPUESTOS).base).toBe(1.01);
  });
  it("con régimen especial las líneas sujetas van con el IVA del régimen y las exentas se quedan", () => {
    const impuestos = [...IMPUESTOS, { codigo: "IVA0", nombre: "Exento", porcentaje: 0 }];
    const intra = { codigo: "INTRA", nombre: "Entrega intracomunitaria exenta", porcentaje: 0 };
    expect(codigoIvaEfectivo("IVA21", impuestos, intra)).toBe("INTRA");
    expect(codigoIvaEfectivo("IVA0", impuestos, intra)).toBe("IVA0");
    expect(codigoIvaEfectivo("IVA21", impuestos, null)).toBe("IVA21");
    const t = totalesLineas([{ productoId: "", descripcion: "x", cantidad: 1, precioUnitario: 100, descuento: 0, codigoIva: "IVA21" }], impuestos, intra);
    expect(t.iva).toBe(0);
    expect(t.total).toBe(100);
  });
  it("el IVA del régimen es el estándar de su clase si está activo; si no, el primero activo", () => {
    const tipos = [
      { codigo: "EXP2", nombre: "Exportación 2", porcentaje: 0, clase: "Exportacion", activo: true, repercute: false },
      { codigo: "EXPORT", nombre: "Exportación exenta", porcentaje: 0, clase: "Exportacion", activo: true, repercute: false },
      { codigo: "ISP", nombre: "ISP", porcentaje: 0, clase: "InversionSujetoPasivo", activo: false, repercute: false },
    ];
    expect(ivaDelRegimen("Exportacion", tipos)?.codigo).toBe("EXPORT");
    expect(ivaDelRegimen("Exportacion", tipos.map((t) => (t.codigo === "EXPORT" ? { ...t, activo: false } : t)))?.codigo).toBe("EXP2");
    expect(ivaDelRegimen("InversionSujetoPasivo", tipos)).toBeNull();
    expect(ivaDelRegimen("General", tipos)).toBeNull();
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
    const traza = [
      { tipo: "Pedido", id: "pv1", numero: "PV2026/000001", fecha: "2026-12-02", estado: "Servido", base: 100, referencia: null, origenes: [] },
      { tipo: "Albaran", id: "a1", numero: "ALB2026/000008", fecha: "2026-12-02", estado: "FacturadoParcial", base: 60, referencia: null, origenes: ["pv1"] },
      { tipo: "Factura", id: "f1", numero: "F2026/000003", fecha: "2026-12-03", estado: "Emitida", base: 40, referencia: null, origenes: ["a1"] },
    ];
    get.mockImplementation((r: string) => r === "/pedidos-venta/pv1" ? Promise.resolve(pedido) : r === "/ventas/traza?tipo=Pedido&id=pv1" ? Promise.resolve(traza) : resp({ "/pedidos-venta": [pedido] })(r));
    post.mockResolvedValue({});
    montar(PedidosVenta);
    fireEvent.click(await screen.findByText("PV2026/000001"));
    expect(await screen.findByText("F2026/000003")).toBeInTheDocument();
    expect((await screen.findByText("ALB2026/000008")).closest("li")).toHaveTextContent("Facturado en parte");
    fireEvent.click(screen.getByText("Facturar lo entregado"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/pedidos-venta/pv1/facturar", {}, undefined));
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

  it("un pedido para un cliente intracomunitario muestra y envía el IVA del régimen", async () => {
    const TIPOS_IVA = [
      { codigo: "IVA21", nombre: "IVA general (21%)", porcentaje: 21, clase: "Ordinario", activo: true, repercute: true },
      { codigo: "INTRA", nombre: "Entrega intracomunitaria exenta", porcentaje: 0, clase: "Intracomunitario", activo: true, repercute: false },
    ];
    get.mockImplementation((ruta: string) => {
      if (ruta === "/clientes") return Promise.resolve([...CLIENTES, { id: "c7", nombre: "Vendite SRL", regimenIva: "Intracomunitario" }]);
      if (ruta === "/tipos-iva") return Promise.resolve(TIPOS_IVA);
      return resp({ "/pedidos-venta": PEDIDOS })(ruta);
    });
    post.mockResolvedValue({});
    montar(PedidosVenta);
    await screen.findByText("PV2026/000001");
    fireEvent.click(screen.getByText("+ Nuevo pedido"));
    await screen.findByRole("option", { name: "Vendite SRL" });
    fireEvent.change(screen.getByLabelText("Cliente"), { target: { value: "c7" } });
    const opcion = await screen.findByRole("option", { name: /Agua 1L/ });
    fireEvent.change(opcion.closest("select")!, { target: { value: "p1" } });

    expect(await screen.findByRole("note")).toHaveTextContent("IVA según el régimen del cliente: Entrega intracomunitaria exenta (INTRA, 0 %).");
    const ivaLinea = screen.getByLabelText("IVA de la línea 1") as HTMLSelectElement;
    expect(ivaLinea.disabled).toBe(true);
    expect(ivaLinea.value).toBe("INTRA");
    expect(screen.getAllByText("10,00 €").length).toBeGreaterThan(0); // total sin IVA

    fireEvent.click(screen.getByText("Crear pedido"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/pedidos-venta", expect.objectContaining({
      clienteId: "c7", lineas: [expect.objectContaining({ productoId: "p1", codigoIva: "INTRA" })],
    })));
  });

  it("Pedidos de venta lista sus filas", async () => {
    get.mockImplementation(resp({ "/pedidos-venta": PEDIDOS }));
    montar(PedidosVenta);
    expect(await screen.findByText("PV2026/000001")).toBeInTheDocument();
    expect(screen.getByText("Confirmado")).toBeInTheDocument();
  });
});
