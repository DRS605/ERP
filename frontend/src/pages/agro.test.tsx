import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Agro } from "./Agro";

function montar() {
  return render(<ProveedorToast><Agro /></ProveedorToast>);
}

describe("Agro: fincas y partidas de campo", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); });

  it("lista fincas y crea una nueva", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/inventario/fincas") return Promise.resolve([{ id: "f1", codigo: "FN1", nombre: "El Olivar", provincia: "Jaén", referenciaSigpac: "23:...", superficieHa: 12.5, activa: true }]);
      return Promise.resolve([]);
    });
    post.mockResolvedValue({ id: "f2" });
    montar();
    expect(await screen.findByText("El Olivar")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Nueva finca"));
    fireEvent.change(await screen.findByLabelText("Código"), { target: { value: "FN2" } });
    fireEvent.change(screen.getByLabelText("Nombre"), { target: { value: "La Vega" } });
    fireEvent.click(screen.getByText("Crear"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/fincas", expect.objectContaining({ codigo: "FN2", nombre: "La Vega" })));
  });

  it("muestra partidas y abre el detalle con clasificaciones", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/inventario/fincas") return Promise.resolve([{ id: "f1", codigo: "FN1", nombre: "El Olivar", provincia: null, referenciaSigpac: null, superficieHa: null, activa: true }]);
      if (r === "/inventario/partidas") return Promise.resolve([{ id: "pa1", codigo: "PT1", productoId: "p1", fincaId: "f1", fincaNombre: "El Olivar", cultivo: "Aceituna", fechaRecoleccion: "2026-11-01", campania: 2026, observaciones: null }]);
      if (r === "/productos") return Promise.resolve([{ id: "p1", nombre: "Aceituna picual" }]);
      if (r === "/inventario/almacenes") return Promise.resolve([{ id: "a1", nombre: "Central" }]);
      if (r === "/inventario/clasificaciones/partida/pa1") return Promise.resolve([]);
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(await screen.findByText("Partidas de campo"));
    expect(await screen.findByText("PT1")).toBeInTheDocument();
    fireEvent.click(screen.getByText("PT1"));
    expect(await screen.findByText("Clasificar / calibrar")).toBeInTheDocument();
  });
});
