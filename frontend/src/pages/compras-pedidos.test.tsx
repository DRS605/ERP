import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { PedidosCompra } from "./PedidosCompra";
import { SolicitudesCompra } from "./SolicitudesCompra";
import { Aprovisionamiento } from "./Aprovisionamiento";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}
const PEDIDO = {
  id: "pc1", estado: "Borrador", ejercicio: 2026, numero: 1, numeroCompleto: "PC2026/000001",
  proveedorId: null, proveedorTexto: "Suministros SA", fecha: "2026-12-10", solicitudOrigenId: null,
  total: 121, recibidoCompleto: false,
  lineas: [{ id: "l1", productoId: null, descripcion: "Cajas", cantidad: 10, precioUnitario: 12.1, importe: 121, cantidadRecibida: 0, cantidadFacturada: 0, pendienteRecibir: 10 }],
};

describe("Compras: pedidos, solicitudes, aprovisionamiento", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); });

  it("Pedidos de compra lista y confirma un pedido borrador", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/compras/pedidos" ? [PEDIDO] : []));
    post.mockResolvedValue({ ...PEDIDO, estado: "Confirmado" });
    montar(PedidosCompra);
    expect(await screen.findByText("PC2026/000001")).toBeInTheDocument();
    fireEvent.click(screen.getByText("PC2026/000001"));
    fireEvent.click(await screen.findByText("Confirmar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/pc1/confirmar"));
  });

  it("un pedido con todo lo recibido ya facturado no ofrece Facturar; uno facturado con mercancía pendiente sí admite recibir", async () => {
    const recibidoYFacturado = {
      ...PEDIDO, id: "pc2", numeroCompleto: "PC2026/000002", estado: "Recibido", hayQueFacturar: false, gastoIds: ["g1"],
      lineas: [{ ...PEDIDO.lineas[0], cantidadRecibida: 4, cantidadFacturada: 4, pendienteRecibir: 6 }],
    };
    const facturadoSinLlegar = {
      ...PEDIDO, id: "pc3", numeroCompleto: "PC2026/000003", estado: "Facturado", hayQueFacturar: false, gastoIds: ["g2"],
      lineas: [{ ...PEDIDO.lineas[0], cantidadRecibida: 0, cantidadFacturada: 10, pendienteRecibir: 10 }],
    };
    get.mockImplementation((r: string) => Promise.resolve(r === "/compras/pedidos" ? [recibidoYFacturado, facturadoSinLlegar] : []));
    montar(PedidosCompra);
    fireEvent.click(await screen.findByText("PC2026/000002"));
    expect(await screen.findByText("Recibir")).toBeInTheDocument();
    expect(screen.queryByText(/^Facturar/)).not.toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Cerrar"));
    fireEvent.click(await screen.findByText("PC2026/000003"));
    expect(await screen.findByText("Recibir")).toBeInTheDocument();
    expect(screen.queryByText(/^Facturar/)).not.toBeInTheDocument();
  });

  it("Pedidos de compra crea un pedido nuevo con una línea", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/compras/pedidos" ? [] : []));
    post.mockResolvedValue(PEDIDO);
    montar(PedidosCompra);
    await screen.findByText("No hay pedidos de compra.");
    fireEvent.click(screen.getByText("Nuevo pedido"));
    fireEvent.change(await screen.findByLabelText("Artículo / descripción"), { target: { value: "Cajas" } });
    fireEvent.change(screen.getByLabelText("Cantidad línea 1"), { target: { value: "10" } });
    fireEvent.change(screen.getByLabelText("Precio línea 1"), { target: { value: "12.1" } });
    fireEvent.click(screen.getByText("Crear pedido"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos", expect.objectContaining({ lineas: [expect.objectContaining({ descripcion: "Cajas", cantidad: 10, precioUnitario: 12.1 })] })));
  });

  it("Solicitudes de compra crea una solicitud", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/compras/solicitudes" ? [] : []));
    post.mockResolvedValue({ id: "s1" });
    montar(SolicitudesCompra);
    await screen.findByText("No hay solicitudes de compra.");
    fireEvent.click(screen.getByText("Nueva solicitud"));
    fireEvent.change(await screen.findByLabelText("Descripción"), { target: { value: "Material oficina" } });
    fireEvent.click(screen.getByText("Crear"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/solicitudes", expect.objectContaining({ lineas: [expect.objectContaining({ descripcion: "Material oficina" })] })));
  });

  it("Aprovisionamiento lista necesidades y genera pedidos", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/compras/necesidades-venta"
      ? [{ productoId: "p1", descripcion: "Tornillo", demandaVenta: 100, fisico: 20, pendienteRecibir: 0, aComprar: 80, proveedorHabitualId: "prov1", proveedorNombre: "Ferretería SA", precioCompra: 0.5 }]
      : []));
    post.mockResolvedValue({ pedidos: [{ id: "pc9", numeroCompleto: "PC2026/000009" }], sinProveedor: [] });
    montar(Aprovisionamiento);
    expect(await screen.findByText("Tornillo")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Generar pedidos"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/necesidades-venta/generar", expect.objectContaining({ productoIds: ["p1"] })));
  });
});
