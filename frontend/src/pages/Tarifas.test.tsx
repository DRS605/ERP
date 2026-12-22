import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, tienePermiso } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), tienePermiso: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso, empresa: { id: "e1", nif: "B1", razonSocial: "Frutas Levante" }, usuario: null, token: null } }));

import { Tarifas } from "./Tarifas";

const tarifa = (c: object) => ({
  id: "t1", nombre: "General", codigo: "GEN", descripcion: null, esDefecto: true, fechaInicio: null, fechaFin: null, divisa: "EUR", preciosConIva: false, permiteCambiarPrecio: true,
  empresaId: null, activa: true, numeroLineas: 2, articulos: 1, familias: 1, creadoEn: "2026-01-01T09:00:00Z", actualizadoEn: "2026-01-01T09:00:00Z", ...c,
});
const GENERAL = tarifa({});
const MAYORISTA = tarifa({ id: "t2", nombre: "Mayorista", codigo: "MAY", esDefecto: false, numeroLineas: 0, articulos: 0, familias: 0, fechaFin: "2020-12-31" });
const VIEJA = tarifa({ id: "t3", nombre: "Vieja", codigo: "OLD", esDefecto: false, activa: false });
const precio = (c: object) => ({ desde: null, hasta: null, cantidadDesde: 0, precio: null, descuento: 0, variacion: 0, vigente: true, proceso: "Manual", actualizadoEn: "2026-01-01T09:00:00Z", ...c });
const LINEAS = [
  {
    id: "l1", ambito: "Articulo", productoId: "p1", familiaId: null, nombre: "Agua 1L", codigo: "A1", familia: "Bebidas", activo: true, unidad: "caja", precioPor: 1, factor: 12, unidadBase: "ud", precioFicha: 1.2,
    coste: 0.6, porcentajeIva: 10, precios: [precio({ precio: 12 }), precio({ precio: 11, cantidadDesde: 10 })], hoy: { precio: 12, descuento: 0, neto: 12, cantidadDesde: 0, hasta: null, sinIva: 1, conIva: 1.1, margen: 40 },
  },
  {
    id: "l2", ambito: "Familia", productoId: null, familiaId: "f1", nombre: "Zumos", codigo: "ZUM", familia: null, activo: true, unidad: "", precioPor: 1, factor: 1, unidadBase: null, precioFicha: null,
    coste: null, porcentajeIva: null, precios: [precio({ descuento: 5 })], hoy: null,
  },
];
const AGUA = { id: "p1", nombre: "Agua 1L", referencia: "A1", unidad: "ud", unidades: [{ unidad: "caja", factor: 12, tara: null, pesoBruto: null }], precioUnitario: 1.2, precioCompra: 0.6, porcentajeIva: 10 };
const ZUMO = { id: "p2", nombre: "Zumo 1L", referencia: "Z1", unidad: "ud", unidades: [], precioUnitario: 2.5, precioCompra: 1, porcentajeIva: 10 };
const CAMBIOS = [{
  registradoEn: "2026-02-03T10:20:00Z", usuario: "Ana", proceso: "Manual", ambito: "Articulo", productoId: "p1", familiaId: null, nombre: "Agua 1L", codigo: "A1", desde: null, hasta: null, cantidadDesde: 0,
  anterior: { precio: 13, variacion: 0, descuento: 0, unidad: "caja", precioPor: 1 }, nuevo: { precio: 12, variacion: 0, descuento: 0, unidad: "caja", precioPor: 1 },
}];

const cliente = (id: string, nombre: string, tipo: string, tarifaId: string | null = null) => ({ id, codigo: id, nombre, tipo, tarifaId, poblacion: "Elche", provincia: "", activo: true, porcentajeIrpfDefecto: 0 });
const CLIENTES = [cliente("c1", "Bar Pepe", "Horeca", "t1"), cliente("c2", "Hotel Mar", "Horeca", "t2"), cliente("c3", "Frutería Ana", "Tienda")];

function respuesta(ruta: string): unknown {
  if (ruta === "/tarifas") return [GENERAL, MAYORISTA, VIEJA];
  if (ruta === "/tarifas/clientes") return { t1: 3 };
  if (ruta === "/tarifas/t1/precios") return LINEAS;
  if (ruta === "/tarifas/t1/clientes") return [{ id: "c1", codigo: "1", nombre: "Bar Pepe", nif: "B2", tipo: "Mayorista", poblacion: "Elche", activo: true, soloEnEstaEmpresa: false, otraTarifaId: null }];
  if (ruta === "/clientes") return CLIENTES;
  if (ruta.startsWith("/tarifas/t1/historico")) return { total: 1, cambios: CAMBIOS };
  if (ruta === "/divisas") return [{ codigo: "EUR", nombre: "Euro" }, { codigo: "USD", nombre: "Dólar" }];
  if (ruta === "/familias") return [{ id: "f1", nombre: "Zumos", rutaCompleta: "Bebidas › Zumos", activo: true, codigo: "ZUM", padreId: null }];
  if (ruta === "/productos/p1") return AGUA;
  if (ruta.startsWith("/productos/buscar?texto=zumo")) return { elementos: [ZUMO], total: 1, pagina: 1, tamanoPagina: 12 };
  return [];
}

const montar = (ruta = "/tarifas") =>
  render(
    <MemoryRouter initialEntries={[ruta]}>
      <ProveedorToast>
        <Routes>
          <Route path="/tarifas/:id?" element={<Tarifas />} />
          <Route path="*" element={<p>otra pantalla</p>} />
        </Routes>
      </ProveedorToast>
    </MemoryRouter>,
  );

beforeEach(() => {
  [get, post, put, del, tienePermiso].forEach((f) => f.mockReset());
  tienePermiso.mockReturnValue(true);
  get.mockImplementation((ruta: string) => Promise.resolve(respuesta(ruta)));
  put.mockResolvedValue(undefined);
  del.mockResolvedValue(undefined);
});

describe("lista de tarifas", () => {
  it("enseña cuál es la de por defecto, cuáles no valen hoy y cuántos clientes tienen", async () => {
    montar();
    const general = (await screen.findByText("General")).closest("tr")!;
    expect(within(general).getByText("Por defecto")).toBeTruthy();
    await waitFor(() => expect(within(general).getByText("3")).toBeTruthy());
    expect(within(screen.getByText("Mayorista").closest("tr")!).getByText("Terminada")).toBeTruthy();
    expect(screen.queryByText("Vieja")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /Incluir las de baja/ }));
    expect(screen.getByText("Vieja")).toBeTruthy();
  });

  it("sin permiso no ofrece crear ni guardar", async () => {
    tienePermiso.mockReturnValue(false);
    montar("/tarifas/t1?pestana=precios");
    await screen.findByText("Agua 1L");
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "+ Poner precio" })).toBeNull();
  });
});

describe("ficha de tarifa", () => {
  it("se da de alta con todos sus datos y se queda abierta para poner los precios", async () => {
    post.mockResolvedValue(tarifa({ id: "t1", nombre: "Exportación" }));
    montar("/tarifas/nuevo");
    fireEvent.change(await screen.findByLabelText(/^Nombre/), { target: { value: "Exportación" } });
    fireEvent.change(screen.getByLabelText("Desde"), { target: { value: "2026-01-01" } });
    await waitFor(() => expect(screen.getByRole("option", { name: "USD · Dólar" })).toBeTruthy());
    fireEvent.change(screen.getByLabelText("Divisa"), { target: { value: "USD" } });
    fireEvent.change(screen.getByLabelText("IVA"), { target: { value: "con" } });
    fireEvent.change(screen.getByLabelText("La usan"), { target: { value: "una" } });
    fireEvent.click(screen.getByLabelText("Se puede cambiar el precio en el documento"));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tarifas", {
      nombre: "Exportación", codigo: null, descripcion: null, esDefecto: false, fechaInicio: "2026-01-01", fechaFin: null, divisa: "USD", preciosConIva: true, permiteCambiarPrecio: false, empresaId: "e1", activa: true,
    }));
    expect(await screen.findByRole("button", { name: "+ Poner precio" })).toBeTruthy();
  });

  it("avisa de que los precios no se convierten al cambiar la divisa", async () => {
    montar("/tarifas/t1");
    await waitFor(() => expect(screen.getByRole("option", { name: "USD · Dólar" })).toBeTruthy());
    fireEvent.change(screen.getByLabelText("Divisa"), { target: { value: "USD" } });
    expect(screen.getByRole("note").textContent).toContain("no se convierten");
  });

  it("lista los precios con lo que queda y pone uno nuevo a un artículo que se busca", async () => {
    montar("/tarifas/t1?pestana=precios");
    const agua = (await screen.findByText("Agua 1L")).closest("tr")!;
    expect(within(agua).getByText("2 precios por cantidad")).toBeTruthy();
    expect(within(agua).getByText("40 %")).toBeTruthy();
    expect(screen.getByText("Ficha −5 %")).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: "+ Poner precio" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Poner precio" }));
    fireEvent.change(dialogo.getByLabelText("Artículo"), { target: { value: "zumo" } });
    fireEvent.mouseDown(await dialogo.findByRole("option", { name: /Zumo 1L/ }));
    fireEvent.change(dialogo.getByLabelText("Valor, precio 1"), { target: { value: "2" } });
    expect(dialogo.getByText("50 %")).toBeTruthy();
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tarifas/t1/precios", {
      productoId: "p2", familiaId: null, unidad: null, precioPor: 1, precios: [{ desde: null, hasta: null, cantidadDesde: 0, precio: 2, descuento: 0, variacion: 0 }],
    }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("a una familia le propone un descuento, sin unidad", async () => {
    montar("/tarifas/t1?pestana=precios");
    fireEvent.click(await screen.findByRole("button", { name: "+ Poner precio" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Poner precio" }));
    fireEvent.change(dialogo.getByLabelText("Para"), { target: { value: "Familia" } });
    fireEvent.change(await dialogo.findByLabelText("Familia y sus subfamilias"), { target: { value: "f1" } });
    expect(dialogo.queryByLabelText("Unidad")).toBeNull();
    fireEvent.change(dialogo.getByLabelText("Valor, precio 1"), { target: { value: "7,5" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tarifas/t1/precios", expect.objectContaining({ productoId: null, familiaId: "f1", unidad: null, precios: [expect.objectContaining({ precio: null, descuento: 7.5 })] })));
  });

  it("quita un precio de la tarifa", async () => {
    montar("/tarifas/t1?pestana=precios");
    fireEvent.click(await screen.findByText("Agua 1L"));
    fireEvent.click(within(screen.getByRole("dialog", { name: "Agua 1L" })).getByRole("button", { name: "Quitar de la tarifa" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/tarifas/precios/l1"));
    expect(await screen.findByText("Agua 1L ya no está en la tarifa.")).toBeTruthy();
  });

  it("enseña sus clientes y los cambios de precio con quién los hizo", async () => {
    montar("/tarifas/t1?pestana=clientes");
    expect(await screen.findByText("Bar Pepe")).toBeTruthy();
    fireEvent.click(screen.getByRole("tab", { name: "Histórico" }));
    const fila = (await screen.findByText("Ana")).closest("tr")!;
    expect(fila.textContent!.replace(/\u00a0/g, " ")).toContain("13,00 € por caja");
    expect(fila.textContent!.replace(/\u00a0/g, " ")).toContain("12,00 € por caja");
    fireEvent.change(screen.getByLabelText("Desde"), { target: { value: "2026-02-01" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tarifas/t1/historico?limite=200&desde=2026-02-01"));
  });

  it("se pone a varios clientes a la vez, a los que se ven con un filtro", async () => {
    post.mockResolvedValue({ clientes: 1 });
    montar("/tarifas/t1?pestana=clientes");
    fireEvent.click(await screen.findByRole("button", { name: "+ Poner a clientes" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Poner «General» a clientes" }));
    await dialogo.findByText("Hotel Mar");
    fireEvent.click(dialogo.getByRole("button", { name: "Filtrar" }));
    fireEvent.change(dialogo.getByLabelText("Filtrar Tipo"), { target: { value: "Horeca" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Elegir los que se ven (2)" }));
    fireEvent.change(dialogo.getByLabelText("Ponerla en"), { target: { value: "una" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Poner a 2 clientes" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tarifas/t1/clientes", { clienteIds: ["c1", "c2"], soloEmpresa: true }));
    expect(await screen.findByText("Puesta a 1 cliente. Otro ya la tenía.")).toBeTruthy();
  });

  it("se quita a los clientes elegidos", async () => {
    post.mockResolvedValue({ clientes: 1 });
    montar("/tarifas/t1?pestana=clientes");
    fireEvent.click(await screen.findByLabelText("Elegir Bar Pepe"));
    fireEvent.click(screen.getByRole("button", { name: "Quitar a 1 cliente" }));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Quitar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tarifas/t1/clientes/quitar", { clienteIds: ["c1"] }));
    expect(await screen.findByText("Quitada a 1 cliente.")).toBeTruthy();
  });

  it("no se elimina si la tiene algún cliente", async () => {
    montar("/tarifas/t1");
    await screen.findByRole("tab", { name: "Clientes (1)" });
    fireEvent.click(screen.getByRole("button", { name: "Eliminar" }));
    expect(screen.getByRole("alertdialog").textContent).toContain("La tiene 1 cliente");
    expect(del).not.toHaveBeenCalled();
  });

  it("se copia en otra con su nombre", async () => {
    post.mockResolvedValue(tarifa({ id: "t1", nombre: "General 2027", esDefecto: false }));
    montar("/tarifas/t1");
    fireEvent.click(await screen.findByRole("button", { name: "Copiar en otra" }));
    fireEvent.change(screen.getByLabelText("Nombre de la nueva"), { target: { value: "General 2027" } });
    fireEvent.click(screen.getByRole("button", { name: "Copiar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tarifas/t1/copia", { nombre: "General 2027", codigo: null }));
  });
});
