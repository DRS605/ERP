import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

// Dobla el cliente API: la pantalla solo habla con /familias y /impuestos.
// vi.hoisted evita el error de variables de nivel superior dentro del factory hoisteado.
const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Familias } from "./Familias";

const FAMILIAS = [
  { id: "1", nombre: "Bebidas", codigo: "BEB", padreId: null, activo: true, rutaCompleta: "Bebidas", nivel: 0, cuentaVentas: "700000", cuentaCompras: null, codigoIvaDefecto: "IVA21", margenObjetivo: null },
  { id: "2", nombre: "Refrescos", codigo: "REF", padreId: "1", activo: true, rutaCompleta: "Bebidas / Refrescos", nivel: 1, cuentaVentas: null, cuentaCompras: null, codigoIvaDefecto: null, margenObjetivo: null },
  { id: "3", nombre: "Descatalogado", codigo: "OLD", padreId: null, activo: false, rutaCompleta: "Descatalogado", nivel: 0, cuentaVentas: null, cuentaCompras: null, codigoIvaDefecto: null, margenObjetivo: null },
];

function montar() {
  return render(
    <ProveedorToast>
      <Familias />
    </ProveedorToast>,
  );
}

describe("Familias (pantalla piloto)", () => {
  beforeEach(() => {
    get.mockReset();
    post.mockReset();
    get.mockImplementation((ruta: string) =>
      Promise.resolve(ruta === "/familias" ? FAMILIAS : []),
    );
  });

  it("carga y muestra las familias activas, ocultando las inactivas por defecto", async () => {
    montar();
    expect(await screen.findByText("Bebidas")).toBeInTheDocument();
    expect(screen.getByText("Refrescos")).toBeInTheDocument();
    expect(screen.queryByText("Descatalogado")).not.toBeInTheDocument();
  });

  it("muestra las inactivas al activar el filtro", async () => {
    montar();
    await screen.findByText("Bebidas");
    fireEvent.click(screen.getByText("Ver inactivas"));
    expect(screen.getByText("Descatalogado")).toBeInTheDocument();
  });

  it("crea una familia nueva con POST /familias", async () => {
    post.mockResolvedValue({});
    montar();
    await screen.findByText("Bebidas");
    fireEvent.click(screen.getByText("+ Nueva familia"));
    fireEvent.change(screen.getByLabelText("Nombre"), { target: { value: "Snacks" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/familias", expect.objectContaining({ nombre: "Snacks" })));
  });

  it("muestra las reglas de contabilización y crea una nueva", async () => {
    get.mockImplementation((ruta: string) => {
      if (ruta === "/familias") return Promise.resolve(FAMILIAS);
      if (ruta === "/contabilidad/reglas") return Promise.resolve([{ id: "r1", sentido: "Venta", familia: "Bebidas", tipoTercero: null, cuentaCodigo: "705001", especificidad: 2 }]);
      return Promise.resolve([]);
    });
    post.mockResolvedValue({});
    montar();
    expect(await screen.findByText("705001")).toBeInTheDocument();
    fireEvent.click(screen.getByText("+ Nueva regla"));
    fireEvent.change(screen.getByLabelText("Cuenta"), { target: { value: "700000" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/contabilidad/reglas", expect.objectContaining({ cuentaCodigo: "700000", sentido: "Venta" })));
  });
});
