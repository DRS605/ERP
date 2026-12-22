import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { FormasPago } from "./FormasPago";
import { CentrosCoste } from "./CentrosCoste";
import { Caracteristicas } from "./Caracteristicas";

const DATOS: Record<string, unknown[]> = {
  "/formas-pago?inactivas=true": [{ id: "1", codigo: "01", medio: "Domiciliacion", uso: "Cobros", finDeMes: false, tramos: [], nombre: "30/60/90", generaVencimiento: true, diasVencimiento: 30, registrarPagoAutomatico: false, activo: true, numeroPlazos: 3, diasEntrePlazos: 30, diaPagoFijo: null, resumenPlazos: "3 plazos (30/60/90)" }],
  "/centros-coste": [{ id: "1", codigo: "CC01", nombre: "Oficina", activo: true }],
  "/caracteristicas": [{ id: "1", nombre: "Talla", tipo: "Lista", valores: ["S", "M", "L"], activa: true }],
};

function montar(Componente: () => React.JSX.Element) {
  return render(
    <ProveedorToast>
      <Componente />
    </ProveedorToast>,
  );
}

describe("Maestros de configuración (migración)", () => {
  beforeEach(() => {
    get.mockReset();
    get.mockImplementation((ruta: string) => Promise.resolve(DATOS[ruta] ?? []));
  });

  it("Formas de pago lista sus filas", async () => {
    montar(FormasPago);
    expect(await screen.findByText("30/60/90")).toBeInTheDocument();
  });
  it("Centros de coste lista sus filas", async () => {
    montar(CentrosCoste);
    expect(await screen.findByText("CC01")).toBeInTheDocument();
    expect(screen.getByText("Oficina")).toBeInTheDocument();
  });
  it("Características lista sus filas con sus valores", async () => {
    montar(Caracteristicas);
    expect(await screen.findByText("Talla")).toBeInTheDocument();
    expect(screen.getByText("S · M · L")).toBeInTheDocument();
  });
});
