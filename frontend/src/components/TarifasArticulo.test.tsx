import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";

const { get, put, del } = vi.hoisted(() => ({ get: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, put, del } }));

import { TarifasArticulo } from "./TarifasArticulo";

const precio = (c: object) => ({ desde: null, hasta: null, cantidadDesde: 0, precio: null, descuento: 0, variacion: 0, vigente: true, proceso: "Manual", actualizadoEn: "2026-01-01T09:00:00Z", ...c });
const comun = { codigo: null, divisa: "EUR", preciosConIva: false, vigente: true, esDefecto: false };
const FILAS = [
  {
    ...comun, tarifaId: "t1", tarifa: "Mayorista",
    linea: { id: "l1", ambito: "Articulo", productoId: "p1", familiaId: null, nombre: "Libro", unidad: "caja", precioPor: 1, precios: [precio({ precio: 90 }), precio({ precio: 80, cantidadDesde: 10 })] },
    aplicado: { precio: 9, descuento: 0, neto: 9, netoConIva: 9.36, ambito: "Articulo", faltaCambio: null },
  },
  { ...comun, tarifaId: "t2", tarifa: "Tienda", esDefecto: true, linea: null, aplicado: { precio: 10, descuento: 12, neto: 8.8, netoConIva: 9.152, ambito: "Familia", faltaCambio: null } },
  { ...comun, tarifaId: "t3", tarifa: "Exportación", divisa: "USD", vigente: false, linea: { id: "l3", ambito: "Articulo", productoId: "p1", unidad: "ud", precioPor: 1, precios: [precio({ precio: 12 })] }, aplicado: { precio: 0, descuento: 0, neto: 0, netoConIva: 0, ambito: "Articulo", faltaCambio: "USD" } },
];
const LIBRO = { id: "p1", nombre: "Libro", referencia: "LIB", unidad: "ud", unidades: [{ unidad: "caja", factor: 10 }], precioUnitario: 10, precioCompra: 6, porcentajeIva: 4 };
const texto = (e: Element) => e.textContent!.replace(/\u00a0/g, " ");

beforeEach(() => {
  [get, put, del].forEach((f) => f.mockReset());
  get.mockImplementation((ruta: string) => Promise.resolve(ruta === "/productos/p1/tarifas" ? FILAS : LIBRO));
  put.mockResolvedValue({});
  del.mockResolvedValue(undefined);
});

const montar = (soloLectura = false) => render(<TarifasArticulo productoId="p1" nombre="Libro" coste={6} unidad="ud" soloLectura={soloLectura} />);
const filaDe = async (nombre: string) => (await screen.findByText(nombre)).closest("tr")!;

describe("precio de un artículo en cada tarifa", () => {
  it("enseña el suyo o de dónde sale el que le toca, con su margen", async () => {
    montar();
    const mayorista = texto(await filaDe("Mayorista"));
    expect(mayorista).toContain("90,00 € por caja");
    expect(mayorista).toContain("2 precios por cantidad");
    expect(mayorista).toContain("33,33 %");
    const tienda = texto(await filaDe("Tienda"));
    expect(tienda).toContain("Por su familia");
    expect(tienda).toContain("9,15 €");
  });

  it("sin tipo de cambio no se inventa el precio en euros", async () => {
    montar();
    const fila = texto(await filaDe("Exportación"));
    expect(fila).toContain("Sin cambio de USD");
    expect(fila).toContain("No vale hoy");
    expect(fila).not.toContain("0,00 €");
  });

  it("pone un precio propio donde no lo tiene y vuelve a leerlos", async () => {
    montar();
    fireEvent.click(within(await filaDe("Tienda")).getByRole("button", { name: "Poner el precio en Tienda" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Libro en Tienda" }));
    await dialogo.findByText(/En su ficha/);
    expect(dialogo.queryByLabelText("Artículo")).toBeNull();
    fireEvent.change(dialogo.getByLabelText("Unidad"), { target: { value: "caja" } });
    fireEvent.change(dialogo.getByLabelText("Valor, precio 1"), { target: { value: "85" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tarifas/t2/precios", { productoId: "p1", familiaId: null, unidad: "caja", precioPor: 1, precios: [{ desde: null, hasta: null, cantidadDesde: 0, precio: 85, descuento: 0, variacion: 0 }] }));
    await waitFor(() => expect(get.mock.calls.filter(([r]) => r === "/productos/p1/tarifas")).toHaveLength(2));
  });

  it("si la API lo rechaza, el diálogo sigue abierto con el motivo", async () => {
    put.mockRejectedValue(new Error("El artículo no tiene esa unidad."));
    montar();
    fireEvent.click(within(await filaDe("Mayorista")).getByRole("button", { name: "Editar el precio en Mayorista" }));
    const dialogo = within(screen.getByRole("dialog"));
    await dialogo.findByText(/En su ficha/);
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    expect(await dialogo.findByText("El artículo no tiene esa unidad.")).toBeTruthy();
  });

  it("quien no puede cambiarlos solo los ve", async () => {
    montar(true);
    fireEvent.click(within(await filaDe("Mayorista")).getByRole("button", { name: /^Ver/ }));
    expect(within(screen.getByRole("dialog")).queryByRole("button", { name: "Guardar" })).toBeNull();
    expect(within(await filaDe("Tienda")).queryByRole("button")).toBeNull();
  });
});
