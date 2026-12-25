import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { createMemoryRouter, MemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";
import { ARTICULO } from "../lib/articulos.fixture";
import { UNIDADES } from "../lib/unidades.fixture";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { resumenLeido } from "../components/LectorCodigos";
import type { ArticuloLeido } from "../lib/codigosBarras";
import { Presupuestos } from "./Presupuestos";
import { PedidosCompra } from "./PedidosCompra";
import { Reposicion } from "./Reposicion";
import { reposicion } from "../lib/reposicion.fixture";
import { Stock } from "./Stock";

// A2: los documentos y el almacén añaden artículos leyendo el código de barras de cualquiera de sus unidades.

const AGUA = { ...ARTICULO, id: "a1", referencia: "AGUA", nombre: "Agua 1,5 l", unidad: "botella", precioUnitario: 0.6, precioCompra: 0.25, codigoIva: "IVA10", unidadCompra: "caja", factorCompra: 6,
  unidades: [{ unidad: "caja", cantidad: 6, enUnidad: null, factor: 6, tara: null, pesoBruto: null }, { unidad: "palé", cantidad: 80, enUnidad: "caja", factor: 480, tara: null, pesoBruto: null }] };
const leido = (resto: Partial<ArticuloLeido> = {}): ArticuloLeido => ({
  producto: AGUA, codigo: "8412345678905", unidad: "botella", factor: 1, cantidad: 1, lote: null, caducidad: null, consumoPreferente: null, produccion: null, serie: null, pesoNeto: null, ...resto,
});
const CAJA = leido({ codigo: "18412345678902", unidad: "caja", factor: 6, cantidad: 6 });

let lecturas: Record<string, ArticuloLeido>;
let datos: Record<string, unknown>;
beforeEach(() => {
  lecturas = { "8412345678905": leido(), "18412345678902": CAJA };
  datos = {
    "/productos": [AGUA], "/unidades-medida": UNIDADES, "/clientes": [{ id: "c1", nombre: "ACME SL" }],
    "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10 }],
    "/inventario/almacenes": [{ id: "alm1", codigo: "GEN", nombre: "General", activo: true }],
  };
  for (const f of [get, post, put, del]) f.mockReset();
  get.mockImplementation((ruta: string) => {
    if (ruta.startsWith("/productos/por-codigo")) {
      const l = lecturas[new URLSearchParams(ruta.split("?")[1]).get("codigo") ?? ""];
      return l ? Promise.resolve(l) : Promise.reject(new Error("Sin artículos con el código 999."));
    }
    return Promise.resolve(datos[ruta] ?? []);
  });
  post.mockResolvedValue({ id: "x1" });
});

const montar = (C: () => React.JSX.Element) => render(<MemoryRouter><ProveedorToast><C /></ProveedorToast></MemoryRouter>);
function leer(codigo: string) {
  const campo = screen.getByLabelText("Código de barras o de artículo");
  fireEvent.change(campo, { target: { value: codigo } });
  fireEvent.keyDown(campo, { key: "Enter" });
  expect(campo).toHaveValue("");
}
const valor = (etiqueta: string) => (screen.getByLabelText(etiqueta) as HTMLInputElement).value;

describe("Artículo leído en una línea de venta", () => {
  it("dice lo que se ha leído, con la unidad del código y el lote", () => {
    expect(resumenLeido(leido({ ...CAJA, lote: "L-22" }))).toBe("Agua 1,5 l · 1 caja (6 botellas) · lote L-22");
    expect(resumenLeido(leido())).toBe("Agua 1,5 l · 1 botella");
  });
});

const comoElPedido = { codigoIva: null, almacenId: null, fechaPrevista: null };

describe("Lectura en los documentos", () => {
  it("un presupuesto añade las unidades de la caja leída y avisa del código que no existe", async () => {
    Object.assign(datos, { "/clientes/c1": { id: "c1", codigo: "C-1", nombre: "ACME SL" }, "/presupuestos/nuevo?clienteId=c1": { propuesta: { portes: "NoAplica" }, diasValidez: 30, abiertos: [] } });
    render(<ProveedorToast><RouterProvider router={createMemoryRouter([{ path: "/presupuestos/:id?", element: <Presupuestos /> }], { initialEntries: ["/presupuestos/nuevo?cliente=c1"] })} /></ProveedorToast>);
    await screen.findByLabelText("Código de barras o de artículo");
    leer("18412345678902");
    expect(await screen.findByText("Agua 1,5 l · 1 caja (6 botellas)")).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/productos/por-codigo?codigo=18412345678902&uso=Venta&clienteId=c1");
    expect(screen.getByDisplayValue("6")).toBeInTheDocument();
    leer("999");
    expect(await screen.findByRole("alert")).toHaveTextContent("Sin artículos con el código 999.");
  });

  it("un pedido de compra va en cajas y a precio de caja; cambiar la unidad cambia el precio", async () => {
    Object.assign(datos, { "/productos/a1": AGUA });
    const deBuscar = get.getMockImplementation()!;
    get.mockImplementation((ruta: string) => (ruta.startsWith("/productos/buscar?") ? Promise.resolve({ elementos: [AGUA] }) : deBuscar(ruta)));
    render(<ProveedorToast><RouterProvider router={createMemoryRouter([{ path: "/pedidos-compra/:id?", element: <PedidosCompra /> }], { initialEntries: ["/pedidos-compra/nuevo"] })} /></ProveedorToast>);
    fireEvent.click(await screen.findByText("Proveedor sin ficha"));
    fireEvent.change(screen.getByLabelText("Nombre del proveedor"), { target: { value: "Manantial" } });
    // Al elegir el artículo: antes proponía 0,25 € (la botella) en una línea que se pedía por cajas.
    fireEvent.change(screen.getByLabelText("Añadir un artículo"), { target: { value: "agua" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Agua 1,5 l/ }));
    const campos = (cual: string) => screen.getAllByLabelText(`${cual} de Agua 1,5 l`) as HTMLInputElement[];
    await waitFor(() => expect(campos("Unidad")[0].value).toBe("caja"));
    expect(campos("Precio")[0].value).toBe("1.5");
    fireEvent.change(campos("Unidad")[0], { target: { value: "palé" } });
    expect(campos("Precio")[0].value).toBe("120");
    fireEvent.change(campos("Unidad")[0], { target: { value: "caja" } });
    leer("18412345678902");
    await waitFor(() => expect(campos("Cantidad")[0].value).toBe("2"));
    leer("8412345678905");
    await waitFor(() => expect(campos("Unidad")[1].value).toBe("botella"));
    expect(campos("Precio")[1].value).toBe("0.25");
    // Con la respuesta del precio ya recibida (aquí, sin propuesta), viaja lo que se ve.
    await waitFor(() => expect(get.mock.calls.some(([r]) => String(r).includes("unidad=botella"))).toBe(true));
    fireEvent.click(screen.getByText("Confirmar pedido"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos", expect.objectContaining({ lineas: [
      { productoId: "a1", descripcion: "Agua 1,5 l", cantidad: 2, unidad: "caja", precioUnitario: 1.5, descuento: 0, descuento2: 0, referenciaProveedor: "", ...comoElPedido },
      { productoId: "a1", descripcion: "Agua 1,5 l", cantidad: 1, unidad: "botella", precioUnitario: 0.25, descuento: 0, descuento2: 0, referenciaProveedor: "", ...comoElPedido },
    ] })));
  });

  it("la reposición enseña lo que falta en la unidad base y lo que se pide en la de compra", async () => {
    datos["/compras/reposicion"] = [reposicion({ productoId: "a1", nombre: "Agua 1,5 l", unidad: "botella", ventas: 24, previsto: -24, cantidad: 24, proveedorHabitualId: "v1", proveedorId: "v1", proveedorNombre: "Manantial",
      precioFicha: 0.25, unidadCompra: "caja", factorCompra: 6, cantidadCompra: 4, precioUnidadCompra: 1.5,
      ofertas: [{ proveedorId: "v1", nombre: "Manantial", habitual: true, referencia: null, unidad: "caja", factor: 6, cantidad: 4, precio: 1.5, deFicha: true, plazoEntregaDias: 0 }] })];
    montar(Reposicion);
    expect(await screen.findByText("24 botellas")).toBeInTheDocument();
    expect(valor("Cantidad de Agua 1,5 l")).toBe("4");
    expect(screen.getByText("cajas")).toBeInTheDocument();
    expect(screen.getByRole("option", { name: /^Manantial · 4 cajas a 1,50\s€ · habitual$/ })).toBeInTheDocument();
  });

  it("un movimiento de stock toma el artículo, las unidades y el lote de la etiqueta", async () => {
    lecturas["GS1"] = leido({ ...CAJA, lote: "L-22" });
    montar(Stock);
    await waitFor(() => expect(screen.getByRole("button", { name: "Entrada" })).toBeEnabled());
    fireEvent.click(screen.getByRole("button", { name: "Entrada" }));
    leer("GS1");
    await waitFor(() => expect(valor("Lote")).toBe("L-22"));
    expect(valor("Cantidad (botella)")).toBe("6");
    leer("GS1");
    await waitFor(() => expect(valor("Cantidad (botella)")).toBe("12"));
  });
});
