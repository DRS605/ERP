// A7b2: niveles de stock por almacén y temporada en la ficha del artículo.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
const sin = vi.hoisted(() => ({ permisos: [] as string[] }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !sin.permisos.includes(p), token: "t", usuario: null, empresa: { id: "e1", nif: "B1", razonSocial: "Huerta del Sur" } } }));

import { ARTICULO } from "../lib/articulos.fixture";
import { FichaArticulo } from "./FichaArticulo";

const ZUMO = { ...ARTICULO, id: "z", referencia: "ZUM", nombre: "Zumo", clase: "Mercaderia" as const, unidad: "ud", controlarStock: true };
const nivel = (cambio: object) => ({ id: "n", productoId: "z", almacenId: null, almacenNombre: null, desdeMes: null, hastaMes: null, minimo: 0, maximo: 0, stockSeguridad: 0, puntoPedido: null, plazoEntregaDias: null, multiplo: 0,
  reponer: "Compra", almacenOrigenId: null, almacenOrigenNombre: null, proveedorId: null, ...cambio });
const NIVELES = [
  nivel({ id: "n1", almacenId: "a1", minimo: 60, maximo: 12400.5, proveedorId: "v1" }),
  nivel({ id: "n2", almacenId: "a2", minimo: 18, maximo: 48, multiplo: 6, reponer: "Traspaso", almacenOrigenId: "a1" }),
];
const RUTAS: Record<string, unknown> = {
  "/proveedores": [{ id: "v1", nombre: "Imprenta Sur", activo: true }],
  "/inventario/almacenes": [{ id: "a1", codigo: "GEN", nombre: "General", activo: true }, { id: "a2", codigo: "TIE", nombre: "Tienda", activo: true }],
  "/inventario/niveles-stock/productos/z": NIVELES,
  "/inventario/ubicaciones-defecto/productos/z": { propias: [], heredadas: [] },
  "/productos/z": ZUMO,
};
const alGuardar = vi.fn();
const montar = (articulo: typeof ZUMO | null = ZUMO) =>
  render(<ProveedorToast><FichaArticulo articulo={articulo as never} pestana="almacen" onCerrar={() => undefined} onGuardado={alGuardar} onCambio={() => undefined} /></ProveedorToast>);
const texto = (e: HTMLElement) => (e.textContent ?? "").replace(/\u00a0/g, " ");
const filas = () => within(screen.getByRole("table", { name: "Niveles por almacén o temporada" })).getAllByRole("row").slice(1).map((r) => within(r).getAllByRole("cell").slice(0, 6).map(texto).join(" | "));
const poner = (d: ReturnType<typeof within>, etiqueta: string, value: string) => fireEvent.change(d.getByLabelText(etiqueta), { target: { value } });
const dialogo = async () => within(await screen.findByRole("dialog", { name: "Nivel de stock" }));

beforeEach(() => {
  sin.permisos = [];
  for (const f of [get, post, put, del, alGuardar]) f.mockReset();
  get.mockImplementation((r: string) => Promise.resolve(RUTAS[r.split("?")[0]] ?? []));
  put.mockImplementation((r: string, cuerpo: object) => Promise.resolve(r === "/productos/z" ? { ...ZUMO, ...cuerpo } : null));
});

describe("Niveles de stock por almacén y temporada", () => {
  it("dice cuánto debe haber en cada almacén y cómo se repone", async () => {
    montar();
    await waitFor(() => expect(filas()).toEqual([
      "General | Todo el año | 60 ud | 12.400,5 ud | Según el consumo | Compra a Imprenta Sur",
      "Tienda | Todo el año | 18 ud | 48 ud | Según el consumo | Traspaso desde General, de 6 en 6",
    ]));
  });

  it("añade una temporada que se trae de otro almacén y se guarda con la ficha", async () => {
    montar();
    await waitFor(() => expect(filas()).toHaveLength(2));
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir nivel" }));
    const d = await dialogo();
    // Los dos almacenes ya tienen el suyo: propone toda la empresa, que solo se repone comprando.
    expect(d.getByLabelText("Almacén")).toHaveDisplayValue("Toda la empresa");
    expect(within(d.getByLabelText("Reposición")).queryByRole("option", { name: "Con un traspaso" })).toBeNull();
    poner(d, "Almacén", "a2");
    poner(d, "Stock mínimo", "40");
    poner(d, "Stock máximo", "30");
    fireEvent.click(d.getByText("Aceptar"));
    expect(await d.findByText("El stock máximo debe ser mayor o igual que el mínimo.")).toBeInTheDocument();
    poner(d, "Stock máximo", "80");
    fireEvent.click(d.getByText("Aceptar"));
    expect(await d.findByText("Ya existe un nivel para Tienda todo el año. Modifícalo o indica una temporada.")).toBeInTheDocument();
    poner(d, "Fecha", "temporada");
    poner(d, "Desde", "11");
    poner(d, "Hasta", "1");
    poner(d, "Punto de pedido", "50");
    poner(d, "Reposición", "Traspaso");
    expect(d.getByLabelText("Desde el almacén")).toHaveValue("a1");
    fireEvent.click(d.getByText("Aceptar"));
    await waitFor(() => expect(filas()[2]).toBe("Tienda | De noviembre a enero | 40 ud | 80 ud | 50 ud | Traspaso desde General"));

    fireEvent.click(screen.getByRole("button", { name: "Quitar el nivel de General, todo el año" }));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/niveles-stock/productos/z", { niveles: [
      { almacenId: "a2", desdeMes: null, hastaMes: null, minimo: 18, maximo: 48, stockSeguridad: 0, puntoPedido: null, plazoEntregaDias: null, multiplo: 6, reponer: "Traspaso", almacenOrigenId: "a1", proveedorId: null },
      { almacenId: "a2", desdeMes: 11, hastaMes: 1, minimo: 40, maximo: 80, stockSeguridad: 0, puntoPedido: 50, plazoEntregaDias: null, multiplo: 0, reponer: "Traspaso", almacenOrigenId: "a1", proveedorId: null },
    ] }));
    await waitFor(() => expect(alGuardar).toHaveBeenCalled());
  });

  it("dos temporadas del mismo almacén no comparten mes", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/inventario/niveles-stock/productos/z" ? [nivel({ almacenId: "a2", desdeMes: 6, hastaMes: 9, minimo: 5 })] : RUTAS[r.split("?")[0]] ?? []));
    montar();
    await waitFor(() => expect(filas()).toHaveLength(1));
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir nivel" }));
    const d = await dialogo();
    poner(d, "Almacén", "a2");
    poner(d, "Fecha", "temporada");
    poner(d, "Desde", "9");
    poner(d, "Hasta", "2");
    fireEvent.click(d.getByText("Aceptar"));
    expect(await d.findByText("Ya existe un nivel para Tienda en septiembre.")).toBeInTheDocument();
    poner(d, "Desde", "10");
    poner(d, "Plazo (días)", "2,5");
    fireEvent.click(d.getByText("Aceptar"));
    expect(await d.findByText("El plazo se cuenta en días enteros.")).toBeInTheDocument();
    poner(d, "Plazo (días)", "");
    fireEvent.click(d.getByText("Aceptar"));
    await waitFor(() => expect(filas()).toHaveLength(2));
  });

  it("sin cambios no se guardan, y sin permiso solo se ven", async () => {
    sin.permisos = ["inventario.gestionar"];
    montar();
    await waitFor(() => expect(filas()).toHaveLength(2));
    expect(screen.queryByRole("button", { name: "+ Añadir nivel" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(alGuardar).toHaveBeenCalled());
    expect(put.mock.calls.some(([r]) => String(r).startsWith("/inventario/"))).toBe(false);
  });
});
