import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Proyectos } from "./Proyectos";
import { Produccion } from "./Produccion";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}
const PROY = { id: "py1", ejercicio: 2026, numero: 1, nombre: "Obra Norte", clienteId: null, clienteNombre: "ACME", estado: "Abierto", fechaInicio: "2026-10-01", presupuesto: 10000, costeReal: 4000, desviacion: 6000, facturaId: null, importeFacturado: 0, margen: null };
const RENT = { totalCoste: 4000, totalFacturado: 0, totalMargen: -4000, margenPorcentaje: -100 };

describe("Proyectos y Producción", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); del.mockReset(); });

  it("Proyectos muestra rentabilidad, lista y abre el detalle con imputaciones", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/proyectos") return Promise.resolve([PROY]);
      if (r === "/proyectos/rentabilidad") return Promise.resolve(RENT);
      if (r === "/proyectos/py1") return Promise.resolve({ ...PROY, costeManoObra: 2000, costeMateriales: 1500, costeGastos: 500, imputaciones: [{ id: "i1", tipo: "ManoObra", fecha: "2026-10-05", descripcion: "Montaje", referenciaId: null, cantidad: 8, costeUnitario: 25, importe: 200 }] });
      return Promise.resolve([]);
    });
    montar(Proyectos);
    expect(await screen.findByText("Obra Norte")).toBeInTheDocument();
    expect(screen.getByText("Margen")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Obra Norte"));
    expect(await screen.findByText(/Montaje/)).toBeInTheDocument();
    expect(screen.getByText("+ Mano de obra")).toBeInTheDocument();
  });

  it("Proyectos crea un proyecto", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/proyectos" ? [] : r === "/proyectos/rentabilidad" ? RENT : []));
    post.mockResolvedValue(PROY);
    montar(Proyectos);
    await screen.findByText("No hay proyectos.");
    fireEvent.click(screen.getByText("Nuevo proyecto"));
    fireEvent.change(await screen.findByLabelText("Nombre"), { target: { value: "Obra Sur" } });
    fireEvent.change(screen.getByLabelText("Presupuesto (€)"), { target: { value: "5000" } });
    fireEvent.click(screen.getByText("Crear"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/proyectos", expect.objectContaining({ nombre: "Obra Sur", presupuesto: 5000 })));
  });

  it("Producción lista órdenes y abre el detalle con disponibilidad", async () => {
    const ORDEN = { id: "of1", ejercicio: 2026, numero: 1, productoId: "p1", productoNombre: "Mesa", cantidad: 5, almacenId: "a1", fecha: "2026-12-01", estado: "Planificada", creadoEn: "2026-12-01T00:00:00Z", terminadaEn: null, componentes: [{ componenteId: "c1", nombre: "Tablero", cantidadUnitaria: 1, cantidadTotal: 5 }] };
    get.mockImplementation((r: string) => {
      if (r === "/produccion/ordenes") return Promise.resolve([ORDEN]);
      if (r === "/inventario/almacenes") return Promise.resolve([{ id: "a1", nombre: "Central" }]);
      if (r === "/produccion/ordenes/of1/disponibilidad") return Promise.resolve({ ordenId: "of1", completa: true, componentes: [{ componenteId: "c1", nombre: "Tablero", necesaria: 5, fisico: 10, falta: 0 }] });
      return Promise.resolve([]);
    });
    montar(Produccion);
    expect(await screen.findByText("Mesa")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Mesa"));
    expect(await screen.findByText("Tablero")).toBeInTheDocument();
    expect(screen.getByText("Iniciar")).toBeInTheDocument();
  });
});
