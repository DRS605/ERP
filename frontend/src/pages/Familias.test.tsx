import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

// Dobla el cliente API: la pantalla solo habla con /familias y /impuestos.
// vi.hoisted evita el error de variables de nivel superior dentro del factory hoisteado.
const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: { id: "e1", nif: "B1", razonSocial: "Huerta del Sur" } } }));

import { Familias } from "./Familias";
import { ApiError } from "../lib/api";
import { familiaDePrueba, SIN_VALORES } from "../lib/familias.fixture";
import { ARTICULO } from "../lib/articulos.fixture";

const FAMILIAS = [
  familiaDePrueba({ id: "1", nombre: "Bebidas", codigo: "007", codigoIvaDefecto: "IVA10", codigoIvaCompraDefecto: "IVA4", unidad: "l", clase: "Mercaderia", margenObjetivo: 30, controlarStock: true, articulos: 1 }),
  familiaDePrueba({
    id: "2", nombre: "Refrescos", codigo: "REF", padreId: "1", rutaCompleta: "Bebidas > Refrescos", nivel: 1, articulos: 2,
    efectivos: { ...SIN_VALORES, codigoIva: "IVA10", codigoIvaCompra: "IVA4", unidad: "l", clase: "Mercaderia", margenObjetivo: 30, controlarStock: true },
  }),
  familiaDePrueba({ id: "3", nombre: "Descatalogado", codigo: "OLD", activo: false }),
];

function montar() {
  return render(
    <ProveedorToast>
      <Familias />
    </ProveedorToast>,
  );
}

const pestana = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("tab", { name: nombre }));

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
    fireEvent.click(screen.getByRole("button", { name: /Incluir las de baja/ }));
    expect(screen.getByText("Descatalogado")).toBeInTheDocument();
  });

  it("crea una familia nueva con POST /familias", async () => {
    post.mockResolvedValue({});
    montar();
    await screen.findByText("Bebidas");
    fireEvent.click(screen.getByText("+ Nueva familia"));
    await waitFor(() => expect(screen.getByLabelText("Código")).toHaveAttribute("placeholder", "008"));
    fireEvent.change(document.getElementById("fa_nombre")!, { target: { value: "Snacks" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/familias", expect.objectContaining({ nombre: "Snacks", codigo: null, controlarStock: null, clase: null })));
  });

  it("dice qué IVA hereda una subfamilia y guarda el de compra", async () => {
    put.mockResolvedValue({});
    montar();
    expect(await screen.findByText("Compra IVA4")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Refrescos"));
    const elegida = (id: string) => (document.getElementById(id) as HTMLSelectElement).selectedOptions[0].text;
    pestana("Fiscal");
    await waitFor(() => expect(elegida("fa_iva")).toBe("El de Bebidas (IVA10)"));
    expect(elegida("fa_ivac")).toBe("El de Bebidas (IVA4)");
    pestana("Artículos nuevos");
    expect(["fa_clase", "fa_unidad", "fa_controlarStock", "fa_seVende"].map(elegida)).toEqual(["La de Bebidas (Mercadería)", "La de Bebidas (l)", "Como Bebidas (sí)", "Sin indicar"]);
    expect(screen.getByText("Hereda 30 % de Bebidas")).toBeInTheDocument();
    pestana("Datos");
    fireEvent.change(screen.getByLabelText("Cuelga de"), { target: { value: "" } });
    pestana("Fiscal");
    expect(elegida("fa_iva")).toBe("El general de la empresa (IVA21)");
    expect(elegida("fa_ivac")).toBe("El mismo que el de venta");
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
      pestana("Contabilidad");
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
      await screen.findByRole("heading", { name: "Familias" });
    });

    it("enseña lo que hereda una subfamilia y no toca sus cuentas si no cambian", async () => {
      montar();
      fireEvent.click(await screen.findByText("Refrescos"));
      pestana("Contabilidad");
      const tabla = await screen.findByRole("table", { name: "Cuentas en Huerta del Sur" });
      expect(await within(tabla).findByText("70010 Ventas de mercaderías (700), de Bebidas")).toBeInTheDocument();
      expect(within(tabla).getByText("70020 Ventas de mercaderías (700), de Bebidas")).toBeInTheDocument();
      fireEvent.click(screen.getByText("Guardar"));
      await screen.findByRole("heading", { name: "Familias" });
      expect(put.mock.calls.map((c) => c[0])).toEqual(["/familias/2"]);
    });

    it("no guarda nada si falta el tipo o la cuenta de una excepción", async () => {
      montar();
      fireEvent.click(await screen.findByText("Bebidas"));
      pestana("Contabilidad");
      const anadir = await screen.findByRole("button", { name: "Añadir una cuenta de compras para un tipo de proveedor" });
      fireEvent.click(anadir);
      fireEvent.change(screen.getByLabelText("Tipo de proveedor de la cuenta de compras"), { target: { value: "Importador" } });
      fireEvent.click(screen.getByText("Guardar"));
      expect(await screen.findByText("Indica la cuenta de compras para «Importador», o quita la fila.")).toBeInTheDocument();
      expect(put).not.toHaveBeenCalled();
    });
  });

  it("busca sin acentos y enseña de quién cuelga lo que encuentra", async () => {
    montar();
    await screen.findByText("Bebidas");
    fireEvent.change(screen.getByLabelText("Buscar familias"), { target: { value: "réfres" } });
    expect(screen.getByText("Refrescos")).toBeInTheDocument();
    expect(screen.getByText("Bebidas")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Buscar familias"), { target: { value: "nada" } });
    expect(screen.getByText("Ninguna coincide con la búsqueda.")).toBeInTheDocument();
  });

  it("no guarda un margen del 100 % y lleva a su pestaña", async () => {
    montar();
    fireEvent.click(await screen.findByText("Bebidas"));
    pestana("Artículos nuevos");
    fireEvent.change(screen.getByLabelText(/^Margen objetivo/), { target: { value: "100" } });
    pestana("Datos");
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByText(/de 0 a menos de 100 %/)).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Artículos nuevos" })).toHaveAttribute("aria-selected", "true");
    expect(put).not.toHaveBeenCalled();
  });

  it("de baja avisa de sus subfamilias, y la que se usa ofrece darla de baja en vez de eliminarla", async () => {
    post.mockResolvedValue({ id: "1", eliminado: false, activo: false });
    del.mockRejectedValue(new ApiError("No se puede eliminar la familia porque tiene subfamilias. Puedes darla de baja: deja de ofrecerse.", 409, "familia.en_uso"));
    montar();
    fireEvent.click(await screen.findByText("Bebidas"));
    fireEvent.click(await screen.findByRole("button", { name: "Eliminar" }));
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Eliminar" }));
    const dialogo = await screen.findByRole("alertdialog", { name: "No se puede eliminar «Bebidas»" });
    expect(dialogo).toHaveTextContent("porque tiene subfamilias");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/familias/1/baja"));
    expect(await screen.findByRole("button", { name: "Reactivar" })).toBeInTheDocument();
  });

  describe("artículos de la familia", () => {
    const ARTICULOS = [
      { ...ARTICULO, id: "a1", referencia: "COLA", nombre: "Cola", familiaId: "1", precioUnitario: 1, precioCompra: 0.9 },
      { ...ARTICULO, id: "a2", referencia: "AGUA", nombre: "Agua", familiaId: "1", precioUnitario: 1, precioCompra: 0.5 },
    ];
    beforeEach(() => {
      get.mockImplementation((ruta: string) => Promise.resolve(
        ruta === "/familias" ? FAMILIAS : ruta === "/familias/1" ? FAMILIAS[0] : ruta.startsWith("/productos/buscar") ? { elementos: ARTICULOS, total: 2, pagina: 1, tamanoPagina: 200 } : []));
      post.mockImplementation((ruta: string, cuerpo: { previsualizar?: boolean }) => Promise.resolve(ruta.endsWith("/aplicar")
        ? { previsualizado: cuerpo.previsualizar, mirados: 2, cambian: 1, articulos: [{ id: "a1", codigo: "COLA", nombre: "Cola", cambios: [{ valor: "ControlStock", antes: "False", despues: "True" }] }],
          omiten: 1, omitidos: [{ id: "a2", codigo: "AGUA", nombre: "Agua", motivo: "Tiene existencias." }] }
        : { articulos: 1 }));
    });

    it("enseña su margen frente al objetivo y les pone sus valores tras ver qué cambia", async () => {
      montar();
      fireEvent.click(await screen.findByText("Bebidas"));
      pestana("Artículos (1)");
      const tabla = await screen.findByRole("table", { name: "Artículos de la familia" });
      expect(within(tabla).getByText("10 %")).toHaveClass("neg");
      expect(within(tabla).getByText("50 %")).not.toHaveClass("neg");
      expect(get.mock.calls.some((c) => String(c[0]).includes("familiaId=1&soloEsaFamilia=true"))).toBe(true);

      fireEvent.click(screen.getByRole("button", { name: "Poner los valores de la familia" }));
      const dialogo = await screen.findByRole("dialog");
      expect(within(dialogo).queryByLabelText(/^Trazabilidad/)).toBeNull();
      fireEvent.click(within(dialogo).getByLabelText(/^Control de stock: Sí/));
      expect(await within(dialogo).findByText("Control de stock: No → Sí")).toBeInTheDocument();
      expect(within(dialogo).getByText(/Tiene existencias/)).toBeInTheDocument();
      fireEvent.click(within(dialogo).getByRole("button", { name: "Cambiar 1 artículo" }));
      await waitFor(() => expect(post).toHaveBeenLastCalledWith("/familias/1/aplicar", { valores: ["ControlStock"], incluirSubfamilias: false, sobrescribir: false, previsualizar: false, productoIds: null }));
      expect(await screen.findByText("1 artículo cambiado.")).toBeInTheDocument();
    });

    it("pasa los elegidos a otra familia", async () => {
      montar();
      fireEvent.click(await screen.findByText("Bebidas"));
      pestana("Artículos (1)");
      fireEvent.click(await screen.findByLabelText("Elegir Cola"));
      fireEvent.click(screen.getByRole("button", { name: "Pasar a otra familia" }));
      const dialogo = await screen.findByRole("dialog", { name: "Pasar 1 artículo a otra familia" });
      fireEvent.change(within(dialogo).getByLabelText("Familia a la que pasan"), { target: { value: "2" } });
      fireEvent.click(within(dialogo).getByRole("button", { name: "Pasar" }));
      await waitFor(() => expect(post).toHaveBeenCalledWith("/familias/2/articulos", { productoIds: ["a1"] }));
      expect(await screen.findByText("1 artículo pasado a «Refrescos».")).toBeInTheDocument();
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
