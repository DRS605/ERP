import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Tarifas } from "./Tarifas";

const TARIFAS = [
  { id: "t1", nombre: "General", codigo: "GEN", esDefecto: true, fechaInicio: null, fechaFin: null, activa: true, numeroLineas: 1 },
  { id: "t2", nombre: "Mayorista", codigo: "MAY", esDefecto: false, fechaInicio: null, fechaFin: null, activa: true, numeroLineas: 0 },
];
const LINEAS_T1 = [
  { id: "l1", productoId: "p1", productoNombre: "Agua 1L", productoCodigo: "A1", precio: 1.2, descuentoPorcentaje: 0, precioNeto: 1.2 },
];
const PRODUCTOS = [
  { id: "p1", nombre: "Agua 1L", referencia: "A1", precioUnitario: 1.2 },
  { id: "p2", nombre: "Zumo 1L", referencia: "Z1", precioUnitario: 2.5 },
];

function respuesta(ruta: string) {
  if (ruta === "/tarifas") return Promise.resolve(TARIFAS);
  if (ruta === "/tarifas/t1/precios") return Promise.resolve(LINEAS_T1);
  if (ruta === "/tarifas/t2/precios") return Promise.resolve([]);
  if (ruta === "/productos") return Promise.resolve(PRODUCTOS);
  return Promise.resolve([]);
}

function montar() {
  return render(
    <ProveedorToast>
      <Tarifas />
    </ProveedorToast>,
  );
}

describe("Tarifas (migración enganchada con Productos)", () => {
  beforeEach(() => {
    get.mockReset();
    put.mockReset();
    get.mockImplementation(respuesta);
  });

  it("lista las tarifas", async () => {
    montar();
    expect(await screen.findByText("General")).toBeInTheDocument();
    expect(screen.getByText("Mayorista")).toBeInTheDocument();
  });

  it("abre el detalle con las líneas de precio al pulsar una tarifa", async () => {
    montar();
    fireEvent.click(await screen.findByText("General"));
    expect(await screen.findByText("Agua 1L")).toBeInTheDocument();
    expect(screen.getByText("← Tarifas")).toBeInTheDocument();
  });

  it("al añadir una línea parte del precio de catálogo del artículo y hace PUT", async () => {
    put.mockResolvedValue({});
    montar();
    fireEvent.click(await screen.findByText("Mayorista"));
    await screen.findByText("← Tarifas");
    fireEvent.click(screen.getByText("+ Añadir artículo"));
    // Elegir Zumo (2,50 de catálogo) rellena el precio.
    fireEvent.change(await screen.findByLabelText("Artículo"), { target: { value: "p2" } });
    const precio = screen.getByLabelText("Precio (€)") as HTMLInputElement;
    expect(precio.value).toBe("2.5");
    fireEvent.click(screen.getByText("Fijar precio"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tarifas/t2/precios", expect.objectContaining({ productoId: "p2", precio: 2.5 })));
  });
});
