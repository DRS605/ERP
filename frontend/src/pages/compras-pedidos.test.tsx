import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true } }));

import { Reposicion } from "./Reposicion";
import { reposicion } from "../lib/reposicion.fixture";

function montar(C: () => React.JSX.Element) {
  return render(<MemoryRouter><ProveedorToast><C /></ProveedorToast></MemoryRouter>);
}
describe("Compras: reposición", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); });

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
