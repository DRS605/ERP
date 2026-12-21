import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

// Dobla el cliente API: la pantalla solo habla con /familias y /impuestos.
// vi.hoisted evita el error de variables de nivel superior dentro del factory hoisteado.
const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: { id: "e1", nif: "B1", razonSocial: "Huerta del Sur" } } }));

import { Familias } from "./Familias";

const FAMILIAS = [
  { id: "1", nombre: "Bebidas", codigo: "BEB", padreId: null, activo: true, rutaCompleta: "Bebidas", nivel: 0, codigoIvaDefecto: "IVA10", codigoIvaCompraDefecto: "IVA4", codigoIvaEfectivo: "IVA10", codigoIvaCompraEfectivo: "IVA4", margenObjetivo: null },
  { id: "2", nombre: "Refrescos", codigo: "REF", padreId: "1", activo: true, rutaCompleta: "Bebidas / Refrescos", nivel: 1, codigoIvaDefecto: null, codigoIvaCompraDefecto: null, codigoIvaEfectivo: "IVA10", codigoIvaCompraEfectivo: "IVA4", margenObjetivo: null },
  { id: "3", nombre: "Descatalogado", codigo: "OLD", padreId: null, activo: false, rutaCompleta: "Descatalogado", nivel: 0, codigoIvaDefecto: null, margenObjetivo: null },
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

  it("dice qué IVA hereda una subfamilia y guarda el de compra", async () => {
    put.mockResolvedValue({});
    montar();
    expect(await screen.findByText("Compra IVA4")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Refrescos"));
    const elegida = (id: string) => (document.getElementById(id) as HTMLSelectElement).selectedOptions[0].text;
    expect(elegida("f_iva")).toBe("El de Bebidas (IVA10)");
    expect(elegida("f_ivac")).toBe("El de Bebidas (IVA4)");
    fireEvent.change(screen.getByLabelText("Familia padre"), { target: { value: "" } });
    expect(elegida("f_iva")).toBe("El general de la empresa (IVA21)");
    expect(elegida("f_ivac")).toBe("El mismo que el de venta");
    fireEvent.change(screen.getByLabelText("IVA de compra"), { target: { value: "IVA21" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/familias/2", expect.objectContaining({ codigoIvaDefecto: null, codigoIvaCompraDefecto: "IVA21" })));
  });

  describe("cuentas contables", () => {
    const PLAN = [{ codigo: "700", nombre: "Ventas de mercaderías", enPlan: true }, { codigo: "600", nombre: "Compras de mercaderías", enPlan: true }, { codigo: "708", nombre: "Devoluciones de ventas", enPlan: false }];
    const DE_BEBIDAS = {
      cuentas: [{ uso: "Ventas", tipoTercero: null, cuenta: "70010" }, { uso: "Ventas", tipoTercero: "Exportación", cuenta: "70020" }], heredadas: [],
    };
    beforeEach(() => {
      get.mockImplementation((ruta: string) => {
        if (ruta === "/familias") return Promise.resolve(FAMILIAS);
        if (ruta === "/familias/cuentas") return Promise.resolve([{ familiaId: "1", uso: "Ventas", tipoTercero: null, cuenta: "70010" }, { familiaId: "1", uso: "Ventas", tipoTercero: "Exportación", cuenta: "70020" }]);
        if (ruta === "/contabilidad/cuentas-articulo") return Promise.resolve(PLAN);
        if (ruta === "/familias/1/cuentas") return Promise.resolve(DE_BEBIDAS);
        if (ruta === "/familias/2/cuentas") return Promise.resolve({ cuentas: [], heredadas: DE_BEBIDAS.cuentas.map((c) => ({ ...c, origen: "Bebidas" })) });
        if (ruta === "/tipos-tercero") return Promise.resolve([{ id: "t1", nombre: "Exportación", ambito: "Cliente" }, { id: "t2", nombre: "Importador", ambito: "Proveedor" }]);
        return Promise.resolve([]);
      });
      put.mockReset();
      put.mockImplementation((ruta: string, cuerpo: Record<string, unknown>) => Promise.resolve(ruta.endsWith("/cuentas") ? { ...cuerpo, heredadas: [] } : { ...FAMILIAS[0], ...cuerpo }));
    });

    it("se ven en el árbol y se cambian conservando las que van por tipo de cliente", async () => {
      montar();
      expect(await screen.findByTitle("Cuenta de ventas")).toHaveTextContent("Ventas 70010");
      fireEvent.click(screen.getByText("Bebidas"));
      const tabla = await screen.findByRole("table", { name: "Cuentas en Huerta del Sur" });
      expect(within(tabla).getByLabelText("Cuenta de ventas")).toHaveValue("70010");
      expect(within(tabla).getByLabelText("Cuenta de ventas para Exportación")).toHaveValue("70020");
      expect(await within(tabla).findAllByText("Ventas de mercaderías (700), se da de alta al contabilizar")).toHaveLength(2);
      fireEvent.change(within(tabla).getByLabelText("Cuenta de compras"), { target: { value: "600" } });
      expect(within(tabla).getByText("Compras de mercaderías")).toBeInTheDocument();
      fireEvent.click(screen.getByText("Guardar"));
      await waitFor(() => expect(put).toHaveBeenCalledWith("/familias/1/cuentas", {
        cuentas: [{ uso: "Ventas", tipoTercero: null, cuenta: "70010" }, { uso: "Ventas", tipoTercero: "Exportación", cuenta: "70020" }, { uso: "Compras", tipoTercero: null, cuenta: "600" }],
      }));
      await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    });

    it("enseña lo que hereda una subfamilia y no toca sus cuentas si no cambian", async () => {
      montar();
      fireEvent.click(await screen.findByText("Refrescos"));
      const tabla = await screen.findByRole("table", { name: "Cuentas en Huerta del Sur" });
      expect(await within(tabla).findByText("70010 Ventas de mercaderías (700), de Bebidas")).toBeInTheDocument();
      expect(within(tabla).getByText("70020 Ventas de mercaderías (700), de Bebidas")).toBeInTheDocument();
      fireEvent.click(screen.getByText("Guardar"));
      await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
      expect(put.mock.calls.map((c) => c[0])).toEqual(["/familias/2"]);
    });

    it("no guarda nada si falta el tipo o la cuenta de una excepción", async () => {
      montar();
      fireEvent.click(await screen.findByText("Bebidas"));
      const anadir = await screen.findByRole("button", { name: "Añadir una cuenta de compras para un tipo de proveedor" });
      fireEvent.click(anadir);
      fireEvent.change(screen.getByLabelText("Tipo de proveedor de la cuenta de compras"), { target: { value: "Importador" } });
      fireEvent.click(screen.getByText("Guardar"));
      expect(await screen.findByText("Indica la cuenta de compras para «Importador», o quita la fila.")).toBeInTheDocument();
      expect(put).not.toHaveBeenCalled();
    });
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
