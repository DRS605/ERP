import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";
import { ARTICULO } from "../lib/articulos.fixture";
import { UNIDADES } from "../lib/unidades.fixture";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { conArticuloLeido, lineaVentaVacia } from "../components/EditorLineasVenta";
import { resumenLeido } from "../components/LectorCodigos";
import type { ArticuloLeido } from "../lib/codigosBarras";
import { Presupuestos } from "./Presupuestos";
import { PedidosCompra } from "./PedidosCompra";
import { Reposicion } from "./Reposicion";
import { reposicion } from "../lib/reposicion.fixture";
import { Stock } from "./Stock";
import { Recuentos } from "./Recuentos";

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
      return l ? Promise.resolve(l) : Promise.reject(new Error("Ningún artículo tiene el código 999."));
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
  it("ocupa la línea vacía, suma en la suya y no se mezcla con otro precio", () => {
    let l = conArticuloLeido([{ ...lineaVentaVacia }], CAJA);
    expect(l).toEqual([{ productoId: "a1", descripcion: "Agua 1,5 l", nombreArticulo: "Agua 1,5 l", cantidad: 6, precioUnitario: 0.6, descuento: 0, codigoIva: "IVA10" }]);
    l = conArticuloLeido(l, leido());
    expect(l).toHaveLength(1);
    expect(l[0].cantidad).toBe(7);
    expect(conArticuloLeido([{ ...l[0], precioUnitario: 0.5 }], leido())).toHaveLength(1); // el de su tarifa
    expect(conArticuloLeido([{ ...l[0], precioUnitario: 0.5, aMano: true }], leido())).toHaveLength(2);
  });

  it("dice lo que se ha leído, con la unidad del código y el lote", () => {
    expect(resumenLeido(leido({ ...CAJA, lote: "L-22" }))).toBe("Agua 1,5 l · 1 caja (6 botellas) · lote L-22");
    expect(resumenLeido(leido())).toBe("Agua 1,5 l · 1 botella");
  });
});

describe("Lectura en los documentos", () => {
  it("un presupuesto añade las unidades de la caja leída y avisa del código que no existe", async () => {
    montar(Presupuestos);
    fireEvent.click(await screen.findByText(/Nuevo presupuesto/));
    await screen.findByLabelText("Código de barras o de artículo");
    leer("18412345678902");
    expect(await screen.findByText("Agua 1,5 l · 1 caja (6 botellas)")).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/productos/por-codigo?codigo=18412345678902&uso=Venta");
    expect(screen.getByDisplayValue("6")).toBeInTheDocument();
    leer("999");
    expect(await screen.findByRole("alert")).toHaveTextContent("Ningún artículo tiene el código 999.");
  });

  it("un pedido de compra va en cajas y a precio de caja; cambiar la unidad cambia el precio", async () => {
    montar(PedidosCompra);
    fireEvent.click(await screen.findByText("Nuevo pedido"));
    await screen.findByRole("option", { name: "Agua 1,5 l" });
    // Al elegir el artículo: antes proponía 0,25 € (la botella) en una línea que se pedía por cajas.
    fireEvent.change(screen.getAllByRole("combobox").find((s) => [...(s as HTMLSelectElement).options].some((o) => o.text === "Agua 1,5 l"))!, { target: { value: "a1" } });
    expect(valor("Unidad línea 1")).toBe("caja");
    expect(valor("Precio línea 1")).toBe("1.5");
    fireEvent.change(screen.getByLabelText("Unidad línea 1"), { target: { value: "palé" } });
    expect(valor("Precio línea 1")).toBe("120");
    fireEvent.change(screen.getByLabelText("Unidad línea 1"), { target: { value: "caja" } });
    leer("18412345678902");
    await waitFor(() => expect(valor("Cantidad línea 1")).toBe("2"));
    leer("8412345678905");
    await waitFor(() => expect(valor("Unidad línea 2")).toBe("botella"));
    expect(valor("Precio línea 2")).toBe("0.25");
    // Con la respuesta del precio ya recibida (aquí, sin propuesta), viaja lo que se ve.
    await waitFor(() => expect(get.mock.calls.some(([r]) => String(r).includes("unidad=botella"))).toBe(true));
    await screen.findByText("Crear pedido");
    fireEvent.click(screen.getByText("Crear pedido"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos", expect.objectContaining({ lineas: [
      { productoId: "a1", descripcion: "Agua 1,5 l", cantidad: 2, unidad: "caja", precioUnitario: 1.5, descuento: 0, descuento2: 0, referenciaProveedor: "" },
      { productoId: "a1", descripcion: "Agua 1,5 l", cantidad: 1, unidad: "botella", precioUnitario: 0.25, descuento: 0, descuento2: 0, referenciaProveedor: "" },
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

  it("en un recuento cada lectura suma en su línea, y avisa si no es de ese recuento", async () => {
    datos["/inventario/recuentos"] = [{ id: "r1", almacenId: "alm1", almacenNombre: "General", descripcion: null, fecha: "2026-12-01", estado: "Abierto", creadoEn: "2026-12-01", aplicadoEn: null, lineas: 1, contadas: 0, diferenciaNeta: 0 }];
    datos["/inventario/recuentos/r1"] = { ...(datos["/inventario/recuentos"] as object[])[0], detalle: [
      { id: "l1", productoId: "a1", ubicacionId: null, ubicacionCodigo: null, lote: null, stockTeorico: 10, cantidadContada: null, contada: false, diferencia: 0 },
    ] };
    lecturas["OTRO"] = leido({ producto: { ...AGUA, id: "a9", nombre: "Zumo" } });
    montar(Recuentos);
    fireEvent.click(await screen.findByText("Abierto"));
    await screen.findByLabelText("Contado Agua 1,5 l");
    leer("18412345678902");
    await waitFor(() => expect(valor("Contado Agua 1,5 l")).toBe("6"));
    leer("8412345678905");
    await waitFor(() => expect(valor("Contado Agua 1,5 l")).toBe("7"));
    leer("OTRO");
    expect(await screen.findByRole("alert")).toHaveTextContent("Zumo no está en este recuento.");
  });
});
