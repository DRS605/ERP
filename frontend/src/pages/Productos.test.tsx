import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Productos } from "./Productos";

const FAMILIAS = [
  { id: "f1", nombre: "Bebidas", rutaCompleta: "Bebidas", codigoIvaDefecto: "IVA21" },
  { id: "f2", nombre: "Sanidad", rutaCompleta: "Sanidad", codigoIvaDefecto: null },
];
const IMPUESTOS = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21 },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10 },
];
const PAGINA = {
  elementos: [
    { id: "p1", referencia: "A1", nombre: "Agua 1L", tipo: "Bien", precioUnitario: 1.2, precioCompra: 0.6, codigoIva: "IVA21", porcentajeIva: 21, unidad: "ud", activo: true, controlarStock: true, stock: 48, familia: "Bebidas", familiaId: "f1" },
  ],
  total: 1,
  pagina: 1,
  tamanoPagina: 200,
};

function respuesta(ruta: string) {
  if (ruta.startsWith("/productos/buscar")) return Promise.resolve(PAGINA);
  if (ruta === "/familias") return Promise.resolve(FAMILIAS);
  if (ruta === "/impuestos") return Promise.resolve(IMPUESTOS);
  return Promise.resolve([]);
}

function montar() {
  return render(
    <ProveedorToast>
      <Productos />
    </ProveedorToast>,
  );
}

describe("Productos (migración enganchada con Familias)", () => {
  beforeEach(() => {
    get.mockReset();
    post.mockReset();
    get.mockImplementation(respuesta);
  });

  it("lista los artículos de la página de búsqueda", async () => {
    montar();
    expect(await screen.findByText("Agua 1L")).toBeInTheDocument();
    expect(screen.getByText("A1")).toBeInTheDocument();
    expect(screen.getByText("1 artículo")).toBeInTheDocument();
  });

  it("hereda el IVA de la familia al elegirla en el alta", async () => {
    montar();
    await screen.findByText("Agua 1L");
    fireEvent.click(screen.getByText("+ Nuevo artículo"));
    // Al elegir la familia Bebidas (IVA21 por defecto), el selector de IVA lo hereda.
    fireEvent.change(screen.getByLabelText("Familia"), { target: { value: "f1" } });
    const iva = screen.getByLabelText("IVA") as HTMLSelectElement;
    expect(iva.value).toBe("IVA21");
    expect(screen.getByText("Heredado de la familia")).toBeInTheDocument();
  });

  it("crea un artículo con POST /productos", async () => {
    post.mockResolvedValue({});
    montar();
    await screen.findByText("Agua 1L");
    fireEvent.click(screen.getByText("+ Nuevo artículo"));
    fireEvent.change(screen.getByLabelText("Nombre"), { target: { value: "Zumo" } });
    fireEvent.change(screen.getByLabelText("Precio de venta (€)"), { target: { value: "2.5" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/productos", expect.objectContaining({ nombre: "Zumo", precioUnitario: 2.5 })));
  });
});
