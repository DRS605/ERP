import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true } }));

import { PedidosCompra } from "./PedidosCompra";
import { SolicitudesCompra } from "./SolicitudesCompra";
import { Reposicion } from "./Reposicion";
import { reposicion } from "../lib/reposicion.fixture";

function montar(C: () => React.JSX.Element) {
  return render(<MemoryRouter><ProveedorToast><C /></ProveedorToast></MemoryRouter>);
}
const PEDIDO = {
  id: "pc1", estado: "Borrador", ejercicio: 2026, numero: 1, numeroCompleto: "PC2026/000001",
  proveedorId: null, proveedorTexto: "Suministros SA", fecha: "2026-12-10", solicitudOrigenId: null,
  total: 121, recibidoCompleto: false,
  lineas: [{ id: "l1", productoId: null, descripcion: "Cajas", cantidad: 10, precioUnitario: 12.1, importe: 121, cantidadRecibida: 0, cantidadFacturada: 0, pendienteRecibir: 10 }],
};

describe("Compras: pedidos, solicitudes, reposición", () => {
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
    fireEvent.change(await screen.findByLabelText("Descripción línea 1"), { target: { value: "Cajas" } });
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

  const PAPEL = {
    id: "p1", referencia: "PAP", nombre: "Papel A4", precioCompra: 4, seCompra: true, unidad: "paquete", unidadCompra: "caja", factorCompra: 5, unidades: [{ unidad: "caja", factor: 5 }],
  };
  const TARIFA = {
    referencia: "PA-80", unidad: "caja", factor: 5, precio: 18, descuento: 10, descuento2: 5, precioNeto: 15.39, origen: "Proveedor", divisa: null, faltaCambio: false, precioDesde: "2026-01-01",
    tramoDesde: 0, unidadPedido: "caja", cantidadMinima: 10, multiplo: 5, plazoEntregaDias: 4,
  };

  it("la línea toma lo del proveedor, avisa de lo que sirve y deja de proponer cuando se escribe otro precio", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/productos" ? [PAPEL] : r === "/proveedores" ? [{ id: "prov1", nombre: "Papelera SL" }] : r.startsWith("/compras/precio?") ? TARIFA : []));
    post.mockResolvedValue(PEDIDO);
    montar(PedidosCompra);
    fireEvent.click(await screen.findByText("Nuevo pedido"));
    fireEvent.change(await screen.findByLabelText("Proveedor"), { target: { value: "prov1" } });
    fireEvent.change(screen.getByLabelText("Artículo línea 1"), { target: { value: "p1" } });
    // Mientras llega lo suyo, lo de la ficha: 4 € el paquete son 20 € la caja.
    expect(screen.getByLabelText("Precio línea 1")).toHaveValue(20);
    await waitFor(() => expect(screen.getByLabelText("Precio línea 1")).toHaveValue(18));
    expect(screen.getByLabelText("Descuento línea 1")).toHaveValue("10+5");
    expect(screen.getByLabelText("Referencia del proveedor línea 1")).toHaveValue("PA-80");
    expect(screen.getByText(/Sirve un mínimo de 10 cajas, de 5 en 5/)).toBeInTheDocument();
    fireEvent.click(screen.getByText("Pedir 10 cajas"));
    expect(screen.getByLabelText("Cantidad línea 1")).toHaveValue(10);
    expect(screen.getByLabelText("Total del pedido")).toHaveTextContent("153,90");

    fireEvent.change(screen.getByLabelText("Precio línea 1"), { target: { value: "17" } });
    expect(screen.getByText(/Su precio es 18,00 € −10\+5 %/)).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Descuento línea 1"), { target: { value: "40+" } });
    fireEvent.click(screen.getByText("Crear pedido"));
    expect(await screen.findByText(/Línea 1: «40\+» no es un descuento/)).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText("Descuento línea 1"), { target: { value: "20" } });
    await waitFor(() => expect(get.mock.calls.filter(([r]) => String(r).includes("cantidad=10")).length).toBeGreaterThan(0));
    fireEvent.click(screen.getByText("Crear pedido"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos", expect.objectContaining({
      proveedorId: "prov1", lineas: [expect.objectContaining({ productoId: "p1", cantidad: 10, unidad: "caja", precioUnitario: 17, descuento: 20, descuento2: 0 })],
    })));
  });

  it("al recibir enseña los precios que cambian y se puede no guardarlos", async () => {
    const pedido = { ...PEDIDO, id: "pc4", numeroCompleto: "PC2026/000004", estado: "Confirmado", proveedorId: "prov1" };
    get.mockImplementation((r: string) => Promise.resolve(r === "/compras/pedidos" ? [pedido]
      : r === "/compras/pedidos/pc4/cambios-precio" ? { actualizar: true, cambios: [{ lineaId: "l1", productoId: "p1", articulo: "Cajas", unidad: "caja", anterior: 10, nuevo: 12.1 }] } : []));
    post.mockResolvedValue({});
    montar(PedidosCompra);
    fireEvent.click(await screen.findByText("PC2026/000004"));
    fireEvent.click(await screen.findByText("Recibir"));
    expect(await screen.findByText("Un precio ha cambiado")).toBeInTheDocument();
    expect(screen.getByText("+21 %")).toBeInTheDocument();
    const guardar = screen.getByLabelText(/Guardarlos como precios del proveedor/);
    expect(guardar).toBeChecked();
    fireEvent.click(guardar);
    fireEvent.click(screen.getByText("Registrar recepción"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/pc4/recibir", expect.objectContaining({ actualizarPrecios: false, lineas: [{ lineaPedidoId: "l1", cantidad: 10, lote: null }] })));
  });

  const oferta = (proveedorId: string, nombre: string, mas: object) => ({ proveedorId, nombre, habitual: false, referencia: null, unidad: "caja", factor: 5, cantidad: 3, precio: 20, deFicha: false, plazoEntregaDias: 2, ...mas });
  const FALTA = reposicion({
    productoId: "p1", nombre: "Papel A4", unidad: "paquete", ventas: 12, previsto: -12, cantidad: 12, proveedorHabitualId: "prov1", proveedorId: "prov1", proveedorNombre: "Habitual SL",
    unidadCompra: "caja", factorCompra: 5, cantidadCompra: 3, precioUnidadCompra: 20, precioFicha: 4,
    ofertas: [oferta("prov1", "Habitual SL", { habitual: true, deFicha: true }), oferta("prov2", "Barato SL", { cantidad: 10, precio: 13.5, plazoEntregaDias: 9 })],
  });

  it("Reposición encarga lo propuesto y deja elegir otro proveedor y otra cantidad", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/compras/reposicion" ? [FALTA]
      : r === "/proveedores" ? [{ id: "prov1", nombre: "Habitual SL" }, { id: "prov2", nombre: "Barato SL", pedidoMinimo: 200 }, { id: "prov3", nombre: "Otro SL" }]
      : r.startsWith("/compras/precio?") ? { ...TARIFA, precioNeto: 13 } : []));
    post.mockResolvedValue({ pedidos: [{ id: "pc9", numeroCompleto: "PC2026/000009" }], sinProveedor: [], errores: [] });
    montar(Reposicion);
    expect(await screen.findByText("Se creará un pedido")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Crear pedido"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/reposicion/generar", { criterio: "Habitual", encargos: [{ productoId: "p1", almacenId: null, proveedorId: "prov1", cantidad: 3 }] }));

    fireEvent.change(await screen.findByLabelText("Cómo se repone Papel A4"), { target: { value: "compra:prov2" } });
    expect(screen.getByLabelText("Cantidad de Papel A4")).toHaveValue(10);
    expect(screen.getByText(/Su pedido mínimo es de 200,00/)).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Cantidad de Papel A4"), { target: { value: "20" } });
    // Otra cantidad, otro precio: 20 cajas a 13 €.
    await waitFor(() => expect(screen.getAllByText(/260,00/).length).toBeGreaterThan(0));
    fireEvent.click(screen.getByText("Crear pedido"));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/compras/reposicion/generar", { criterio: "Habitual", encargos: [{ productoId: "p1", almacenId: null, proveedorId: "prov2", cantidad: 20 }] }));
  });

  it("Reposición dice por qué no se puede pedir al habitual y qué pedidos no se han creado", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/compras/reposicion" ? [{ ...FALTA, proveedorId: null, proveedorNombre: null, ofertas: [], aviso: "Habitual SL está bloqueado para pedidos: calidad." }]
      : r === "/proveedores" ? [{ id: "prov3", nombre: "Otro SL" }] : []));
    post.mockResolvedValue({ pedidos: [], sinProveedor: [], errores: ["Otro SL está de baja."] });
    montar(Reposicion);
    expect(await screen.findByText(/está bloqueado para pedidos: calidad/)).toBeInTheDocument();
    expect(screen.getByText("Crear pedido")).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Cómo se repone Papel A4"), { target: { value: "compra:prov3" } });
    fireEvent.click(screen.getByText("Crear pedido"));
    expect(await screen.findByText("Otro SL está de baja.")).toBeInTheDocument();
  });
});
