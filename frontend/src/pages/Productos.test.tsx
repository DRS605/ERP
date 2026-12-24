import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
const permiso = vi.hoisted(() => ({ gestionar: true }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => permiso.gestionar, token: "t", usuario: null, empresa: null } }));

import { Productos } from "./Productos";
import { ARTICULO } from "../lib/articulos.fixture";
import { familiaDePrueba } from "../lib/familias.fixture";

const FAMILIAS = [
  familiaDePrueba({ id: "f1", nombre: "Bebidas", codigoIvaDefecto: "IVA10", codigoIvaCompraDefecto: "IVA4" }),
  familiaDePrueba({ id: "f2", nombre: "Sanidad" }),
  familiaDePrueba({
    id: "f3", nombre: "Fruta", prefijoArticulos: "FR-", clase: "MateriaPrima", unidad: "kg", controlarStock: true, seguimiento: "Lote", proveedorHabitualId: "v2", margenObjetivo: 30, paisOrigen: "ES",
  }),
];
const IMPUESTOS = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21 },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, recargoEquivalencia: 1.4, clase: "Ordinario" },
  { codigo: "IVA4", nombre: "IVA superreducido", porcentaje: 4, recargoEquivalencia: 0.5, clase: "Ordinario" },
];
const CAJA = { ...ARTICULO, id: "p2", referencia: "001", nombre: "Caja de cartón", clase: "Envase", precioUnitario: 0, precioCompra: 0.85, seVende: false, stockMinimo: 0, stockMaximo: 0, codigoBarras: null, unidades: [], codigosBarras: [] };
const LOTE = { ...ARTICULO, id: "p3", referencia: "LOTE", nombre: "Lote de formación", clase: "ProductoTerminado", precioUnitario: 65, precioCompra: 27, esCompuesto: true, controlarStock: false, codigoBarras: "123", codigosBarras: [{ codigo: "123", tipo: "Interno", unidad: null, principal: true, factor: 1 }] };
const ARTICULOS = [ARTICULO, CAJA, LOTE];
const COMPOSICION = {
  productoId: "p3", esCompuesto: true, costeTotal: 26.4,
  componentes: [{ componenteId: "p1", nombre: "Libro técnico", cantidad: 2, unidad: "ud", costeUnitario: 13.2, costeLinea: 26.4 }],
};

const IMPRENTA = {
  proveedorId: "v1", habitual: true, activo: true, referenciaProveedor: "IS-9", descripcionProveedor: null, unidadPedido: "caja", cantidadMinima: 2, multiplo: 0, plazoEntregaDias: 10,
  unidadPrecio: "caja", precioPor: 1, divisa: "EUR", observaciones: null, precioCompra: 12.54, precioCompraEuros: 12.54,
  precios: [
    { desde: "2026-01-01", hasta: null, cantidadDesde: 0, precio: 158.4, descuento: 5, descuento2: 0, pvpRecomendado: null, neto: 150.48, vigente: true, origen: "Albaran", documento: "AC-7", actualizadoEn: "" },
    { desde: "2025-01-01", hasta: null, cantidadDesde: 0, precio: 150, descuento: 0, descuento2: 0, pvpRecomendado: null, neto: 150, vigente: false, origen: "Manual", documento: null, actualizadoEn: "" },
  ],
};

const CUENTAS_LIBRO = { cuentas: [{ uso: "Compras", tipoTercero: null, cuenta: "60010" }], heredadas: [{ uso: "Ventas", tipoTercero: null, cuenta: "70099", origen: "Libros" }] };

function respuesta(ruta: string): Promise<unknown> {
  const camino = ruta.split("?")[0];
  if (camino === "/productos/buscar") return Promise.resolve({ elementos: ARTICULOS, total: 3, pagina: 1, tamanoPagina: 200 });
  if (ruta === "/productos/siguiente-codigo?familiaId=f3") return Promise.resolve({ codigo: "FR-0001" });
  if (camino === "/productos/siguiente-codigo") return Promise.resolve({ codigo: "002" });
  if (camino === "/productos") return Promise.resolve(ARTICULOS);
  if (camino === "/familias") return Promise.resolve(FAMILIAS);
  if (camino === "/impuestos") return Promise.resolve(IMPUESTOS);
  if (camino === "/proveedores") return Promise.resolve([{ id: "v1", nombre: "Imprenta Sur", activo: true }, { id: "v2", nombre: "Gráficas Norte", activo: true }]);
  if (camino === "/productos/p3/composicion") return Promise.resolve(COMPOSICION);
  if (camino === "/contabilidad/cuentas-articulo") return Promise.resolve([{ codigo: "700", nombre: "Ventas de mercaderías", enPlan: true }, { codigo: "600", nombre: "Compras de mercaderías", enPlan: true }]);
  if (camino === "/productos/p1/proveedores") return Promise.resolve([IMPRENTA]);
  if (camino === "/divisas") return Promise.resolve([{ codigo: "EUR", nombre: "Euro" }, { codigo: "USD", nombre: "Dólar estadounidense" }]);
  if (camino === "/productos/p1/cuentas") return Promise.resolve(CUENTAS_LIBRO);
  if (camino === "/familias/f1/cuentas") return Promise.resolve({ cuentas: [{ uso: "Ventas", tipoTercero: null, cuenta: "700" }], heredadas: [] });
  if (camino.endsWith("/cuentas")) return Promise.resolve({ cuentas: [], heredadas: [] });
  if (camino.endsWith("/composicion")) return Promise.resolve({ productoId: "p1", esCompuesto: false, costeTotal: 0, componentes: [] });
  const uno = ARTICULOS.find((a) => camino === `/productos/${a.id}`);
  return Promise.resolve(uno ?? []);
}

const montar = () => render(<ProveedorToast><Productos /></ProveedorToast>);
const pestana = (nombre: string) => fireEvent.click(screen.getByRole("tab", { name: nombre }));
const escribir = (etiqueta: string, value: string) => fireEvent.change(screen.getByLabelText(etiqueta, { exact: false }), { target: { value } });
const guardar = () => fireEvent.click(screen.getByRole("button", { name: "Guardar" }));

async function abrirFicha(nombre: string) {
  montar();
  fireEvent.click(await screen.findByText(nombre));
  await screen.findByRole("tab", { name: "Datos" });
}

beforeEach(() => {
  permiso.gestionar = true;
  for (const f of [get, post, put, del]) f.mockReset();
  get.mockImplementation(respuesta);
  put.mockImplementation((ruta: string, cuerpo: Record<string, unknown>) => Promise.resolve(ruta === "/productos/p1" ? { ...ARTICULO, ...cuerpo } : ruta.endsWith("/composicion") ? COMPOSICION : null));
  post.mockImplementation((_: string, cuerpo: Record<string, unknown>) => Promise.resolve({ ...ARTICULO, ...cuerpo, id: "p7", referencia: cuerpo.referencia ?? "002", stockMinimo: 0, stockMaximo: 0, stockSeguridad: 0, plazoEntregaDias: 0 }));
});

describe("Lista de artículos", () => {
  it("enseña código, clase y uso, y filtra en el servidor por uso, clase y bajas", async () => {
    montar();
    expect(await screen.findByText("Libro técnico")).toBeInTheDocument();
    const fila = screen.getByText("Caja de cartón").closest("tr")!;
    expect(within(fila).getByText("Envase o embalaje")).toBeInTheDocument();
    expect(within(fila).getByText("Solo compra")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "De venta" }));
    fireEvent.change(screen.getByLabelText("Clase", { selector: "select" }), { target: { value: "Envase" } });
    fireEvent.click(screen.getByRole("button", { name: "Incluir bajas" }));
    await waitFor(() => {
      const ultima = get.mock.calls.map((c) => String(c[0])).filter((r) => r.startsWith("/productos/buscar")).pop()!;
      expect(ultima).toContain("uso=Venta");
      expect(ultima).toContain("clase=Envase");
      expect(ultima).toContain("incluirInactivos=true");
    });
  });
});

describe("Ficha del artículo", () => {
  it("en un alta propone el siguiente código, hereda el IVA de la familia y crea el artículo", async () => {
    montar();
    await screen.findByText("Libro técnico");
    fireEvent.click(screen.getByText("+ Nuevo artículo"));
    await waitFor(() => expect(screen.getByLabelText("Código")).toHaveAttribute("placeholder", "002"));
    await screen.findByRole("option", { name: "Bebidas" });
    fireEvent.change(document.getElementById("ar_nombre")!, { target: { value: "Zumo" } });
    fireEvent.change(document.getElementById("ar_familia")!, { target: { value: "f1" } });
    pestana("Precios");
    // Sin elegir IVA, el artículo toma el de su familia: lo resuelve el servidor y la ficha enseña cuál será.
    expect((document.getElementById("ar_iva") as HTMLSelectElement).selectedOptions[0].text).toBe("Según familia (IVA10)");
    escribir("Precio de venta sin IVA", "2,5");
    guardar();
    await waitFor(() => expect(post).toHaveBeenCalledWith("/productos", expect.objectContaining({ nombre: "Zumo", referencia: null, familiaId: "f1", codigoIva: null, codigoIvaCompra: null, sinRecargo: false, precioUnitario: 2.5, clase: "Mercaderia" })));
    // Nada que guardar aparte: ni reposición, ni proveedores, ni composición.
    expect(put).not.toHaveBeenCalled();
    expect(await screen.findByText("Artículo 002 dado de alta.")).toBeInTheDocument();
  });

  it("un artículo nuevo toma de su familia lo que no se ha tocado, el prefijo y el precio con su margen", async () => {
    montar();
    await screen.findByText("Libro técnico");
    fireEvent.click(screen.getByText("+ Nuevo artículo"));
    await screen.findByRole("option", { name: "Fruta" });
    fireEvent.change(document.getElementById("ar_nombre")!, { target: { value: "Naranja" } });
    fireEvent.click(screen.getByLabelText("Artículo de venta"));
    fireEvent.change(document.getElementById("ar_familia")!, { target: { value: "f3" } });
    await waitFor(() => expect(screen.getByLabelText("Código")).toHaveAttribute("placeholder", "FR-0001"));
    expect(document.getElementById("ar_clase")).toHaveValue("MateriaPrima");
    pestana("Almacén");
    expect(screen.getByLabelText("Controlar stock")).toBeChecked();
    expect(screen.getByLabelText("Trazabilidad")).toHaveValue("Lote");
    fireEvent.change(screen.getByLabelText("Trazabilidad"), { target: { value: "Serie" } });
    pestana("Precios");
    escribir("Precio de compra", "0,7");
    expect(screen.getByText("Margen objetivo de Fruta")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /^Vender a 1,00/ }));
    expect(document.getElementById("ar_venta")).toHaveValue("1");
    guardar();
    // Lo tocado a mano se conserva y lo de la familia va puesto: la API no tiene que volver a completarlo.
    await waitFor(() => expect(post).toHaveBeenCalledWith("/productos", expect.objectContaining({
      familiaId: "f3", clase: "MateriaPrima", unidad: "kg", controlarStock: true, seguimiento: "Serie", proveedorHabitualId: "v2", paisOrigen: "ES", seVende: false, precioUnitario: 1, heredarDeFamilia: false,
    })));
  });

  it("al volver a dejarlo sin familia, un artículo nuevo pierde lo que tomó de ella", async () => {
    montar();
    await screen.findByText("Libro técnico");
    fireEvent.click(screen.getByText("+ Nuevo artículo"));
    await screen.findByRole("option", { name: "Fruta" });
    fireEvent.change(document.getElementById("ar_familia")!, { target: { value: "f3" } });
    expect(document.getElementById("ar_clase")).toHaveValue("MateriaPrima");
    fireEvent.change(document.getElementById("ar_familia")!, { target: { value: "" } });
    expect(document.getElementById("ar_clase")).toHaveValue("Mercaderia");
    pestana("Almacén");
    expect(screen.getByLabelText("Controlar stock")).not.toBeChecked();
  });

  it("a un artículo que ya existe se le propone lo de su nueva familia", async () => {
    await abrirFicha("Libro técnico");
    await screen.findByRole("option", { name: "Fruta" });
    fireEvent.change(document.getElementById("ar_familia")!, { target: { value: "f3" } });
    expect(screen.getByRole("note")).toHaveTextContent("Fruta lleva clase: Materia prima");
    expect(document.getElementById("ar_clase")).not.toHaveValue("MateriaPrima");
    fireEvent.click(screen.getByRole("button", { name: "Aplicar los datos de la familia" }));
    expect(document.getElementById("ar_clase")).toHaveValue("MateriaPrima");
    expect(screen.queryByRole("note")).toBeNull();
  });

  it("el PVP con IVA calcula el precio sin IVA y el margen", async () => {
    await abrirFicha("Libro técnico");
    pestana("Precios");
    const pvp = document.getElementById("ar_pvp") as HTMLInputElement;
    fireEvent.change(pvp, { target: { value: "26" } });
    fireEvent.blur(pvp);
    expect((document.getElementById("ar_venta") as HTMLInputElement).value).toBe("25");
    expect(screen.getByText("47,2 %")).toBeInTheDocument();
  });

  it("escribir el margen calcula el precio, y la comisión que no se pone es la de la familia o la de cada comercial", async () => {
    await abrirFicha("Libro técnico");
    pestana("Precios");
    const campo = screen.getByLabelText("Margen sobre la venta (%)");
    fireEvent.change(campo, { target: { value: "40" } });
    fireEvent.blur(campo);
    expect(document.getElementById("ar_venta")).toHaveValue("22");
    expect(screen.getByText("Sin indicar: según comercial.")).toBeInTheDocument();
    escribir("Comisión del comercial (%)", "101");
    guardar();
    expect(await screen.findByText("La comisión del comercial va de 0 a 100 %.")).toBeInTheDocument();
    escribir("Comisión del comercial (%)", "2,5");
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p1", expect.objectContaining({ precioUnitario: 22, comisionVenta: 2.5 })));
  });

  it("la ficha enseña lo que cuesta de cada forma y vende al margen que se quiere", async () => {
    get.mockImplementation((ruta: string) => ruta === "/productos/p1/costes" ? Promise.resolve({
      metodo: "Pmp", existencias: 40, valor: 560,
      costes: [
        { clase: "Ficha", importe: 13.2, fecha: null, detalle: null, proveedorId: null, habitual: false, deValoracion: false },
        { clase: "Medio", importe: 14, fecha: null, detalle: null, proveedorId: null, habitual: false, deValoracion: true },
        { clase: "UltimaCompra", importe: 30, fecha: "2026-12-01", detalle: "AC-7", proveedorId: null, habitual: false, deValoracion: false },
        { clase: "Proveedor", importe: 12.54, fecha: null, detalle: "Imprenta Sur", proveedorId: "v1", habitual: true, deValoracion: false },
      ],
    }) : ruta === "/productos/p1/precios" ? Promise.resolve([
      { registradoEn: "2026-12-02T10:00:00Z", precioVenta: 25, precioCompra: 13.2, usuario: "Ana", proceso: "Modificacion", detalle: "+8 %" },
      { registradoEn: "2026-12-01T10:00:00Z", precioVenta: 23, precioCompra: 13.2, usuario: null, proceso: "Manual", detalle: null },
    ]) : ruta.startsWith("/familias") ? Promise.resolve([...FAMILIAS, familiaDePrueba({ id: "f9", nombre: "Libros", margenObjetivo: 50, comisionVenta: 3 })]) : respuesta(ruta));
    await abrirFicha("Libro técnico");
    await screen.findByRole("option", { name: "Libros" });
    fireEvent.change(document.getElementById("ar_familia")!, { target: { value: "f9" } });
    pestana("Precios");
    const tabla = await screen.findByRole("table", { name: "Costes" });
    const filas = within(tabla).getAllByRole("row").slice(1).map((f) => (f.textContent ?? "").replace(/\s/g, " "));
    expect(filas).toHaveLength(4);
    expect(filas[0]).toContain("Precio de compra de la ficha13,20 €");
    expect(filas[1]).toContain("Valora las existencias");
    expect(filas[2]).toContain("01/12/2026 · AC-7");
    expect(filas[3]).toContain("Imprenta SurProveedor habitual12,54 €");
    expect(screen.getByText(/Según Libros: 3 %/)).toBeInTheDocument();
    expect(screen.getByText(/^Existencias: 40 .*560,00/)).toBeInTheDocument();
    // Lo que se escribe en la ficha se ve al momento en su fila.
    escribir("Precio de compra", "10");
    expect(within(tabla).getAllByRole("row")[1]).toHaveTextContent("10,00");
    fireEvent.click(within(within(tabla).getAllByRole("row")[2]).getByRole("button", { name: /^Vender a 28,00/ }));
    expect(document.getElementById("ar_venta")).toHaveValue("28");
    const historico = within(screen.getByRole("table", { name: "Histórico de precios" })).getAllByRole("row");
    expect(historico[1]).toHaveTextContent("Modificación de precios+8 %Ana");
    expect(historico[2]).toHaveTextContent("En su ficha");
  });

  it("la pestaña Fiscal fija el IVA de venta y el de compra y quita el recargo", async () => {
    await abrirFicha("Libro técnico");
    pestana("Fiscal");
    const compra = document.getElementById("ar_iva_compra") as HTMLSelectElement;
    expect(compra.selectedOptions[0].text).toBe("Igual que en venta (IVA4)");
    const tabla = screen.getByRole("table", { name: "Impuestos en los documentos" });
    expect(within(tabla).getByText("0,5%")).toBeInTheDocument();
    fireEvent.change(document.getElementById("ar_iva_venta")!, { target: { value: "IVA10" } });
    fireEvent.change(compra, { target: { value: "IVA4" } });
    fireEvent.click(screen.getByLabelText("Sin recargo de equivalencia"));
    expect(within(tabla).queryByText("1,4%")).toBeNull();
    expect(within(tabla).getByRole("row", { name: /Compra a un proveedor/ })).toHaveTextContent("IVA superreducido (4%)");
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p1", expect.objectContaining({ codigoIva: "IVA10", codigoIvaCompra: "IVA4", sinRecargo: true })));
  });

  it("al cambiar de familia avisa si lleva otro IVA y lo aplica con un botón", async () => {
    await abrirFicha("Libro técnico");
    await screen.findByRole("option", { name: "Bebidas" });
    fireEvent.change(document.getElementById("ar_familia")!, { target: { value: "f1" } });
    pestana("Fiscal");
    expect((document.getElementById("ar_iva_venta") as HTMLSelectElement).value).toBe("IVA4");
    expect(screen.getByRole("note")).toHaveTextContent("La familia Bebidas lleva IVA reducido (10%) en ventas");
    fireEvent.click(screen.getByRole("button", { name: "Usar el IVA de la familia" }));
    expect(screen.queryByRole("note")).toBeNull();
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p1", expect.objectContaining({ familiaId: "f1", codigoIva: "IVA10", codigoIvaCompra: "IVA4" })));
  });

  it("la pestaña Contabilidad enseña lo heredado, y al cambiar de familia lo que heredará", async () => {
    await abrirFicha("Libro técnico");
    await screen.findByRole("option", { name: "Bebidas" });
    pestana("Contabilidad");
    expect(await screen.findByText("70099 Ventas de mercaderías (700), de Libros")).toBeInTheDocument();
    expect(screen.getByLabelText("Cuenta de compras")).toHaveValue("60010");
    pestana("Datos");
    fireEvent.change(document.getElementById("ar_familia")!, { target: { value: "f1" } });
    pestana("Contabilidad");
    expect(await screen.findByText("700 Ventas de mercaderías, de Bebidas")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Cuenta de ventas"), { target: { value: "70" } });
    guardar();
    expect(await screen.findByText(/La cuenta de ventas «70» no es válida/)).toBeInTheDocument();
    expect(put).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText("Cuenta de ventas"), { target: { value: "70050" } });
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p1/cuentas", {
      cuentas: [{ uso: "Ventas", tipoTercero: null, cuenta: "70050" }, { uso: "Compras", tipoTercero: null, cuenta: "60010" }],
    }));
  });

  it("un servicio no tiene pestaña de almacén", async () => {
    await abrirFicha("Libro técnico");
    expect(screen.getByRole("tab", { name: "Almacén" })).toBeInTheDocument();
    fireEvent.change(document.getElementById("ar_clase")!, { target: { value: "Servicio" } });
    expect(screen.queryByRole("tab", { name: "Almacén" })).toBeNull();
  });

  it("guarda la composición cambiada, con su coste", async () => {
    await abrirFicha("Lote de formación");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/productos/p3/composicion"));
    pestana("Composición");
    fireEvent.click(await screen.findByRole("button", { name: "+ Añadir componente" }));
    await waitFor(() => expect(within(screen.getByLabelText("Componente 2")).getByRole("option", { name: "001 · Caja de cartón" })).toBeInTheDocument());
    // El propio artículo no se ofrece como componente.
    expect(within(screen.getByLabelText("Componente 2")).queryByRole("option", { name: /Lote de formación/ })).toBeNull();
    fireEvent.change(screen.getByLabelText("Componente 2"), { target: { value: "p2" } });
    expect(within(screen.getByLabelText("Cifras del compuesto")).getByText(/^27,25/)).toBeInTheDocument();
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p3/composicion", expect.objectContaining({ componentes: [{ componenteId: "p1", cantidad: 2, merma: 0, ajustePrecio: 0 }, { componenteId: "p2", cantidad: 1, merma: 0, ajustePrecio: 0 }], tipo: "Fabricacion" })));
  });

  it("si no se pudo leer la composición, guardar no la borra", async () => {
    get.mockImplementation((r: string) => (r === "/productos/p3/composicion" ? Promise.reject(new Error("Sin conexión")) : respuesta(r)));
    await abrirFicha("Lote de formación");
    pestana("Composición");
    expect(await screen.findByRole("alert")).toHaveTextContent("No se pudo leer la composición");
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p3", expect.anything()));
    expect(put.mock.calls.some((c) => String(c[0]).endsWith("/composicion"))).toBe(false);
  });

  it("si falla un paso tras el alta, la ficha sigue abierta sin perder lo escrito", async () => {
    put.mockRejectedValueOnce(new Error("El proveedor está bloqueado."));
    montar();
    await screen.findByText("Libro técnico");
    fireEvent.click(screen.getByText("+ Nuevo artículo"));
    fireEvent.change(document.getElementById("ar_nombre")!, { target: { value: "Zumo" } });
    pestana("Proveedores");
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir proveedor" }));
    const dialogo = within(screen.getByRole("dialog"));
    await waitFor(() => expect(dialogo.getByRole("option", { name: "Imprenta Sur" })).toBeInTheDocument());
    fireEvent.change(dialogo.getByLabelText("Proveedor"), { target: { value: "v1" } });
    fireEvent.change(dialogo.getByLabelText("Precio 1"), { target: { value: "1,25" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Aceptar" }));
    // El primer proveedor del artículo es el habitual mientras no se elija otro.
    await waitFor(() => expect((screen.getByLabelText("Proveedor habitual") as HTMLSelectElement).value).toBe("v1"));
    guardar();
    expect(await screen.findByText(/dado de alta, pero falta guardar sus proveedores/)).toBeInTheDocument();
    expect(within(screen.getByRole("table", { name: "Proveedores del artículo" })).getByText("Imprenta Sur")).toBeInTheDocument();
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p7/proveedores", expect.objectContaining({ proveedores: [expect.objectContaining({ proveedorId: "v1" })] })));
    expect(post).toHaveBeenCalledTimes(1);
  });

  it("de cada proveedor se ve lo que cuesta hoy la unidad y cómo se le pide, y sus condiciones se guardan con la ficha", async () => {
    await abrirFicha("Libro técnico");
    pestana("Proveedores");
    const fila = within((await screen.findByRole("button", { name: "Imprenta Sur" })).closest("tr")!);
    // 158,40 € la caja de 12, con un 5 %.
    for (const t of ["12,54\u00a0€", "Habitual", "IS-9", "mínimo 2 cajas", "10 días"]) expect(fila.getByText(t, { normalizer: (x) => x })).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Editar las condiciones de Imprenta Sur" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Imprenta Sur" }));
    expect(dialogo.getByText("Albarán AC-7")).toBeInTheDocument();
    expect(dialogo.queryByLabelText("Precio 2")).toBeNull();
    fireEvent.click(dialogo.getByRole("button", { name: "Ver 1 precio anterior" }));
    expect((dialogo.getByLabelText("Precio 2") as HTMLInputElement).value).toBe("150");

    // Cambiar los precios desde hoy deja los de antes en el histórico.
    fireEvent.click(dialogo.getByRole("button", { name: "Cambiar precios desde hoy" }));
    fireEvent.change(dialogo.getByLabelText("Precio 1"), { target: { value: "165" } });
    fireEvent.change(dialogo.getByLabelText("Plazo (días)"), { target: { value: "7" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Aceptar" }));
    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Imprenta Sur" })).toBeNull());
    expect(put).not.toHaveBeenCalled();
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p1/proveedores", expect.anything()));
    const { proveedores } = put.mock.calls.find((c) => c[0] === "/productos/p1/proveedores")![1] as { proveedores: { plazoEntregaDias: number; precios: { precio: number; descuento: number }[] }[] };
    expect(proveedores).toHaveLength(1);
    expect(proveedores[0]).toMatchObject({ proveedorId: "v1", unidadPedido: "caja", cantidadMinima: 2, plazoEntregaDias: 7 });
    expect(proveedores[0].precios.map((p) => [p.precio, p.descuento])).toEqual([[165, 5], [158.4, 5], [150, 0]]);
  });

  it("si no cambian, o no se pudieron leer, guardar la ficha no toca los proveedores", async () => {
    get.mockImplementation((r: string) => (r === "/productos/p1/proveedores" ? Promise.reject(new Error("Sin conexión")) : respuesta(r)));
    await abrirFicha("Libro técnico");
    pestana("Proveedores");
    expect(await screen.findByRole("alert")).toHaveTextContent("Sin conexión");
    expect(screen.queryByRole("button", { name: "+ Añadir proveedor" })).toBeNull();
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p1", expect.anything()));
    expect(put.mock.calls.some((c) => String(c[0]).endsWith("/proveedores"))).toBe(false);
  });

  it("duplicar un artículo lleva sus proveedores, sin la referencia", async () => {
    await abrirFicha("Libro técnico");
    fireEvent.click(screen.getByRole("button", { name: "Duplicar" }));
    pestana("Proveedores");
    await screen.findByRole("button", { name: "Imprenta Sur" });
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p7/proveedores", { proveedores: [expect.objectContaining({ proveedorId: "v1", referenciaProveedor: null, plazoEntregaDias: 10 })] }));
  });

  it("duplicar abre un alta con sus datos y su composición, sin su código ni su código de barras", async () => {
    await abrirFicha("Lote de formación");
    fireEvent.click(screen.getByRole("button", { name: "Duplicar" }));
    await waitFor(() => expect((document.getElementById("ar_nombre") as HTMLInputElement).value).toBe("Lote de formación (copia)"));
    expect((document.getElementById("ar_codigo") as HTMLInputElement).value).toBe("");
    pestana("Composición");
    await waitFor(() => expect(screen.getByLabelText("Componente 1")).toBeInTheDocument());
    guardar();
    await waitFor(() => expect(post).toHaveBeenCalledWith("/productos", expect.objectContaining({ nombre: "Lote de formación (copia)", referencia: null, codigosBarras: [] })));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p7/composicion", expect.objectContaining({ componentes: [{ componenteId: "p1", cantidad: 2, merma: 0, ajustePrecio: 0 }] })));
  });

  it("sin permiso es de solo lectura: ni guardar, ni duplicar, ni dar de baja", async () => {
    permiso.gestionar = false;
    await abrirFicha("Libro técnico");
    for (const n of ["Guardar", "Duplicar", "Dar de baja", "Eliminar"]) expect(screen.queryByRole("button", { name: n })).toBeNull();
  });

  it("dar de baja avisa de sus consecuencias y llama a la API", async () => {
    post.mockResolvedValue({ id: "p1", eliminado: false, activo: false });
    await abrirFicha("Libro técnico");
    fireEvent.click(screen.getByRole("button", { name: "Dar de baja" }));
    const dialogo = await screen.findByText(/^No se admitirá en/);
    expect(dialogo).toBeInTheDocument();
    fireEvent.click(screen.getAllByRole("button", { name: "Dar de baja" }).pop()!);
    await waitFor(() => expect(post).toHaveBeenCalledWith("/productos/p1/baja"));
  });
});
