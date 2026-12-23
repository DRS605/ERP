import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { Clientes } from "./Clientes";

// B0-7: el recargo de equivalencia sale de la ficha del cliente.
const CLIENTES = [
  { id: "c1", nombre: "Droguería Minorista", poblacion: "", provincia: "", activo: true, porcentajeIrpfDefecto: 0, recargoEquivalencia: true },
  { id: "c2", nombre: "Empresa General SL", poblacion: "", provincia: "", activo: true, porcentajeIrpfDefecto: 0, recargoEquivalencia: false },
];
function respuesta(ruta: string) {
  if (ruta === "/clientes") return Promise.resolve(CLIENTES);
  return Promise.resolve([]);
}

function montar(ui: JSX.Element) {
  return render(<ProveedorToast>{ui}</ProveedorToast>);
}

beforeEach(() => {
  get.mockReset();
  post.mockReset();
  put.mockReset();
  get.mockImplementation(respuesta);
  post.mockResolvedValue({ id: "nuevo" });
  put.mockResolvedValue({});
});

describe("Ficha de cliente: recargo de equivalencia", () => {
  it("la lista marca a los clientes en recargo", async () => {
    montar(<Clientes />);
    await screen.findByText("Droguería Minorista");
    expect(screen.getByText("Recargo eq.")).toBeInTheDocument();
    expect(screen.getAllByText("Sí")).toHaveLength(1);
  });

  it("al editar muestra el recargo de la ficha y lo guarda", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Empresa General SL"));
    fireEvent.click(screen.getByRole("tab", { name: "Fiscal" }));
    const casilla = screen.getByLabelText("Recargo de equivalencia (comerciante minorista)") as HTMLInputElement;
    expect(casilla.checked).toBe(false);
    fireEvent.click(casilla);
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalled());
    expect(put.mock.calls[0][0]).toBe("/clientes/c2");
    expect(put.mock.calls[0][1]).toMatchObject({ recargoEquivalencia: true });
  });

  it("un cliente en recargo aparece marcado al editarlo", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Droguería Minorista"));
    fireEvent.click(screen.getByRole("tab", { name: "Fiscal" }));
    expect((screen.getByLabelText("Recargo de equivalencia (comerciante minorista)") as HTMLInputElement).checked).toBe(true);
  });
});
