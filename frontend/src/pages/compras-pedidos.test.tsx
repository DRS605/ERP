import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, MemoryRouter, RouterProvider, useLocation } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true } }));

import { Aprobaciones } from "./Aprobaciones";
import { SolicitudesCompra } from "./SolicitudesCompra";
import { Reposicion } from "./Reposicion";
import { reposicion } from "../lib/reposicion.fixture";

function montar(C: () => React.JSX.Element) {
  return render(<MemoryRouter><ProveedorToast><C /></ProveedorToast></MemoryRouter>);
}
describe("Compras: solicitudes y reposición", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); });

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

  const Donde = () => { const l = useLocation(); return <p>{l.pathname + l.search}</p>; };
  const enRutas = (ruta: string, element: React.JSX.Element) =>
    render(<ProveedorToast><RouterProvider router={createMemoryRouter([{ path: ruta, element }, { path: "*", element: <Donde /> }], { initialEntries: [ruta] })} /></ProveedorToast>);

  it("de una solicitud aprobada se crea el pedido; la que no se puede aprobar no se da por aprobada", async () => {
    const s = (id: string, estado: string, notas: string) => ({ id, estado, creadoEn: "2026-12-01T10:00:00Z", proveedorSugerido: null, notas, lineas: [{ id: "x", descripcion: "Taladro", cantidad: 2 }] });
    get.mockImplementation((r: string) => Promise.resolve(r === "/compras/solicitudes" ? [s("s1", "Aprobada", "Taller"), s("s2", "Borrador", "Oficina")] : []));
    post.mockRejectedValue(new Error("Permiso insuficiente."));
    enRutas("/solicitudes-compra", <SolicitudesCompra />);
    fireEvent.click(await screen.findByText("Oficina"));
    fireEvent.click(screen.getByText("Aprobar"));
    expect(await screen.findByText("Permiso insuficiente.")).toBeInTheDocument();
    expect(screen.queryByText("Solicitud aprobada.")).not.toBeInTheDocument();
    fireEvent.click(await screen.findByText("Taller"));
    fireEvent.click(screen.getByText("Crear pedido"));
    expect(await screen.findByText("/pedidos-compra/nuevo?solicitud=s1")).toBeInTheDocument();
  });

  it("las aprobaciones nombran cada documento, llevan al pedido de compra y no dan por hecho lo que falla", async () => {
    const s = (id: string, tipoDocumento: string, estado: string, referencia: string) =>
      ({ id, tipoDocumento, documentoId: `d-${id}`, referencia, importe: 900, solicitanteUsuarioId: "u", estado, aprobadorUsuarioId: null, motivo: null, creadoEn: "2026-12-01T10:00:00Z", resueltaEn: null });
    get.mockImplementation((r: string) => Promise.resolve(r === "/aprobaciones/reglas" ? [{ id: "r1", tipoDocumento: "Pedido", umbralImporte: 500, activa: true }]
      : r === "/aprobaciones/solicitudes?estado=Pendiente" ? [s("1", "Pedido", "Pendiente", "Pedido PC2026/00004")] : r === "/aprobaciones/solicitudes?estado=Anulada" ? [s("2", "Factura", "Anulada", "Factura a ACME")] : []));
    post.mockRejectedValue(new Error("La solicitud ya está resuelta."));
    enRutas("/aprobaciones", <Aprobaciones />);
    const fila = (await screen.findByText("Pedido PC2026/00004")).closest("tr")!;
    expect(fila).toHaveTextContent("Pedido de compra");
    fireEvent.click(within(fila).getByText("Aprobar"));
    expect(await screen.findByText("La solicitud ya está resuelta.")).toBeInTheDocument();
    expect(screen.queryByText("Solicitud aprobada.")).not.toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Estado"), { target: { value: "Anulada" } });
    expect((await screen.findByText("Factura a ACME")).closest("tr")).toHaveTextContent("Factura de venta");
    // Una regla ya puesta se abre con su documento.
    fireEvent.click(screen.getByText("Pedido de compra"));
    expect(screen.getByLabelText("Tipo de documento")).toHaveValue("Pedido");
    fireEvent.click(screen.getByText("Cancelar"));
    fireEvent.change(screen.getByLabelText("Estado"), { target: { value: "Pendiente" } });
    fireEvent.click(await screen.findByText("Pedido PC2026/00004"));
    expect(await screen.findByText("/pedidos-compra/d-1")).toBeInTheDocument();
  });

  const TARIFA = {
    referencia: "PA-80", unidad: "caja", factor: 5, precio: 18, descuento: 10, descuento2: 5, precioNeto: 15.39, origen: "Proveedor", divisa: null, faltaCambio: false, precioDesde: "2026-01-01",
    tramoDesde: 0, unidadPedido: "caja", cantidadMinima: 10, multiplo: 5, plazoEntregaDias: 4,
  };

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
    expect(await screen.findByText("Pedido a crear")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Crear pedido"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/reposicion/generar", { criterio: "Habitual", encargos: [{ productoId: "p1", almacenId: null, proveedorId: "prov1", cantidad: 3 }] }));

    fireEvent.change(await screen.findByLabelText("Reposición de Papel A4"), { target: { value: "compra:prov2" } });
    expect(screen.getByLabelText("Cantidad de Papel A4")).toHaveValue(10);
    expect(screen.getByText(/Pedido mínimo: 200,00/)).toBeInTheDocument();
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
    fireEvent.change(screen.getByLabelText("Reposición de Papel A4"), { target: { value: "compra:prov3" } });
    fireEvent.click(screen.getByText("Crear pedido"));
    expect(await screen.findByText("Otro SL está de baja.")).toBeInTheDocument();
  });
});
