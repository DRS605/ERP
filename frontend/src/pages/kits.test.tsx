import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";

const { get, post, put } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn() } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { FichaArticulo } from "./FichaArticulo";
import { ARTICULO } from "../lib/articulos.fixture";

const suelto = { ...ARTICULO, unidades: [], codigosBarras: [], proveedorHabitualId: null, familiaId: null, familia: null };
const ACEITE = { ...suelto, id: "a1", referencia: "ACE", nombre: "Aceite 1 l", precioUnitario: 10, precioCompra: 6, pesoNeto: 0.92, pesoBruto: 1.3, controlarStock: true, stock: 10 };
const VINO = { ...suelto, id: "a2", referencia: "VIN", nombre: "Vino tinto", precioUnitario: 20, precioCompra: 9, pesoNeto: 0.75, pesoBruto: 1.2, controlarStock: true, stock: 4 };
const PACK = { ...suelto, id: "a3", referencia: "PACK", nombre: "Pack regalo", precioUnitario: 5, precioCompra: 0, pesoNeto: null, pesoBruto: null, controlarStock: false, stock: 0, esCompuesto: false };
const SIMPLE = { productoId: "a3", esCompuesto: false, costeTotal: 0, componentes: [] };
const DE_KIT = {
  productoId: "a3", esCompuesto: true, costeTotal: 21, tipo: "Kit", precioSegunComponentes: true, ajustePrecio: -10, costeSegunComponentes: true, desglosarEnDocumentos: true, niveles: 1, disponible: 4,
  componentes: [
    { componenteId: "a1", nombre: "Aceite 1 l", cantidad: 2, unidad: "ud", costeUnitario: 6, costeLinea: 12, precioUnitario: 10 },
    { componenteId: "a2", nombre: "Vino tinto", cantidad: 1, unidad: "ud", costeUnitario: 9, costeLinea: 9, precioUnitario: 20 },
  ],
};
let leida: object = SIMPLE;
const onAbrir = vi.fn();

const abrir = (articulo = PACK) => render(<FichaArticulo articulo={articulo as never} onCerrar={() => undefined} onGuardado={() => undefined} onCambio={() => undefined} onAbrirArticulo={onAbrir} pestana="composicion" />);
const pestana = (nombre: string) => fireEvent.click(screen.getByRole("tab", { name: nombre }));
const boton = (name: string) => fireEvent.click(screen.getByRole("button", { name }));
const poner = (etiqueta: string, value: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value } });
const valor = (id: string) => (document.getElementById(id) as HTMLInputElement).value;

beforeEach(() => {
  leida = SIMPLE;
  onAbrir.mockReset();
  for (const f of [get, post, put]) f.mockReset();
  get.mockImplementation((ruta: string) => {
    if (ruta === "/productos") return Promise.resolve([ACEITE, VINO, PACK]);
    if (ruta === "/productos/a3/composicion") return Promise.resolve(leida);
    if (ruta === "/productos/a3/usos") return Promise.resolve([{ productoId: "a9", referencia: "CES", nombre: "Cesta de Navidad", activo: true, tipo: "Kit", nivel: 1, cantidad: 2 }]);
    if (ruta.endsWith("/cuentas")) return Promise.resolve({ cuentas: [], heredadas: [] });
    return Promise.resolve([]);
  });
  post.mockResolvedValue([]);
  put.mockImplementation((ruta: string) => Promise.resolve(ruta.endsWith("/composicion") ? DE_KIT : PACK));
});

describe("kits", () => {
  it("se compone un kit con su precio y su coste, y su composición se guarda antes que la ficha", async () => {
    abrir();
    fireEvent.click(await screen.findByRole("button", { name: "Composición del kit" }));
    await waitFor(() => expect(within(screen.getByLabelText("Componente 1")).getByRole("option", { name: "ACE · Aceite 1 l" })).toBeInTheDocument());
    poner("Componente 1", "a1");
    poner("Cantidad del componente 1", "2");
    boton("+ Añadir componente");
    poner("Componente 2", "a2");
    poner("Ajuste del conjunto (%)", "-10");
    expect(screen.queryByLabelText("Merma del componente 1")).toBeNull();
    const cifras = within(screen.getByLabelText("Cifras del compuesto"));
    expect(cifras.getAllByText(/^21,00/).length).toBeGreaterThan(0);
    expect(cifras.getByText(/^36,00/)).toBeInTheDocument();
    boton("Usar 3,8 kg como su peso");
    pestana("Precios");
    await waitFor(() => expect([valor("ar_venta"), valor("ar_coste")]).toEqual(["36", "21"]));
    expect(document.getElementById("ar_venta")).toHaveAttribute("readonly");
    pestana("Almacén");
    expect(screen.getByText(/Kit sin existencias propias/)).toBeInTheDocument();
    expect(document.getElementById("ar_stock")).toBeNull();
    boton("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/a3", expect.objectContaining({ controlarStock: false, pesoNeto: 2.59, pesoBruto: 3.8 })));
    const rutas = put.mock.calls.map((c) => String(c[0]));
    expect(rutas.indexOf("/productos/a3/composicion")).toBeLessThan(rutas.indexOf("/productos/a3"));
    expect(put).toHaveBeenCalledWith("/productos/a3/composicion", {
      componentes: [{ componenteId: "a1", cantidad: 2, merma: 0, ajustePrecio: 0 }, { componenteId: "a2", cantidad: 1, merma: 0, ajustePrecio: 0 }],
      tipo: "Kit", precioSegunComponentes: true, ajustePrecio: -10, costeSegunComponentes: true, desglosarEnDocumentos: true,
    });
  });

  it("enseña cuántos se pueden servir y dónde se usa, y al cambiar el orden se vuelve a guardar", async () => {
    leida = DE_KIT;
    abrir();
    const cifras = within(await screen.findByLabelText("Cifras del compuesto"));
    expect(cifras.getByText("4")).toBeInTheDocument();
    boton("Abrir Cesta de Navidad");
    expect(onAbrir).toHaveBeenCalledWith("a9");
    boton("Bajar el componente 1");
    expect(cifras.getByText("Se calcula al guardar")).toBeInTheDocument();
    boton("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/a3/composicion", expect.objectContaining({ componentes: [expect.objectContaining({ componenteId: "a2" }), expect.objectContaining({ componenteId: "a1" })] })));
  });

  it("sin cambios no se guarda la composición, y al fabricarlo vuelve a tener merma y existencias", async () => {
    leida = DE_KIT;
    abrir();
    await screen.findByLabelText("Cifras del compuesto");
    poner("Tipo", "Fabricacion");
    expect(screen.getByLabelText("Merma del componente 1")).toBeInTheDocument();
    pestana("Almacén");
    expect(document.getElementById("ar_stock")).not.toBeNull();
    pestana("Composición");
    poner("Tipo", "Kit");
    boton("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/a3", expect.anything()));
    expect(put.mock.calls.some((c) => String(c[0]).endsWith("/composicion"))).toBe(false);
  });

  it("avisa de que ya hay otro artículo con la misma lista", async () => {
    leida = DE_KIT;
    post.mockResolvedValue([{ id: "a3", referencia: "PACK", nombre: "Pack regalo" }, { id: "a7", referencia: "OTRO", nombre: "Pack de Reyes" }]);
    abrir();
    fireEvent.click(await screen.findByRole("button", { name: "Pack de Reyes" }));
    expect(onAbrir).toHaveBeenCalledWith("a7");
    expect(post).toHaveBeenCalledWith("/productos/composiciones/iguales", [{ componenteId: "a1", cantidad: 2 }, { componenteId: "a2", cantidad: 1 }]);
  });
});
