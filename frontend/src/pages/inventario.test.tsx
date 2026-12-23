import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { existenciasDePrueba, renglonDePrueba } from "../lib/reservas.fixture";
import { Stock } from "./Stock";
import { Caducidades } from "./Caducidades";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}
const ALM = [{ id: "a1", codigo: "ALM01", nombre: "Central", activo: true, esCompartido: false }];
const PROD = [{ id: "p1", referencia: "REF1", nombre: "Tornillo" }];

describe("Inventario: stock y caducidades", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset(); });

  it("Stock muestra existencias y registra una entrada", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/inventario/almacenes") return Promise.resolve(ALM);
      if (r === "/productos") return Promise.resolve(PROD);
      if (r.startsWith("/inventario/existencias")) return Promise.resolve(existenciasDePrueba([renglonDePrueba({ articulo: "Tornillo", codigo: "REF1" })]));
      return Promise.resolve([]);
    });
    post.mockResolvedValue({});
    montar(Stock);
    expect(await screen.findByText("Tornillo")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Entrada"));
    fireEvent.change(await screen.findByLabelText("Cantidad"), { target: { value: "10" } });
    fireEvent.click(screen.getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/entrada", expect.objectContaining({ productoId: "p1", cantidad: 10, almacenId: "a1" })));
  });

  it("Caducidades muestra lotes en aviso y la valoración", async () => {
    get.mockImplementation((r: string) => {
      if (r.startsWith("/inventario/caducidades")) return Promise.resolve([{ productoId: "p1", lote: "L1", caducidad: "2026-12-20", diasParaCaducar: 4, caducado: false, stock: 10 }]);
      if (r === "/productos") return Promise.resolve(PROD);
      if (r.startsWith("/inventario/valoracion")) {
        const anterior = r.endsWith("?fecha=2026-06-30");
        return Promise.resolve({ metodo: "Pmp", fecha: anterior ? "2026-06-30" : "2026-12-21", valorTotal: 100, lineas: [{ productoId: "p1", referencia: "REF1", nombre: "Tornillo", cantidad: anterior ? 20 : 50, costeUnitario: 2, valor: anterior ? 40 : 100 }] });
      }
      return Promise.resolve([]);
    });
    montar(Caducidades);
    expect(await screen.findByText("L1")).toBeInTheDocument();
    expect(await screen.findByText("Valoración de existencias por precio medio ponderado")).toBeInTheDocument();
    expect(screen.getByLabelText("Valoradas a")).toHaveValue("2026-12-21");
    fireEvent.change(screen.getByLabelText("Valoradas a"), { target: { value: "2026-06-30" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/inventario/valoracion?fecha=2026-06-30"));
    expect(await screen.findByText("Valoración a 30/06/2026")).toBeInTheDocument();
  });
});
